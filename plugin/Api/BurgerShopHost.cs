using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using BurgerShopModder.Api;
using BurgerShopLocale;   // ModManifest：与安装程序、Tonic、Syrup 共用的清单定义

namespace BurgerShopModder
{
    /// <summary>
    /// 【生态层：宿主侧的接口实现】
    ///
    /// 契约在 Api\BurgerShopApi.cs 里，这里只做三件事：
    ///   一、把内部状态译成对外快照；
    ///   二、把别人的扩展找出来并挂上；
    ///   三、在挂好之后回头看一眼有没有人和我们抢同一批游戏方法。
    ///
    /// 【为什么不写进 BurgerShopModder.cs】
    /// 那个文件已经 12470 行、358 个方法、一个类。再往里加，阅读的人要在
    /// 「玩家数值」与「对外契约」之间来回跳。partial 让这一层的边界落在文件名上。
    ///
    /// 【为什么这里的实现大多不是显式接口实现】
    /// 类里已经有 internal static ManualLogSource Log 字段，所以 Log / Warn 两个方法名
    /// 必须走显式实现避让（C# 不允许同名字段与方法共存）。
    /// 其余成员（GetState / StateChanged / 面板段）没有命名冲突，普通实现即可 ——
    /// 这样本插件自己的代码也能直接调，不必先转成接口。
    /// </summary>
    public partial class Plugin : IBurgerShopHost
    {
        // ================= 契约版本 =================

        /// <summary>契约版本。与 BurgerShopApi.ApiVersion 同源，不另存一份。</summary>
        public int ApiVersion { get { return BurgerShopApi.ApiVersion; } }

        /// <summary>
        /// 宿主版本。
        /// 【取 Metadata 而不是 Api 里那个常量】常量是编译时写的，改版本号时容易忘记同步；
        /// 这里的值是 BepInEx 从程序集特性读出来的，永远是运行中的那一份。
        /// </summary>
        public string HostVersion
        {
            get
            {
                try { return Info.Metadata.Version.ToString(); }
                catch { return BurgerShopApi.HostVersion; }
            }
        }

        // ================= 日志（显式实现，避让同名字段） =================

        void IBurgerShopHost.Log(string message)
        {
            if (Log == null) return;
            Log.LogInfo("[ext] " + message);
        }

        void IBurgerShopHost.Warn(string message)
        {
            if (Log == null) return;
            Log.LogWarning("[ext] " + message);
        }

        // ================= 状态快照 =================

        /// <summary>
        /// 读一份当前状态的快照。
        ///
        /// 【这里一个字段都不写回去】读状态的方法顺手改状态，是这类接口最容易长出来的毛病：
        /// 别人的扩展每隔几帧问一句「现在怎么样」，插件的行为就跟着变了，
        /// 而调用方完全看不出是自己引起的。
        /// </summary>
        public BurgerShopState GetState()
        {
            BurgerShopState s = new BurgerShopState();

            object pl = Player();
            if (pl != null)
            {
                float cur = GetFloat(pl, "CurrentEcstasy");
                float max = GetFloat(pl, "maxEcstasy");
                // 换算成百分比：对外的口径是 0~100，内部是绝对值。
                // max 是会被游戏削的（每次被榨 1~5%），所以比值比分母更能说明「快到了没有」。
                s.Ecstasy = max > 0.01f ? Mathf.Clamp(cur / max, 0f, 1f) * 100f : 0f;
            }

            s.DemandUrge = Mathf.Clamp(_demandUrge, 0f, 100f);
            s.DemandMode = _demandMode;
            s.AfterglowRemaining = _afterglowRemaining;
            s.Pose = PoseName();
            s.ChainCount = _kyuseiChain;
            return s;
        }

        /// <summary>
        /// 姿势的稳定标识。
        /// 【返回英文而不是面板上的中文】面板文字会随界面语言变，标识符不能跟着变。
        /// 外面的人要拿它做判断，就得是一个不翻译的字符串。
        /// 空串表示当前不在任何姿势里（例如标题画面、或者没进场景）。
        /// </summary>
        private static string PoseName()
        {
            try
            {
                if (Tabemi() == null) return "";
                switch (PoseIdx())
                {
                    case 0: return "Fella";
                    case 1: return "Osiri";
                    case 2: return "Sit";
                    default: return "";
                }
            }
            catch { return ""; }
        }

        // ================= 状态变化事件 =================

        /// <summary>状态变化时触发。见下方 TickEcosystem 的触发口径。</summary>
        public event Action<BurgerShopState> StateChanged;

        private bool _ecoStateSeeded;
        private bool _ecoLastDemandMode;
        private int _ecoLastAfterglow;
        private int _ecoLastChain;
        private string _ecoLastPose = "";

        /// <summary>
        /// 每帧比对一次，只在「离散字段」变化时触发事件。
        ///
        /// 【为什么绝顶值与索取欲不触发】它们是连续量，每帧都在动。
        /// 拿它们当触发条件，等于让每个扩展每帧都跑一遍，与直接轮询没有区别，
        /// 还多了一层「我怎么每帧都被叫」的困惑。
        /// 需要实时值的，请自己按帧率轮询 GetState()。
        ///
        /// 【为什么状态机字段才是判据】索取模式、余韵次数、连榨次数、姿势 ——
        /// 这四个是「玩家的处境变了」，是外面真正想知道的时刻。
        /// </summary>
        private void TickEcosystem()
        {
            bool mode = _demandMode;
            int afterglow = _afterglowRemaining;
            int chain = _kyuseiChain;
            string pose = PoseName();

            if (!_ecoStateSeeded)
            {
                _ecoStateSeeded = true;
                _ecoLastDemandMode = mode;
                _ecoLastAfterglow = afterglow;
                _ecoLastChain = chain;
                _ecoLastPose = pose;
                return;
            }

            if (mode == _ecoLastDemandMode && afterglow == _ecoLastAfterglow
                && chain == _ecoLastChain && string.Equals(pose, _ecoLastPose, StringComparison.Ordinal))
                return;

            _ecoLastDemandMode = mode;
            _ecoLastAfterglow = afterglow;
            _ecoLastChain = chain;
            _ecoLastPose = pose;

            Action<BurgerShopState> handler = StateChanged;
            if (handler == null) return;

            BurgerShopState snapshot = GetState();
            Delegate[] list = handler.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                // 逐个 try：一个扩展抛异常，不该让后面所有扩展都收不到状态。
                try { ((Action<BurgerShopState>)list[i])(snapshot); }
                catch (Exception e) { EmitWarn("状态回调异常 " + e.GetType().Name + "：" + e.Message); }
            }
        }

        // ================= 面板段 =================

        private sealed class PanelSection
        {
            public string Title;
            public Action Draw;
        }

        private readonly Dictionary<string, PanelSection> _sections =
            new Dictionary<string, PanelSection>(StringComparer.Ordinal);
        // 注册顺序要保住 —— 字典不保证顺序，而面板上的先后是给人看的
        private readonly List<string> _sectionOrder = new List<string>();

        /// <summary>
        /// 注册一段面板绘制代码。
        /// 【重复注册同一个 Id = 替换】而不是报错或并存：
        /// 扩展在热重载时往往拿不到上一次的引用，能覆盖是最不容易出错的那种语义。
        /// </summary>
        public void RegisterPanelSection(string sectionId, string title, Action draw)
        {
            if (string.IsNullOrEmpty(sectionId) || draw == null) return;
            if (!_sections.ContainsKey(sectionId)) _sectionOrder.Add(sectionId);
            PanelSection sec = new PanelSection();
            sec.Title = title ?? sectionId;
            sec.Draw = draw;
            _sections[sectionId] = sec;
        }

        /// <summary>撤销一段面板绘制代码。Id 不存在时静默返回。</summary>
        public void UnregisterPanelSection(string sectionId)
        {
            if (string.IsNullOrEmpty(sectionId)) return;
            if (_sections.Remove(sectionId)) _sectionOrder.Remove(sectionId);
        }

        /// <summary>
        /// 在面板里画所有扩展段。由 DrawWindow 调用。
        ///
        /// 【出错就摘掉那一段】别人的绘制代码在 OnGUI 里抛异常，Unity 会每帧都抛一次，
        /// 日志几秒钟就被刷满，而人看到的是面板卡住。摘掉之后至少其余部分还能用。
        /// </summary>
        private void DrawExtensionSections()
        {
            if (_sectionOrder.Count == 0) return;

            GUILayout.Space(6f);
            for (int i = 0; i < _sectionOrder.Count; i++)
            {
                PanelSection sec;
                if (!_sections.TryGetValue(_sectionOrder[i], out sec)) continue;
                if (sec.Draw == null) continue;

                // 标题原样显示，不过 L.T：这是别人给的字符串，我们的对照表里不可能有它
                GUILayout.Label("— " + sec.Title + " —");
                try
                {
                    sec.Draw();
                }
                catch (Exception e)
                {
                    string id = _sectionOrder[i];
                    _sections.Remove(id);
                    _sectionOrder.RemoveAt(i);
                    i--;
                    EmitWarn("面板段 " + id + " 绘制失败，已摘除：" + e.GetType().Name + " " + e.Message);
                }
            }
        }

        // ================= 扩展的发现与加载 =================

        private readonly List<IBurgerShopExtension> _extensions = new List<IBurgerShopExtension>();
        private readonly HashSet<string> _extensionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 已经试过的类型。
        ///
        /// 【为什么需要它】补扫那一次会把同一个 dll 的同一批类型再遍历一遍。
        /// 没有这个集合时，每个类型会被重新实例化、读一次 Id、发现重复、丢弃 ——
        /// 功能上无害（Id 去重拦住了），但每次启动都会留一条「扩展 Id 重复」的 Warning。
        /// 玩家看到那条会以为自己的 mod 撞车了，而实际上只是我们扫了两次。
        /// </summary>
        private readonly HashSet<Type> _triedTypes = new HashSet<Type>();

        private bool _ecoInitDone;
        private bool _ecoRescanDone;
        private bool _ecoCollisionAudited;

        /// <summary>
        /// 初始化生态层。由 Update 在第一帧调用。
        ///
        /// 【为什么不在 Awake 里做】BepInEx 5 是「加载一个 dll 就立刻调它的 Awake」，
        /// 所以我们的 Awake 执行时，排在后面的插件还没加载进 AppDomain。
        /// 那时候扫一遍，只能看到一半的人。
        /// 放在 Update 里还有同样的时序问题，因此第一帧扫一次、第三帧再补扫一次（见 RescanExtensions）。
        /// </summary>
        private void InitEcosystem()
        {
            _ecoInitDone = true;
            DiscoverExtensions("启动扫描");
        }

        /// <summary>
        /// 补扫一次。到这一帧，BepInEx 已经把插件目录里所有 dll 加载完了。
        /// </summary>
        private void RescanExtensions()
        {
            _ecoRescanDone = true;
            DiscoverExtensions("补扫");

            if (!_ecoCollisionAudited)
            {
                _ecoCollisionAudited = true;
                AuditPatchCollisions();
                // 清单对账也放这里：到这一帧 dll 已经全部加载完，报告里点到的名字才对得上。
                AuditManifests();
                // 补丁全部挂完之后再扫 IL —— 这时候 Harmony 的补丁表才是完整的。
                IlRiskCheck.Run();
            }
        }

        /// <summary>
        /// 游戏根目录下的 mods\ —— 给 mod 作者的一层。
        /// 【为什么不用 Paths.PluginPath】那是 BepInEx\plugins，是「插件」的位置，
        /// 放那里的 dll 会被 BepInEx 自己启动。mod 要的是一个不进那条链的位置。
        /// </summary>
        internal static string ModsPath()
        {
            try
            {
                DirectoryInfo root = Directory.GetParent(Application.dataPath);
                if (root == null) return null;
                return Path.Combine(root.FullName, "mods");
            }
            catch { return null; }
        }

        /// <summary>
        /// 找出所有实现了 IBurgerShopExtension 的公开类型。
        ///
        /// 两条路都走：
        ///   一、AppDomain 里已经加载的程序集 —— 快，且不重复加载；
        ///   二、插件目录里的 dll —— 覆盖「排在后面、我们 Awake 时还没被加载」的那些。
        /// 第二条对同一个路径再 LoadFrom 会拿回同一个 Assembly，不会产生第二份类型。
        /// </summary>
        private void DiscoverExtensions(string phase)
        {
            int before = _extensions.Count;
            HashSet<Assembly> visited = new HashSet<Assembly>();

            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                CollectFromAssembly(asm, visited);

            try
            {
                string dir = Paths.PluginPath;
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    string[] files = Directory.GetFiles(dir, "*.dll", SearchOption.AllDirectories);
                    for (int i = 0; i < files.Length; i++)
                        LoadExtensionFile(files[i], visited, "");
                }
            }
            catch (Exception e)
            {
                EmitWarn("扫描插件目录失败：" + e.GetType().Name + " " + e.Message);
            }

            // 三、扩展目录（游戏根\mods）。
            // 【为什么单独有一层】这是给 mod 作者的位置。放这里的 dll 不会被 BepInEx
            // 当成独立插件去启动，只由我们加载 —— 于是它不会跟主插件抢同一批游戏方法，
            // 也不会因为入口点相同而被 BepInEx 重复初始化。
            //
            // 两种放法都认：
            //   一、mods\ 顶层的 dll —— 1.0.328 及以前的老放法。改了会让已经装好的 mod 失效，
            //       所以这一条不能删，它不是过渡期遗留而是长期支持的形状；
            //   二、mods\<包名>\ 且该目录里有 mod.json —— design/mod.schema.json 规定的包形状。
            //       包内 dll 允许再往下放（lib\、bin\ 之类），所以包内递归。
            // 没有 mod.json 的子目录一律不碰：那是玩家自己整理素材或备份的地方，
            // 猜进去就等于替人做主，而且猜错时的表现是「凭空多出一个扩展」，最难查。
            try
            {
                string mods = ModsPath();
                if (!string.IsNullOrEmpty(mods) && Directory.Exists(mods))
                {
                    string[] topFiles = Directory.GetFiles(mods, "*.dll", SearchOption.TopDirectoryOnly);
                    for (int i = 0; i < topFiles.Length; i++)
                        LoadExtensionFile(topFiles[i], visited, "mods \\ ");

                    string[] packages = Directory.GetDirectories(mods);
                    for (int i = 0; i < packages.Length; i++)
                    {
                        if (!File.Exists(Path.Combine(packages[i], ModManifest.ManifestName))) continue;
                        string where = "mods \\ " + Path.GetFileName(packages[i]) + " \\ ";
                        string[] inner = Directory.GetFiles(packages[i], "*.dll", SearchOption.AllDirectories);
                        for (int j = 0; j < inner.Length; j++)
                            LoadExtensionFile(inner[j], visited, where);
                    }
                }
            }
            catch (Exception e)
            {
                EmitWarn("扫描 mods 目录失败：" + e.GetType().Name + " " + e.Message);
            }

            if (Log != null)
                Log.LogInfo(L.T("扩展") + "（" + phase + "）：" + L.T("新加载 ") + (_extensions.Count - before)
                    + L.T(" 个，累计 ") + _extensions.Count + L.T(" 个"));
        }

        /// <summary>
        /// 加载一个 dll 并把里面的扩展收进来。两段扫描共用，所以警告前缀由调用方给。
        ///
        /// BadImageFormatException 静默跳过：目录里躺着别人放的原生 dll 是最常见不过的事，
        /// 为它报一条警告只会让日志变吵，而吵的日志等于没有日志。
        /// </summary>
        private void LoadExtensionFile(string path, HashSet<Assembly> visited, string where)
        {
            try
            {
                Assembly asm = Assembly.LoadFrom(path);
                CollectFromAssembly(asm, visited);
            }
            catch (BadImageFormatException) { /* 不是托管 dll，正常 */ }
            catch (Exception e)
            {
                EmitWarn("读不了 " + where + Path.GetFileName(path) + "：" + e.GetType().Name);
            }
        }

        /// <summary>
        /// 读 mods\ 下每个包的清单，把读不了的写进日志，并把 targets 冲突报出来。
        ///
        /// 【为什么在插件里做】清单是三方共用的契约（插件、Tonic、Syrup），而插件是先看到玩家的那个。
        /// 它不负责装包，只负责把「读不懂」翻译成一句人话 ——
        /// 否则玩家看到的是一句「mod 没生效」，作者收到的是一份没有线索的报告。
        ///
        /// 【为什么冲突只报告不阻止】targets 相交是不是真的坏事，取决于两个包各自在做什么，
        /// 这件事只有人能判断。插件替人判一次，判错的那次就是「明明能用却不让用」。
        /// 报告出来、让 Tonic 去显示、让人自己决定 —— 这是分工。
        /// </summary>
        private void AuditManifests()
        {
            try
            {
                string mods = ModsPath();
                if (string.IsNullOrEmpty(mods) || !Directory.Exists(mods)) return;

                List<string> problems;
                List<ModManifest> found = ModManifest.ScanDirectory(mods, out problems);
                for (int i = 0; i < problems.Count; i++) EmitWarn("mod 清单：" + problems[i]);

                List<ModConflict> conflicts = ModManifest.FindConflicts(found);
                for (int i = 0; i < conflicts.Count; i++) EmitWarn("mod 冲突：" + conflicts[i].ToString());

                if (Log != null)
                    Log.LogInfo("mod 清单：" + found.Count + " 个包，" + conflicts.Count + " 处冲突");
            }
            catch (Exception e)
            {
                EmitWarn("读 mod 清单失败：" + e.GetType().Name + " " + e.Message);
            }
        }

        private void CollectFromAssembly(Assembly asm, HashSet<Assembly> visited)
        {
            if (asm == null || !visited.Add(asm)) return;

            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e)
            {
                // 缺依赖的 dll 会走到这里：能拿到的那部分照样看，拿不到的跳过
                types = e.Types;
            }
            catch (Exception) { return; }

            if (types == null) return;

            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t == null) continue;
                try
                {
                    if (!t.IsClass || t.IsAbstract || !t.IsPublic) continue;
                    if (!typeof(IBurgerShopExtension).IsAssignableFrom(t)) continue;
                    if (t.GetConstructor(Type.EmptyTypes) == null) continue;
                    // 同一个类型只试一次：补扫会把同一批类型再走一遍，重复实例化没有意义，
                    // 而且会留一条让玩家误解的「Id 重复」警告。
                    if (!_triedTypes.Add(t)) continue;
                    TryLoadExtension(t);
                }
                catch (Exception e)
                {
                    EmitWarn("检查类型 " + (t.FullName ?? "?") + " 失败：" + e.GetType().Name);
                }
            }
        }

        private void TryLoadExtension(Type t)
        {
            IBurgerShopExtension ext;
            try { ext = (IBurgerShopExtension)Activator.CreateInstance(t); }
            catch (Exception e)
            {
                EmitWarn("扩展实例化失败 " + t.FullName + "：" + e.GetType().Name + " " + e.Message);
                return;
            }
            if (ext == null) return;

            string id = null;
            try { id = ext.Id; } catch { }
            if (string.IsNullOrEmpty(id))
            {
                EmitWarn("扩展 " + t.FullName + " 没有给出 Id，已跳过");
                return;
            }
            if (!_extensionIds.Add(id))
            {
                EmitWarn("扩展 Id 重复：" + id + "（来自 " + t.FullName + "），后到的那个不加载");
                return;
            }

            string name = id, version = "?";
            try { if (!string.IsNullOrEmpty(ext.Name)) name = ext.Name; } catch { }
            try { if (!string.IsNullOrEmpty(ext.Version)) version = ext.Version; } catch { }

            try
            {
                ext.OnLoad(this);
                _extensions.Add(ext);
                if (Log != null)
                    Log.LogInfo(L.T("扩展已加载：") + name + " " + version + " [" + id + "]");
            }
            catch (Exception e)
            {
                // 一个扩展起不来，不该拖累别人 —— 记下来，继续。
                EmitWarn("扩展 " + id + " 的 OnLoad 抛了异常：" + e.GetType().Name + " " + e.Message);
            }
        }

        /// <summary>卸载时逐个调 OnUnload。游戏被强杀时走不到这里，所以不能靠它做关键清理。</summary>
        private void ShutdownEcosystem()
        {
            for (int i = _extensions.Count - 1; i >= 0; i--)
            {
                try { _extensions[i].OnUnload(); }
                catch (Exception e) { EmitWarn("扩展卸载异常：" + e.GetType().Name + " " + e.Message); }
            }
            _extensions.Clear();
            _extensionIds.Clear();
            _triedTypes.Clear();
            _sections.Clear();
            _sectionOrder.Clear();
        }

        // ================= 补丁冲突探测 =================

        /// <summary>
        /// 挂完补丁后回头看一眼：这些游戏方法上还有没有别人的补丁。
        ///
        /// 【为什么值得单独做】这个插件在 29 个前缀方法里有 11 个会 return false ——
        /// 那是 Harmony 里唯一能截断后续补丁的写法。别人也挂同一个方法时，
        /// 谁截断谁取决于优先级，而优先级不是任何人写在文档里的东西。
        /// 与其等用户拿着一份没有报错的怪现象来问，不如在启动日志里点名。
        ///
        /// 【这里只报告，不改任何东西】自动调整优先级会让问题更难查 ——
        /// 两个人都以为自己在正确的顺序上。日志里点名，让人自己决定。
        /// </summary>
        private void AuditPatchCollisions()
        {
            if (_harmony == null) return;

            int shared = 0;
            StringBuilderLike sb = null;

            try
            {
                foreach (MethodBase mb in Harmony.GetAllPatchedMethods())
                {
                    Patches info;
                    try { info = Harmony.GetPatchInfo(mb); }
                    catch { continue; }
                    if (info == null) continue;

                    bool ours = false;
                    List<string> others = new List<string>();

                    if (info.Prefixes != null)
                        foreach (Patch p in info.Prefixes)
                        {
                            if (p == null || p.owner == null) continue;
                            if (p.owner == HarmonyId) ours = true;
                            else others.Add("prefix:" + p.owner);
                        }
                    if (info.Postfixes != null)
                        foreach (Patch p in info.Postfixes)
                        {
                            if (p == null || p.owner == null) continue;
                            if (p.owner == HarmonyId) ours = true;
                            else others.Add("postfix:" + p.owner);
                        }

                    if (!ours || others.Count == 0) continue;

                    shared++;
                    if (sb == null) sb = new StringBuilderLike();
                    if (shared <= 20)
                        sb.Append("\n    " + DescribeMethod(mb) + " ← " + JoinStrings(others));
                }
            }
            catch (Exception e)
            {
                EmitWarn("补丁冲突探测失败：" + e.GetType().Name + " " + e.Message);
                return;
            }

            if (shared == 0)
            {
                if (Log != null) Log.LogInfo(L.T("补丁共存检查：这些游戏方法上只有我们自己的补丁。"));
                return;
            }

            EmitWarn("有 " + shared + " 个游戏方法上同时挂着别人的补丁。"
                + "如果对方在这些方法上也有会中断的前缀，先后顺序由 Harmony 的优先级决定，不由本插件保证。"
                + (sb != null ? sb.ToString() : ""));
        }

        private static string DescribeMethod(MethodBase mb)
        {
            try
            {
                Type dt = mb.DeclaringType;
                return (dt != null ? dt.Name : "?") + "." + mb.Name;
            }
            catch { return "?"; }
        }

        private static string JoinStrings(List<string> list)
        {
            if (list == null || list.Count == 0) return "";
            // 同一个 owner 挂了好几处时只报一次，读起来更省事
            List<string> uniq = new List<string>();
            for (int i = 0; i < list.Count; i++)
                if (!uniq.Contains(list[i])) uniq.Add(list[i]);
            string s = "";
            for (int i = 0; i < uniq.Count; i++)
            {
                if (i > 0) s += ", ";
                s += uniq[i];
            }
            return s;
        }

        /// <summary>
        /// 拼一段可能很长的文本。
        /// 用 List 累积而不是反复字符串相加 —— 这里最多几十行，但模式是一样的，
        /// 写成会退化的那种，下次有人把它复制到热路径上就麻烦了。
        /// </summary>
        private sealed class StringBuilderLike
        {
            private readonly List<string> _parts = new List<string>();
            public void Append(string s) { if (s != null) _parts.Add(s); }
            public override string ToString()
            {
                string s = "";
                for (int i = 0; i < _parts.Count; i++) s += _parts[i];
                return s;
            }
        }

        /// <summary>
        /// Unity 销毁时调用，是 OnUnload 唯一的正常入口。
        /// 【为什么写在 partial 里是安全的】Unity 用反射按名字找生命周期方法，
        /// 不关心它落在哪一份 partial 里，也不要求它是 public。
        /// 【为什么整段包在 try 里】退出路径上再抛异常，剩下的扩展就都收不到通知了。
        /// </summary>
        private void OnDestroy()
        {
            try { ShutdownEcosystem(); } catch { }
        }

        // ================= 补丁组：一组失败不带走其余 =================

        private sealed class PatchGroupResult
        {
            public string Name;
            public bool Ok;
            public string Error;
        }

        private readonly List<PatchGroupResult> _patchGroups = new List<PatchGroupResult>();

        /// <summary>
        /// 跑一组补丁，成败独立。
        ///
        /// 【为什么按组而不是按方法】按方法隔离要把每一个 Patch 调用各包一个 try，
        /// 而那些调用本身还带着「方法找到没有」的分支，包完只会更难读。
        /// 一组的粒度正好等于「一个功能」—— 玩家的感受也是按功能来的：
        /// 「换装没反应」「活动记录没写」都是能直接说出口的句子，
        /// 「PlayerControl.HPChange 的 DynamicMethod 编译失败」不是。
        ///
        /// 【失败之后这一组里已经挂上的补丁怎么办】留着。
        /// 撤掉它们要做 UnpatchAll，那会把别的组一起带走；
        /// 而这些补丁的前后缀本身都有 try/catch，挂着也只是不生效。
        /// </summary>
        private void RunPatchGroup(string name, Action patch)
        {
            PatchGroupResult r = new PatchGroupResult();
            r.Name = name;
            r.Ok = true;
            try { patch(); }
            catch (Exception e)
            {
                r.Ok = false;
                r.Error = e.GetType().Name + ": " + e.Message;
                if (Log != null)
                    Log.LogError("[patch] " + name + " 这一组失败，其余组照常执行：" + r.Error);
                try { Hint("补丁组「" + name + "」失败：" + r.Error); } catch { }
            }
            _patchGroups.Add(r);
        }

        /// <summary>
        /// 把各组结果画进面板。
        /// 【为什么要画在面板上】启动日志里一行「Harmony 初始化失败」，玩家不会去看；
        /// 他们在游戏里看到的是「换装点了没反应」，然后怀疑是游戏坏了。
        /// 面板上直接写「哪一组失败、为什么」，才是能被读到的地方。
        /// </summary>
        private void DrawPatchGroupStatus()
        {
            if (_patchGroups.Count == 0) return;

            int failed = 0;
            for (int i = 0; i < _patchGroups.Count; i++)
                if (!_patchGroups[i].Ok) failed++;

            if (failed == 0)
            {
                GUILayout.Label(L.T("补丁组：") + _patchGroups.Count + L.T(" 组全部挂载成功"));
                return;
            }

            GUILayout.Label(L.T("补丁组：") + (_patchGroups.Count - failed) + "/" + _patchGroups.Count
                + L.T(" 组挂载成功；失败的组功能不可用，其余照常"));
            for (int i = 0; i < _patchGroups.Count; i++)
            {
                PatchGroupResult r = _patchGroups[i];
                if (r.Ok) continue;
                GUILayout.Label("    " + r.Name + " — " + r.Error);
            }
        }

        /// <summary>
        /// 把 IL 风险结论画进面板。由 DrawWindow 在补丁组状态之后调用。
        /// 【为什么要单独一行】补丁组说的是「挂上了没有」，IL 风险说的是
        /// 「挂上了但可能编译不过」—— 后者在挂载时看不出来，只在第一次调用时才炸。
        /// 这两件事得分开说，否则玩家会以为挂上了就等于能用。
        /// </summary>
        private void DrawIlRiskStatus()
        {
            string s = IlRiskCheck.Summary();
            if (string.IsNullOrEmpty(s)) return;

            GUILayout.Label(L.T("IL 检查：") + s);

            IList<string> risks = IlRiskCheck.Risks();
            for (int i = 0; i < risks.Count; i++)
                GUILayout.Label("    " + risks[i]);
        }

        // ================= 内部告警的落点 =================

        /// <summary>
        /// 这里的告警既进 BepInEx 日志，也进面板状态行。
        /// 只在 Log 上打一行的话，玩家看不到 —— 他们看的是面板，不是日志文件。
        /// </summary>
        private void EmitWarn(string message)
        {
            if (Log != null) Log.LogWarning("[eco] " + message);
            // 面板状态行也写一份：玩家看的是面板，不是日志文件。
            // Hint 是实例方法（它要改面板字段），所以这个方法也不能是静态的。
            try { Hint(message); } catch { }
        }
    }
}
