using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BurgerShopLocale
{
    /// <summary>
    /// mod.json 里 kind 的三种取值。决定这个包交给谁处理。
    /// </summary>
    internal enum ModKind
    {
        /// <summary>资源替换。</summary>
        Asset,
        /// <summary>dll 加载，走 IBurgerShopExtension。</summary>
        Extension,
        /// <summary>配置合并。</summary>
        Preset
    }

    /// <summary>
    /// 一个 mod 包声明了什么。对应 mods/&lt;目录&gt;/mod.json。
    ///
    /// 【为什么这份代码在 shared\ 而不是 plugin\】
    /// design/mod.schema.json 第一行就写着：修改器读 mods\，Tonic 读它，Syrup 写它。
    /// 三方对同一份格式的认知必须一致，所以定义只能有一份源码 —— 两个程序集引用同一个文件，
    /// 而不是各写一遍再靠人眼对齐。各写一遍的结果是：先改的那边能跑，后改的那边安静地读错。
    ///
    /// 【为什么自己写 JSON 读取】
    /// 插件是 net472 + Unity，加不了 nuget 包；UnityEngine.JsonUtility 只适合它自己序列化出来的形状，
    /// 对「字段名是保留字」「类型要看 const」「缺字段要报错」这些都不好用。
    /// 这里要读的 JSON 结构固定且简单，一个三百行的读取器比引一个依赖更稳，
    /// 而且 Tonic 与 Syrup 能把同一份搬过去用。
    ///
    /// 【schema 版本怎么处理】
    /// 读的人见到比自己认识的大就拒绝加载，不猜、不降级、不忽略多余字段。
    /// 一个包写着 schema 2 而本程序只懂 1，说明它用了本程序不知道的语义；
    /// 勉强读进来就是把「读不懂」变成「读错了」，而读错了不报错。
    /// </summary>
    internal sealed class ModManifest
    {
        /// <summary>本程序认识的 schema 版本。加字段不算破坏性改动，改整数才算。</summary>
        internal const int SupportedSchema = 1;

        /// <summary>清单文件名。固定写在包目录下。</summary>
        internal const string ManifestName = "mod.json";

        /// <summary>
        /// 禁用标记的文件名，写在包目录下，内容为空。
        ///
        /// 【为什么用标记文件，而不是改名或搬到 mods.disabled\】
        /// 改名会让 mods\&lt;目录&gt;\mod.json 消失，扫描于是把它当成「没有清单的文件夹」——
        /// 玩家看到一个自己刚禁用的包被归进「不算包」，会以为包坏了。
        /// 搬到别处则要求管理器建目录，而建目录是安装器与部署器的事。
        ///
        /// 标记文件两头都不占：清单还在，包还认得出来，Tonic 能把它显示成「已禁用」而不是坏包；
        /// 作者的 mod.json 一个字节都不用动，所以禁用再启用不会把清单格式改坏。
        ///
        /// 【谁认这个标记】
        /// 插件读 mods\ 时跳过带标记的包，Tonic 照常列出但标灰，Syrup 写新包时不带标记。
        /// 三处都从这一个常量取名字 —— 各写一遍的结果是先改的那边能跑，后改的安静地读错。
        /// </summary>
        internal const string DisabledMarkerName = ".disabled";

        /// <summary>id 规则与 IBurgerShopExtension.Id 同一套：作者.名字，全小写。</summary>
        private static readonly Regex IdPattern =
            new Regex(@"^[a-z0-9]+(\.[a-z0-9][a-z0-9-]*)+$", RegexOptions.CultureInvariant);

        /// <summary>语义化版本，只认三段数字。宿主不解析，只显示与比较是否相同。</summary>
        private static readonly Regex VersionPattern =
            new Regex(@"^[0-9]+\.[0-9]+\.[0-9]+$", RegexOptions.CultureInvariant);

        /// <summary>targets 每一项的形状：类型:名字。</summary>
        private static readonly Regex TargetPattern =
            new Regex(@"^(asset|patch|config):.+$", RegexOptions.CultureInvariant);

        internal int Schema;
        internal string Id;
        internal string Name;
        internal string Version;
        internal ModKind Kind;
        internal string Author;
        internal string Description;

        /// <summary>
        /// 它改了什么，写成 类型:名字。冲突检测的唯一依据 —— 两个包的 targets 有交集就是冲突。
        /// extension 类型不由作者手写，由宿主在加载后探测填入：手写等于让作者撒谎。
        /// </summary>
        internal readonly List<string> Targets = new List<string>();

        /// <summary>依赖的包 id。第一版不强制，留字段是为了以后加依赖不算破坏性改动。</summary>
        internal readonly List<string> Requires = new List<string>();

        /// <summary>提供给别的包的东西。同样先留着。</summary>
        internal readonly List<string> Provides = new List<string>();

        /// <summary>mod.json 所在目录的绝对路径。由加载方填，不从 JSON 读。</summary>
        internal string Directory;

        /// <summary>
        /// 这个包是不是启用着。由目录里有没有 <see cref="DisabledMarkerName"/> 决定，
        /// 不从 JSON 读 —— 启用状态是本机的事，不该由作者写进他的清单里。
        ///
        /// 禁用的包照样读得出来、照样显示、参与不了冲突检测（它不会被加载）。
        /// </summary>
        internal bool Enabled = true;

        /// <summary>
        /// 从某个目录读清单。
        ///
        /// 失败时 error 写一句能直接给人看的话 —— 调用方多半是往日志里写，
        /// 而「读不了」三个字对玩家没有任何用处，得说清是缺文件、JSON 坏了、还是 schema 不认识。
        /// </summary>
        internal static bool TryLoad(string modDirectory, out ModManifest manifest, out string error)
        {
            manifest = null;
            error = null;

            if (string.IsNullOrEmpty(modDirectory))
            {
                error = "目录为空";
                return false;
            }

            string path = Path.Combine(modDirectory, ManifestName);
            if (!File.Exists(path))
            {
                error = "没有 " + ManifestName;
                return false;
            }

            string text;
            try { text = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception e)
            {
                error = "读不了 " + ManifestName + "：" + e.GetType().Name;
                return false;
            }

            JsonValue root;
            try { root = JsonValue.Parse(text); }
            catch (Exception e)
            {
                error = ManifestName + " 不是合法 JSON：" + e.Message;
                return false;
            }

            if (root == null || root.Kind != JsonKind.Object)
            {
                error = ManifestName + " 的顶层不是对象";
                return false;
            }

            ModManifest m = new ModManifest();
            m.Directory = modDirectory;
            m.Enabled = !IsDisabled(modDirectory);

            // schema 第一个看 —— 版本不认识时，后面所有字段的含义都不可信。
            JsonValue schemaNode = root["schema"];
            if (schemaNode == null || schemaNode.Kind != JsonKind.Number)
            {
                error = "缺少 schema，或它不是数字";
                return false;
            }
            int schema = (int)schemaNode.Number;
            if (schema != SupportedSchema)
            {
                error = "schema " + schema + " 不认识（本程序只懂 " + SupportedSchema +
                        "），拒绝加载以免读错";
                return false;
            }
            m.Schema = schema;

            m.Id = root.String("id");
            if (string.IsNullOrEmpty(m.Id))
            {
                error = "缺少 id";
                return false;
            }
            if (!IdPattern.IsMatch(m.Id))
            {
                error = "id 「" + m.Id + "」不合规则，要形如 作者.名字 且全小写";
                return false;
            }

            m.Name = root.String("name");
            if (string.IsNullOrEmpty(m.Name))
            {
                error = "缺少 name";
                return false;
            }

            m.Version = root.String("version");
            if (string.IsNullOrEmpty(m.Version))
            {
                error = "缺少 version";
                return false;
            }
            if (!VersionPattern.IsMatch(m.Version))
            {
                error = "version 「" + m.Version + "」不是三段数字";
                return false;
            }

            string kind = root.String("kind");
            if (string.IsNullOrEmpty(kind))
            {
                error = "缺少 kind";
                return false;
            }
            switch (kind)
            {
                case "asset": m.Kind = ModKind.Asset; break;
                case "extension": m.Kind = ModKind.Extension; break;
                case "preset": m.Kind = ModKind.Preset; break;
                default:
                    error = "kind 「" + kind + "」不是 asset / extension / preset";
                    return false;
            }

            m.Author = root.String("author");
            m.Description = root.String("description");

            if (!ReadStringArray(root, "targets", m.Targets, out error)) return false;
            if (!ReadStringArray(root, "requires", m.Requires, out error)) return false;
            if (!ReadStringArray(root, "provides", m.Provides, out error)) return false;

            // targets 的形状要核对，因为它是冲突检测的唯一依据：
            // 写错一个前缀，这个包就会在所有冲突列表里消失，而且不会报错。
            for (int i = 0; i < m.Targets.Count; i++)
            {
                if (!TargetPattern.IsMatch(m.Targets[i]))
                {
                    error = "targets[" + i + "] 「" + m.Targets[i] + "」要写成 asset: / patch: / config: 开头";
                    return false;
                }
            }

            manifest = m;
            return true;
        }

        private static bool ReadStringArray(JsonValue root, string key, List<string> into, out string error)
        {
            error = null;
            JsonValue node = root[key];
            if (node == null) return true;              // 可选字段，缺了就是空
            if (node.Kind != JsonKind.Array)
            {
                error = key + " 不是数组";
                return false;
            }
            for (int i = 0; i < node.Items.Count; i++)
            {
                JsonValue item = node.Items[i];
                if (item.Kind != JsonKind.String)
                {
                    error = key + "[" + i + "] 不是字符串";
                    return false;
                }
                into.Add(item.Text);
            }
            return true;
        }

        /// <summary>这个包目录里有没有禁用标记。目录为空或读不了都算「没禁用」。</summary>
        internal static bool IsDisabled(string modDirectory)
        {
            if (string.IsNullOrEmpty(modDirectory)) return false;
            try { return File.Exists(Path.Combine(modDirectory, DisabledMarkerName)); }
            catch { return false; }
        }

        /// <summary>
        /// 启用或禁用一个包，返回是否真的改了。
        ///
        /// 【只动那个标记文件，别的一概不碰】启用就是删掉标记，禁用就是写一个空文件。
        /// 这条约束让「禁用再启用」成为一个可逆操作：包的 mod.json 与素材一个字节都不会变，
        /// 所以玩家反复开关几十次也不会把谁的东西改坏。
        ///
        /// 写之前看一眼当前状态，已经是要的那个值就不动 —— 幂等这一条要在这里成立，
        /// 否则「修复」会变成「每次点一下都重写一遍文件」。
        /// </summary>
        internal static bool SetEnabled(string modDirectory, bool enabled, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(modDirectory))
            {
                error = "目录为空";
                return false;
            }
            if (!System.IO.Directory.Exists(modDirectory))
            {
                error = "目录不存在：" + modDirectory;
                return false;
            }

            string marker = Path.Combine(modDirectory, DisabledMarkerName);
            bool currentlyDisabled = IsDisabled(modDirectory);
            if (currentlyDisabled == !enabled) return false;    // 已经是要的状态

            try
            {
                if (enabled)
                {
                    File.Delete(marker);
                }
                else
                {
                    // 空文件就够 —— 内容没有意义，存在本身就是全部信息。
                    File.WriteAllBytes(marker, new byte[0]);
                }
                return true;
            }
            catch (Exception e)
            {
                error = (enabled ? "启用" : "禁用") + "失败：" + e.Message;
                return false;
            }
        }

        /// <summary>
        /// 加载顺序文件的文件名，放在 mods\ 根下，每行一个包 id，靠前的先加载。
        ///
        /// 【为什么是 mods\order.txt，而不是 manifest 里的 loadAfter】
        /// 顺序是本机的决定，不是作者的决定。同一个包在两个人的机器上可以排不同位置
        /// （一个人用它的默认值，另一个人为了自己的搭配把它往后挪），
        /// 而作者的 mod.json 在这两处必须逐字节相同 —— 否则禁用再启用、或者换个管理器，
        /// 顺序就跟着清单一起漂了。写成单独一个文件，改顺序不必重写任何一个包。
        ///
        /// 【没有被列进去的包】排在所有列出来的包之后，按目录名排。
        /// 「没写就不加载」这种默认会让一个刚丢进去的包静默失效，
        /// 而玩家看不出是顺序的问题还是包的问题。
        /// </summary>
        internal const string OrderFileName = "order.txt";

        /// <summary>
        /// 读 mods\order.txt。返回 id 的先后顺序（已去掉空行与 # 开头的注释行）。
        ///
        /// 文件不存在不算错 —— 那是「全都按目录名排」的正常情况。
        /// 有内容却读不了才记进 problems，因为那意味着玩家的排列被静默忽略了。
        /// </summary>
        internal static List<string> ReadOrder(string modsRoot, out List<string> problems)
        {
            List<string> order = new List<string>();
            problems = new List<string>();
            if (string.IsNullOrEmpty(modsRoot)) return order;

            string path = Path.Combine(modsRoot, OrderFileName);
            if (!File.Exists(path)) return order;

            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); }
            catch (Exception e)
            {
                problems.Add(OrderFileName + " 读不了：" + e.GetType().Name);
                return order;
            }

            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line[0] == '#') continue;

                // 同一个 id 写两遍时取第一次出现的位置 —— 后一行不生效，
                // 但也不报错：玩家复制粘贴时多一行很常见，为这个拦住他没必要。
                if (seen.ContainsKey(line)) continue;
                seen[line] = true;
                order.Add(line);
            }
            return order;
        }

        /// <summary>
        /// 按 order.txt 给出的顺序排列 mods。返回新列表，不改入参。
        ///
        /// order 里写了但 mods 里没有的 id 放进 unknownIds 交回去 ——
        /// 那多半是包被删了而 order.txt 没跟着改，或者 id 拼错了。
        /// 静默忽略的后果是玩家改了半天顺序，发现某个包怎么也不动。
        /// </summary>
        internal static List<ModManifest> ApplyOrder(IList<ModManifest> mods, IList<string> order,
            out List<string> unknownIds)
        {
            List<ModManifest> result = new List<ModManifest>();
            unknownIds = new List<string>();
            if (mods == null) return result;

            Dictionary<string, ModManifest> byId =
                new Dictionary<string, ModManifest>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mods.Count; i++)
            {
                // 同一个 id 出现两次（两个目录声明同一个 id）时保留先扫到的那个。
                // 这本身是个坏状态，但不该在这里决定谁赢 —— Tonic 会把它显示成冲突。
                if (!byId.ContainsKey(mods[i].Id)) byId[mods[i].Id] = mods[i];
            }

            Dictionary<string, bool> placed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (order != null)
            {
                for (int i = 0; i < order.Count; i++)
                {
                    ModManifest m;
                    if (!byId.TryGetValue(order[i], out m))
                    {
                        unknownIds.Add(order[i]);
                        continue;
                    }
                    if (placed.ContainsKey(order[i])) continue;
                    placed[order[i]] = true;
                    result.Add(m);
                }
            }

            // 没被列出来的，按目录名排在后面 —— 和 ScanDirectory 的排序一致，
            // 于是「没有 order.txt」与「order.txt 是空的」给出同一个结果。
            List<ModManifest> rest = new List<ModManifest>();
            for (int i = 0; i < mods.Count; i++)
            {
                if (placed.ContainsKey(mods[i].Id)) continue;
                rest.Add(mods[i]);
            }
            rest.Sort(delegate(ModManifest a, ModManifest b)
            {
                return string.Compare(
                    Path.GetFileName(a.Directory ?? ""),
                    Path.GetFileName(b.Directory ?? ""),
                    StringComparison.OrdinalIgnoreCase);
            });
            result.AddRange(rest);

            return result;
        }

        /// <summary>
        /// 把当前顺序写回 mods\order.txt。只写启用中的包 ——
        /// 禁用的包留在文件里没有害处，但会让文件与「现在实际加载什么」对不上，
        /// 而这份文件唯一的用途就是回答那个问题。
        /// </summary>
        internal static bool WriteOrder(string modsRoot, IList<ModManifest> ordered, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(modsRoot))
            {
                error = "mods 目录为空";
                return false;
            }
            if (!System.IO.Directory.Exists(modsRoot))
            {
                error = "mods 目录不存在：" + modsRoot;
                return false;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 加载顺序：靠前的先加载。每行一个包 id，这一行是注释。");
            sb.AppendLine("# 没有列在这里的包排在后面，按目录名排。");
            for (int i = 0; i < ordered.Count; i++)
            {
                if (!ordered[i].Enabled) continue;
                sb.AppendLine(ordered[i].Id);
            }

            try
            {
                File.WriteAllText(Path.Combine(modsRoot, OrderFileName), sb.ToString(),
                    new UTF8Encoding(false));
                return true;
            }
            catch (Exception e)
            {
                error = "写不了 " + OrderFileName + "：" + e.Message;
                return false;
            }
        }

        /// <summary>
        /// 扫一个 mods\ 目录，读出所有能读的清单。
        ///
        /// 只往下走一层：mods\&lt;包名&gt;\mod.json。不递归 —— 包内可以有任意深的子目录放素材，
        /// 递归会把包里的素材目录当成包再读一遍，于是同一个 mod 出现两次。
        /// 没有 mod.json 的目录不算包，跳过且不报错：玩家往里放别的东西是合理的。
        /// </summary>
        internal static List<ModManifest> ScanDirectory(string modsRoot, out List<string> problems)
        {
            List<ModManifest> found = new List<ModManifest>();
            problems = new List<string>();

            if (string.IsNullOrEmpty(modsRoot) || !System.IO.Directory.Exists(modsRoot)) return found;

            string[] dirs;
            try { dirs = System.IO.Directory.GetDirectories(modsRoot); }
            catch (Exception e)
            {
                problems.Add("扫不了 mods\\：" + e.GetType().Name);
                return found;
            }

            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dirs.Length; i++)
            {
                ModManifest m;
                string error;
                if (TryLoad(dirs[i], out m, out error)) found.Add(m);
                else if (File.Exists(Path.Combine(dirs[i], ManifestName))) problems.Add(Path.GetFileName(dirs[i]) + "：" + error);
                // 没有 mod.json 的目录静默跳过 —— 那是玩家自己放别的东西的地方。
            }
            return found;
        }

        /// <summary>
        /// 算冲突：两个包的 targets 有交集就算一条。
        ///
        /// 同一个包重复声明同一个 target 不算冲突（那是它自己的事），
        /// 所以这里只比不同 id 之间。
        ///
        /// 禁用的包不参与：它不会被加载，于是它占着的 target 也没占着。
        /// 把它算进来的后果是 —— 玩家刚禁用了抢东西的那个包，冲突列表却还在报警，
        /// 于是他会以为自己没关掉，或者以为这个功能坏了。
        /// </summary>
        internal static List<ModConflict> FindConflicts(IList<ModManifest> mods)
        {
            List<ModConflict> conflicts = new List<ModConflict>();
            if (mods == null || mods.Count < 2) return conflicts;

            Dictionary<string, string> owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mods.Count; i++)
            {
                ModManifest m = mods[i];
                if (!m.Enabled) continue;
                for (int t = 0; t < m.Targets.Count; t++)
                {
                    string target = m.Targets[t];
                    string first;
                    if (owner.TryGetValue(target, out first))
                    {
                        if (!string.Equals(first, m.Id, StringComparison.Ordinal))
                            conflicts.Add(new ModConflict(target, first, m.Id));
                    }
                    else
                    {
                        owner[target] = m.Id;
                    }
                }
            }
            return conflicts;
        }

        /// <summary>
        /// 算缺依赖：包声明 requires 的 id，本机一个都不满足。
        ///
        /// 满足有两条路 —— 有一个包的 id 就是它，或者有一个包在 provides 里给出了它。
        /// 两条都算，因为 requires 写的是「我需要什么」，而作者可以选择用自己的包名
        /// 或者用一个共同的能力名去表达那个需要。只认包名会让 provides 变成死字段。
        ///
        /// 禁用的包不满足依赖：它不会被加载，依赖也就没被满足。这和冲突检测跳过禁用
        /// 是同一个道理 —— 只是方向相反，那边是「它不再占着」，这边是「它不再给出」。
        ///
        /// id 比对不区分大小写，和 FindConflicts 一致。
        /// </summary>
        internal static List<ModMissing> FindMissingRequires(IList<ModManifest> mods)
        {
            List<ModMissing> missing = new List<ModMissing>();
            if (mods == null || mods.Count == 0) return missing;

            // 收集所有启用着的包能给出的东西：包 id 本身，加上它 provides 的每一项。
            HashSet<string> available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mods.Count; i++)
            {
                ModManifest m = mods[i];
                if (!m.Enabled) continue;
                available.Add(m.Id);
                for (int p = 0; p < m.Provides.Count; p++) available.Add(m.Provides[p]);
            }

            for (int i = 0; i < mods.Count; i++)
            {
                ModManifest m = mods[i];
                if (!m.Enabled) continue;
                for (int r = 0; r < m.Requires.Count; r++)
                {
                    string need = m.Requires[r];
                    if (string.IsNullOrEmpty(need)) continue;
                    // 自己 require 自己不算缺 —— 那多半是模板留下的，不是真的依赖。
                    if (string.Equals(need, m.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!available.Contains(need)) missing.Add(new ModMissing(m.Id, need));
                }
            }
            return missing;
        }

        /// <summary>给人看的摘要：名字 版本（id）。</summary>
        internal string Display()
        {
            return Name + " " + Version + "（" + Id + "）";
        }
    }

    /// <summary>一条缺依赖：某个包 requires 的 id 在本机没有任何包满足。</summary>
    internal sealed class ModMissing
    {
        internal readonly string OwnerId;
        internal readonly string MissingId;

        internal ModMissing(string ownerId, string missingId)
        {
            OwnerId = ownerId;
            MissingId = missingId;
        }

        public override string ToString()
        {
            return OwnerId + " 需要 " + MissingId;
        }
    }

    /// <summary>一条冲突：某个 target 被两个包同时声明。</summary>
    internal sealed class ModConflict
    {
        internal readonly string Target;
        internal readonly string FirstId;
        internal readonly string SecondId;

        internal ModConflict(string target, string firstId, string secondId)
        {
            Target = target;
            FirstId = firstId;
            SecondId = secondId;
        }

        public override string ToString()
        {
            return Target + "：" + FirstId + " 与 " + SecondId;
        }
    }

    internal enum JsonKind { Null, Bool, Number, String, Array, Object }

    /// <summary>
    /// 够用的 JSON 读取器。只读不写 —— 写清单的是 Syrup，它自己知道该写什么形状。
    ///
    /// 覆盖标准 JSON：对象、数组、字符串（含 \u 转义与代理对）、数字、true/false/null。
    /// 不做的两件事：保留键的顺序（读清单不需要），以及判断数字是整数还是浮点（用 Number 统一表示）。
    /// 错误一律抛异常，由调用方转成一句人话 —— 这里不吞错误，吞掉之后就没法告诉作者第几个字符有问题。
    /// </summary>
    internal sealed class JsonValue
    {
        internal JsonKind Kind;
        internal bool Bool;
        internal double Number;
        internal string Text;
        internal List<JsonValue> Items;
        internal Dictionary<string, JsonValue> Members;

        internal JsonValue this[string key]
        {
            get
            {
                if (Members == null) return null;
                JsonValue v;
                return Members.TryGetValue(key, out v) ? v : null;
            }
        }

        internal string String(string key)
        {
            JsonValue v = this[key];
            return v != null && v.Kind == JsonKind.String ? v.Text : null;
        }

        internal static JsonValue Parse(string text)
        {
            int i = 0;
            JsonValue v = ParseValue(text, ref i);
            SkipSpace(text, ref i);
            if (i < text.Length) throw new FormatException("第 " + (i + 1) + " 个字符之后还有多余内容");
            return v;
        }

        private static JsonValue ParseValue(string s, ref int i)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length) throw new FormatException("内容提前结束");

            char c = s[i];
            switch (c)
            {
                case '{': return ParseObject(s, ref i);
                case '[': return ParseArray(s, ref i);
                case '"':
                    return new JsonValue { Kind = JsonKind.String, Text = ParseString(s, ref i) };
                case 't':
                    Expect(s, ref i, "true");
                    return new JsonValue { Kind = JsonKind.Bool, Bool = true };
                case 'f':
                    Expect(s, ref i, "false");
                    return new JsonValue { Kind = JsonKind.Bool, Bool = false };
                case 'n':
                    Expect(s, ref i, "null");
                    return new JsonValue { Kind = JsonKind.Null };
                default:
                    return ParseNumber(s, ref i);
            }
        }

        private static JsonValue ParseObject(string s, ref int i)
        {
            Dictionary<string, JsonValue> members =
                new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            i++;                                        // {
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return new JsonValue { Kind = JsonKind.Object, Members = members }; }

            while (true)
            {
                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException("第 " + (i + 1) + " 个字符处该是键名");
                string key = ParseString(s, ref i);

                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("第 " + (i + 1) + " 个字符处该是冒号");
                i++;

                JsonValue value = ParseValue(s, ref i);
                // 重复键后者覆盖前者：JSON 标准没规定，而清单里出现重复键本身就是作者的错，
                // 覆盖比抛异常温和 —— 至少这个包还能读出来，问题留给 Tonic 去显示。
                members[key] = value;

                SkipSpace(s, ref i);
                if (i >= s.Length) throw new FormatException("对象没有结束");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return new JsonValue { Kind = JsonKind.Object, Members = members }; }
                throw new FormatException("第 " + (i + 1) + " 个字符处该是逗号或右花括号");
            }
        }

        private static JsonValue ParseArray(string s, ref int i)
        {
            List<JsonValue> items = new List<JsonValue>();
            i++;                                        // [
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return new JsonValue { Kind = JsonKind.Array, Items = items }; }

            while (true)
            {
                items.Add(ParseValue(s, ref i));
                SkipSpace(s, ref i);
                if (i >= s.Length) throw new FormatException("数组没有结束");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return new JsonValue { Kind = JsonKind.Array, Items = items }; }
                throw new FormatException("第 " + (i + 1) + " 个字符处该是逗号或右方括号");
            }
        }

        private static string ParseString(string s, ref int i)
        {
            i++;                                        // 开引号
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("字符串没有结束");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }

                if (i >= s.Length) throw new FormatException("转义符后面没有内容");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("\\u 后面不足四个十六进制数字");
                        string hex = s.Substring(i, 4);
                        i += 4;
                        int code;
                        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            throw new FormatException("\\u" + hex + " 不是十六进制");
                        sb.Append((char)code);
                        break;
                    default:
                        throw new FormatException("不认识的转义 \\" + e);
                }
            }
        }

        private static JsonValue ParseNumber(string s, ref int i)
        {
            int start = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' ||
                                    s[i] == '+' || s[i] == '-')) i++;
            string raw = s.Substring(start, i - start);
            double d;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                throw new FormatException("第 " + (start + 1) + " 个字符处的数字读不出来：" + raw);
            return new JsonValue { Kind = JsonKind.Number, Number = d };
        }

        private static void Expect(string s, ref int i, string word)
        {
            if (i + word.Length > s.Length || string.CompareOrdinal(s, i, word, 0, word.Length) != 0)
                throw new FormatException("第 " + (i + 1) + " 个字符处该是 " + word);
            i += word.Length;
        }

        private static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }
    }
}
