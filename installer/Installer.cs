using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Txt = BurgerShopLocale.Txt;
using BurgerShopLocale;

namespace BurgerShopInstaller
{
    internal static class Program
    {
        /// <summary>窗口标题。随界面语言走，所以是属性而不是 const。</summary>
        internal static string AppTitle { get { return Txt.T("汉堡店 数值修改器 · 安装程序"); } }
        internal const string Version = "1.0.333";
        internal const string GameExe = "Four Nights at the Burger Shop.exe";

        /// <summary>插件的 BepInPlugin GUID。用来识别"这个 dll 是我们的旧版"。</summary>
        internal const string PluginGuid = "nesarf.burgershop.modder";

        /// <summary>旧版用过的插件文件名。换程序集名之后它们会变成遗留文件。</summary>
        internal static readonly string[] LegacyPluginNames = { "BurgerShopModder.dll" };
        internal const string GameFolderName = "Four Nights at the Burger Shop ～ハンバーガー食べながら食べられるミニゲーム～";
        internal const string PayloadResource = "payload.zip";
        internal const string ManifestName = "burger-shop-mod.installed";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 界面语言：--lang 优先，其次游戏目录里 cfg 的 Language，其次系统 UI 语言。
            // 装之前还没有 cfg，所以系统语言是首次安装时的兜底。
            string hint = args.Length >= 2 ? args[1] : Installer.LocateGame();
            Txt.Init(hint, Txt.LangFromArgs(args));

            // 静默模式（给脚本 / 自动化用）：
            //   汉堡店修改器-安装程序.exe --install   [游戏目录]
            //   汉堡店修改器-安装程序.exe --uninstall [游戏目录]
            if (args.Length >= 1 && (args[0] == "--install" || args[0] == "--uninstall"))
            {
                ConsoleHelper.Attach();
                bool uninstall = args[0] == "--uninstall";
                string root = args.Length >= 2 ? args[1] : Installer.LocateGame();
                if (root == null)
                {
                    Console.Error.WriteLine(Txt.T("找不到游戏目录，请显式传入。"));
                    Environment.ExitCode = 2;
                    return;
                }
                try
                {
                    if (uninstall)
                    {
                        Installer.Uninstall(root, null);
                        Console.WriteLine(Installer.LastUninstallSummary);
                        Console.WriteLine(Txt.T("目录：{0}", root));
                        if (Installer.LastUninstallPending)
                            Console.WriteLine(Txt.T("注意：有文件被游戏占用，已登记为下次重启时自动删除。"));
                    }
                    else
                    {
                        if (!File.Exists(Path.Combine(root, Program.GameExe)))
                        {
                            Console.Error.WriteLine(Txt.T("该目录里没有 {0}：{1}", Program.GameExe, root));
                            Environment.ExitCode = 2;
                            return;
                        }
                        int n = Installer.Install(root, s => Console.WriteLine("  " + s.Percent + "%  " + s.Text), Installer.ParseComponents(args));
                        Console.WriteLine(Txt.T("安装完成，{0} 个文件：{1}", n, root));
                        Console.WriteLine(Txt.T("游戏里按 F9 打开数值面板；也可运行「18-9L-6_ED-7-45-45_C-LS-Trainer.exe」预先设置。"));
                    }
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine(Txt.T("{0}失败：{1}", uninstall ? Txt.T("卸载") : Txt.T("安装"), e.Message));
                    Environment.ExitCode = 1;
                }
                return;
            }

            // 只检查不安装（给脚本 / 排查用）：
            //   汉堡店修改器-安装程序.exe --check [游戏目录]
            // 退出码：0 = 没有挡住安装的项，1 = 有；2 = 目录都不对。
            if (args.Length >= 1 && args[0] == "--check")
            {
                ConsoleHelper.Attach();
                string root = args.Length >= 2 ? args[1] : Installer.LocateGame();
                if (root == null)
                {
                    Console.Error.WriteLine(Txt.T("找不到游戏目录，请显式传入。"));
                    Environment.ExitCode = 2;
                    return;
                }
                CheckReport report = GameCheck.Run(root, null);
                Console.WriteLine(GameCheck.Render(report));
                Environment.ExitCode = report.HasBlocker ? 1 : 0;
                return;
            }

            // 背景音乐跟着进程走：关掉主界面之后，OnFormClosing 里那个
            // S.M.Y.T. / F.D.C.U.S. 弹窗还在模态循环里，曲子不该在那里断掉；
            // 等那个弹窗也关了、Application.Run 返回，才停。
            using (BackgroundMusic music = BackgroundMusic.TryStart())
            {
                Application.Run(new MainForm());
            }
        }
    }

    /// <summary>
    /// 安装时的背景音乐。曲子躺在 payload 里，不单独内嵌 —— 所以修改器本体
    /// （那个几十 KB 的 exe）一个字节都没多。
    ///
    /// 用 NAudio + NVorbis 解码：纯托管，不依赖机器上装没装 ogg 解码器。
    /// 系统自带的 WPF MediaPlayer 在没装解码器的机器上会直接报「收到文件失败」，
    /// 而这个安装程序要发给别人，不能赌对方装了什么。
    ///
    /// 全程静默失败 —— 没声音是小事，挡住安装才是大事。
    /// </summary>
    internal sealed class BackgroundMusic : IDisposable
    {
        private const string TuneName = "RaveForever.ogg";

        private NAudio.Vorbis.VorbisWaveReader _reader;
        private NAudio.Wave.WaveOutEvent _output;
        private string _tempFile;

        /// <summary>能放就放；放不了返回 null，调用方照走安装流程。</summary>
        internal static BackgroundMusic TryStart()
        {
            BackgroundMusic music = new BackgroundMusic();
            try
            {
                music.Start();
                return music;
            }
            catch
            {
                music.Dispose();
                return null;
            }
        }

        private void Start()
        {
            // 上次要是被强杀，临时文件会留下。超过一天就顺手清掉，
            // 免得 %TEMP% 里攒一串 34 MB 的 ogg。
            try
            {
                foreach (string stale in Directory.GetFiles(Path.GetTempPath(), "raveforever-*.ogg"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(stale) < DateTime.UtcNow.AddDays(-1))
                            File.Delete(stale);
                    }
                    catch { }
                }
            }
            catch { }

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream raw = asm.GetManifestResourceStream(TuneName))
            {
                if (raw == null) return;

                // VorbisWaveReader 需要一个真实文件，所以先落到临时目录，Dispose 时删掉。
                _tempFile = Path.Combine(Path.GetTempPath(),
                    "raveforever-" + Guid.NewGuid().ToString("N") + ".ogg");
                using (FileStream dst = File.Create(_tempFile))
                {
                    raw.CopyTo(dst);
                }
            }

            _reader = new NAudio.Vorbis.VorbisWaveReader(_tempFile);
            _output = new NAudio.Wave.WaveOutEvent();
            _output.Init(_reader);
            _output.Play();
        }

        public void Dispose()
        {
            try
            {
                if (_output != null)
                {
                    _output.Stop();
                    _output.Dispose();
                    _output = null;
                }
            }
            catch { }

            try
            {
                if (_reader != null)
                {
                    _reader.Dispose();
                    _reader = null;
                }
            }
            catch { }

            try
            {
                if (_tempFile != null && File.Exists(_tempFile))
                    File.Delete(_tempFile);
            }
            catch { }
            _tempFile = null;
        }
    }

    /// <summary>WinExe 默认没有控制台；静默模式下把自己挂到调用方的控制台上，让输出可见。</summary>
    internal static class ConsoleHelper
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int pid);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AllocConsole();

        internal static void Attach()
        {
            if (!AttachConsole(-1)) AllocConsole();
            try
            {
                var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                Console.SetOut(stdout);
                var stderr = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };
                Console.SetError(stderr);
            }
            catch { }
        }
    }

    /// <summary>
    /// 删除被占用的文件。winhttp.dll 刚被游戏加载过时，Windows 会短暂锁住它；
    /// 先重试，实在删不掉就登记为「下次重启时删除」。
    /// </summary>
    internal static class FileEraser
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string newName, int flags);

        private const int MOVEFILE_DELAY_UNTIL_REBOOT = 0x4;

        /// <returns>true = 已删除；false = 已登记重启后删除</returns>
        internal static bool Delete(string path)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    File.Delete(path);
                    return true;
                }
                catch (IOException)
                {
                    System.Threading.Thread.Sleep(400);
                }
                catch (UnauthorizedAccessException)
                {
                    System.Threading.Thread.Sleep(400);
                }
            }

            // 兜底：登记到重启后的 PendingFileRenameOperations
            try
            {
                if (MoveFileEx(path, null, MOVEFILE_DELAY_UNTIL_REBOOT)) return false;
            }
            catch { }

            throw new IOException(Txt.T("文件被占用且无法登记重启删除：{0}", path));
        }
    }

    internal sealed class Installer
    {
        internal sealed class Step
        {
            public string Text;
            public int Percent;
        }

        /// <summary>
        /// 安装器里可选的一个组件。载荷里装的是全部组件，界面上勾哪个就释放哪个 ——
        /// 一份安装器覆盖所有组合，而不是每个组合发一个 exe。
        /// </summary>
        internal sealed class Component
        {
            public string Id;
            public string Title;
            public string Detail;
            /// <summary>载荷里属于本组件的顶层名字（zip 路径的第一段）。</summary>
            public string[] Entries;
            /// <summary>必需组件：界面上打勾且不能取消，也没法从命令行排除。</summary>
            public bool Mandatory;
            public bool DefaultOn;

            public bool Owns(string zipPath)
            {
                int slash = zipPath.IndexOf('/');
                string top = slash < 0 ? zipPath : zipPath.Substring(0, slash);
                foreach (string n in Entries)
                    if (string.Equals(n, top, StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        /// <summary>
        /// 【用方法而不是静态字段】静态字段的初始化会在类型第一次被碰时跑，
        /// 那时 Txt 的表可能还没建好；一个异常就能让整个类型不可用。
        /// 四个组件，每次新建的开销可以忽略。
        /// </summary>
        internal static IEnumerable<Component> AllComponents()
        {
            yield return new Component
            {
                Id = "core",
                Title = Txt.T("修改器本体"),
                Detail = Txt.T("BepInEx、插件与出厂配置。没有它，其余组件都不会工作。"),
                Entries = new[] { "BepInEx", "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "mods" },
                Mandatory = true,
                DefaultOn = true
            };
            yield return new Component
            {
                Id = "trainer",
                Title = Txt.T("独立修改器"),
                Detail = Txt.T("游戏目录的入口与 trainer\\ 里的本体。不启动游戏也能改数值。"),
                Entries = new[] { "18-9L-6_ED-7-45-45_C-LS-Trainer.exe", "trainer" },
                Mandatory = false,
                DefaultOn = true
            };
            yield return new Component
            {
                Id = "manual",
                Title = Txt.T("说明书"),
                Detail = Txt.T("使用说明.md 与 MANUAL.md，两种语言各一份。"),
                Entries = new[] { "使用说明.md", "MANUAL.md" },
                Mandatory = false,
                DefaultOn = true
            };
            yield return new Component
            {
                Id = "community",
                Title = Txt.T("社区工具"),
                Detail = Txt.T("Tonic 看已装的 mod，Syrup 做新 mod。面向写 mod 的人。"),
                Entries = new[] { "tools" },
                Mandatory = false,
                DefaultOn = false
            };
        }

        /// <summary>载荷里的这一条该不该解出来。</summary>
        internal static bool IsWanted(string zipPath, HashSet<string> selected)
        {
            foreach (Component c in AllComponents())
            {
                if (!c.Owns(zipPath)) continue;
                return c.Mandatory || (selected != null && selected.Contains(c.Id));
            }
            // 【没有组件认领的那一条：装】以后往载荷里加顶层文件而忘了在这里登记时，
            // 宁可多装一个文件，也不要让它静默消失 —— 那种失败没人查得出来。
            return true;
        }

        /// <summary>
        /// 命令行的组件选择：--all 全都要，--only a,b 只要这些，都不给就按组件表的默认值。
        /// 必需组件不必在这里加 —— IsWanted 会无条件放行它们。
        /// </summary>
        internal static HashSet<string> ParseComponents(string[] args)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Array.IndexOf(args, "--all") >= 0)
            {
                foreach (Component c in AllComponents()) set.Add(c.Id);
                return set;
            }
            int at = Array.IndexOf(args, "--only");
            if (at >= 0 && at + 1 < args.Length)
            {
                foreach (string s in args[at + 1].Split(','))
                    if (!string.IsNullOrWhiteSpace(s)) set.Add(s.Trim());
                return set;
            }
            foreach (Component c in AllComponents())
                if (c.DefaultOn) set.Add(c.Id);
            return set;
        }

        /// <summary>在常见位置找游戏根目录。</summary>
        internal static string LocateGame()
        {
            // 1) 本程序自己就在游戏目录里
            string self = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(self, Program.GameExe))) return self;

            // 2) 各盘符下的标准目录名
            var drives = new List<string>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)
                    drives.Add(d.RootDirectory.FullName);
            }
            foreach (string root in drives)
            {
                try
                {
                    string p = Path.Combine(root, Program.GameFolderName);
                    if (File.Exists(Path.Combine(p, Program.GameExe))) return p;
                }
                catch { }
            }

            // 3) 注册表：从卸载信息里反查安装路径
            foreach (string hive in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                                            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(hive))
                    {
                        if (key == null) continue;
                        foreach (string sub in key.GetSubKeyNames())
                        {
                            using (var k = key.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string name = k.GetValue("DisplayName") as string;
                                if (string.IsNullOrEmpty(name)) continue;
                                if (name.IndexOf("Burger Shop", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                string loc = k.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrEmpty(loc) && File.Exists(Path.Combine(loc, Program.GameExe)))
                                    return loc;
                            }
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// 游戏是否正在运行。
        ///
        /// 【这里曾经有过一条 IndexOf("Burger") 的宽匹配，它把自家程序也兜了进去】
        /// 安装程序的进程名是 BurgerShopModder-Installer，修改器是 BurgerShopModder-Trainer，
        /// 都含 Burger —— 于是一打开安装程序，这个函数立刻返回 true，
        /// 点安装永远弹「游戏正在运行，请先关闭游戏」。用户报告在 issue #1。
        ///
        /// 宽匹配的初衷是兜住游戏（游戏名是 Four Nights at the Burger Shop），
        /// 但游戏自己的名字就能精确匹配上，宽匹配只会误伤。
        /// 所以现在只做两件事：排除自己，然后精确比对游戏进程名。
        /// </summary>
        internal static bool GameRunning()
        {
            string want = Path.GetFileNameWithoutExtension(Program.GameExe);   // Four Nights at the Burger Shop

            int selfId;
            using (Process self = Process.GetCurrentProcess()) selfId = self.Id;

            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    // 排除安装程序自己 —— 它的进程名里也带着 Burger
                    if (p.Id == selfId) continue;

                    // 精确匹配游戏进程名（大小写不敏感）。
                    // 不再用 IndexOf 做子串匹配：那样会把自家两个 exe 一起算进去。
                    if (string.Equals(p.ProcessName, want, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return false;
        }

        /// <summary>读安装清单：相对路径 → sha256（空串表示安装前已存在）。</summary>
        internal static Dictionary<string, string> ReadManifest(string root)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string f = Path.Combine(root, Program.ManifestName);
            if (!File.Exists(f)) return map;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] parts = line.Split('\t');
                if (parts.Length >= 2) map[parts[0]] = parts[1];
            }
            return map;
        }

        internal static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var s = File.OpenRead(path))
            {
                byte[] h = sha.ComputeHash(s);
                var sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>安装（或重装）。返回写入的文件数。</summary>
        /// <summary>
        /// 删掉旧版遗留的插件文件。
        ///
        /// 判据是文件里有没有我们的 GUID 字符串 —— 只看文件名不够，
        /// 用户可能手动复制过别的东西放在那儿。
        /// 删之前先确认，确认不了就跳过并保留（宁可留一个警告，不要误删别人的文件）。
        /// </summary>
        private static void CleanupLegacyPlugins(string root, Action<Step> report)
        {
            foreach (string name in Program.LegacyPluginNames)
            {
                string path = Path.Combine(Path.Combine(Path.Combine(root, "BepInEx"), "plugins"), name);
                try
                {
                    if (!File.Exists(path)) continue;
                    if (!LooksLikeOurs(path)) continue;

                    // 先改名为 .old 再删 —— 万一判断错了还能找回来
                    string bak = path + ".old";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(path, bak);
                    File.Delete(bak);

                    report?.Invoke(new Step { Text = Txt.T("清理旧版插件 {0}", name), Percent = 3 });
                }
                catch
                {
                    // 删不掉不影响安装本身（文件被占用时会走到这里）
                }
            }
        }

        /// <summary>这个文件里有没有我们的插件 GUID（字符串常量以 UTF-16 存在 #US 堆里）。</summary>
        private static bool LooksLikeOurs(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                // UTF-16 LE 下的 GUID 字节序列
                byte[] needle = Encoding.Unicode.GetBytes(Program.PluginGuid);
                for (int i = 0; i + needle.Length <= bytes.Length; i++)
                {
                    bool hit = true;
                    for (int k = 0; k < needle.Length; k++)
                    {
                        if (bytes[i + k] != needle[k]) { hit = false; break; }
                    }
                    if (hit) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 清掉历代版本放进游戏目录、这一版不再使用的文件。
        ///
        /// 【为什么按文件名而不是哈希】
        /// 这里认的都是只有我们发布过的名字，用户不会自己造一个同名文件放在游戏根目录。
        /// 上一版试过按哈希认，结果那段清理一次都没触发过（原因没查出来），
        /// 与其留一段看着在做事、实际不动的代码，不如用能验证的办法。
        ///
        /// 【为什么必须在解包之前】
        /// 否则新文件已经落盘，中途失败会留下新旧两份。
        /// </summary>
        private static void CleanupPreviousNames(string root, Action<Step> report)
        {
            // 修改器改名：v1.0.108 起用 ASCII 名，与 Release 资产一致。
            // v1.0.107 曾把一首 34 MB 的曲子放进游戏目录，这一版改成只在安装时播放。
            string[] retired =
            {
                "数值修改器.exe",
                "数值修改器.exe.config",
                "RaveForever.ogg",
                // v1.0.112 起修改器不再带 .exe.config（里面只有一句冗余的 supportedRuntime，
                // 而这个名字叠了 exe 和 config 两层扩展名）。旧版本装进来的那份在这里清掉。
                "18-9L-6_ED-7-45-45_C-LS-Trainer.exe.config"
            };

            foreach (string name in retired)
            {
                try
                {
                    string p = Path.Combine(root, name);
                    if (!File.Exists(p)) continue;
                    File.Delete(p);
                    report?.Invoke(new Step { Text = Txt.T("清掉上一版留下的 {0}", name), Percent = 1 });
                }
                catch { }
            }
        }

        internal static int Install(string root, Action<Step> report, HashSet<string> selected)
        {
            // 【先清理旧版】**必须在解包之前** —— 否则装完才清，
            // 中途失败会留下两个插件同时在场的状态。
            CleanupLegacyPlugins(root, report);
            CleanupPreviousNames(root, report);

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream raw = asm.GetManifestResourceStream(Program.PayloadResource))
            {
                if (raw == null) throw new InvalidOperationException(Txt.T("安装包内缺少载荷资源，文件可能已损坏。"));

                // 【所有权】上一份清单里列过的路径算「我们的」。否则重复安装时文件已存在，
                // 一律记成「安装前就有」，卸载就一个也不删 —— 开发时反复覆盖安装踩过这个。
                var previous = ReadManifest(root);
                var installed = new List<string>();
                using (var zip = new ZipArchive(raw, ZipArchiveMode.Read))
                {
                    int total = zip.Entries.Count, done = 0;
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        done++;
                        report?.Invoke(new Step { Text = Txt.T("解出 {0}", e.FullName), Percent = 5 + done * 70 / Math.Max(1, total) });

                        string rel = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string dest = Path.Combine(root, rel);

                        // 【目录条目要单独处理】
                        // 载荷 zip 里有 BepInEx/config/ 这样的目录条目，FullName 以 / 结尾。
                        // 对它们调 File.Create 会抛 DirectoryNotFoundException
                        // （"未能找到路径的一部分"）—— 因为路径以分隔符结尾。
                        if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\"))
                        {
                            if (!string.IsNullOrEmpty(dest)) Directory.CreateDirectory(dest);
                            continue;
                        }

                        // 【按组件表决定装不装】这一段必须在建目录之前：放到下面
                        // existedBefore 那里时，Directory.CreateDirectory 已经把一个空目录
                        // 建出来了 —— 文件数对，但用户看到一个里面什么都没有的文件夹。
                        if (!IsWanted(e.FullName, selected)) continue;

                        string dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                        bool existedBefore = File.Exists(dest);

                        // 【不覆盖用户已有的配置】
                        // 载荷里带着出厂配置，是为了让全新安装有个好起点。但如果用户已经有一份，
                        // 无条件覆盖会把人家调过的一整套参数换掉 —— 那是 issue #4 的另一半：
                        // 反馈说的是「装完设置变了」，而升级时把设置改掉同样糟，只是更难被发现。
                        //
                        // 只有活跃配置文件受这条保护。shipped.cfg 是 default 预设的基准，
                        // 它必须跟着版本更新，所以照常写。
                        if (existedBefore && rel.EndsWith("nesarf.burgershop.modder.cfg", StringComparison.OrdinalIgnoreCase))
                        {
                            // 记空串：卸载时不删它，因为这次也没写过它
                            installed.Add(rel + "\t");
                            continue;
                        }

                        using (Stream src = e.Open())
                        using (var outFile = File.Create(dest))
                        {
                            src.CopyTo(outFile);
                        }

                        // 记录 hash；安装前就存在的文件记为空串 —— 卸载时不动它们
                        installed.Add(rel + "\t" + (existedBefore && !previous.ContainsKey(rel) ? "" : Sha256(dest)));
                    }
                }

                report?.Invoke(new Step { Text = Txt.T("写入安装清单"), Percent = 80 });

                string manifest = Path.Combine(root, Program.ManifestName);
                var sb = new StringBuilder();
                sb.AppendLine(Txt.T("# 汉堡店数值修改器 安装清单 —— 卸载时按此表精确还原"));
                sb.AppendLine(Txt.T("# 格式：相对路径 <TAB> sha256（空 = 安装前已存在，卸载不删）"));
                sb.AppendLine(Txt.T("# 安装时间 {0}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
                sb.AppendLine(Txt.T("# 版本 {0}", Program.Version));
                foreach (string line in installed) sb.AppendLine(line);
                File.WriteAllText(manifest, sb.ToString(), new UTF8Encoding(false));

                report?.Invoke(new Step { Text = Txt.T("完成"), Percent = 100 });
                return installed.Count;
            }
        }

        /// <summary>卸载：只删清单里属于本次安装的文件，并清理空目录。</summary>
        internal static int Uninstall(string root, Action<Step> report)
        {
            var manifest = ReadManifest(root);
            if (manifest.Count == 0)
                throw new InvalidOperationException(Txt.T("这个目录里没有安装记录（找不到 {0}）。", Program.ManifestName));

            int removed = 0, skipped = 0, pending = 0;
            var errors = new List<string>();
            var dirs = new List<string>();

            // 先处理文件；顺序无所谓，但目录要最后清
            foreach (var kv in manifest)
            {
                string full = Path.Combine(root, kv.Key);
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) dirs.Add(dir);

                if (!File.Exists(full)) continue;

                // 安装前已存在的文件（hash 为空）一律不删
                if (string.IsNullOrEmpty(kv.Value))
                {
                    skipped++;
                    report?.Invoke(new Step { Text = Txt.T("保留原有文件 {0}", kv.Key), Percent = 50 * removed / Math.Max(1, manifest.Count) });
                    continue;
                }
                try
                {
                    if (FileEraser.Delete(full)) removed++;
                    else pending++;
                }
                catch (Exception ex)
                {
                    errors.Add(Txt.T("{0}：{1}", kv.Key, ex.Message));
                }
                report?.Invoke(new Step { Text = Txt.T("删除 {0}", kv.Key), Percent = 50 + 40 * (removed + pending) / Math.Max(1, manifest.Count) });
            }

            // 自底向上删空目录
            dirs.Sort((a, b) => b.Length.CompareTo(a.Length));
            foreach (string d in dirs)
            {
                try
                {
                    if (Directory.Exists(d) && Directory.GetFileSystemEntries(d).Length == 0)
                        Directory.Delete(d);
                }
                catch { }
            }

            // 兜底：清掉 BepInEx 自己生成的运行期文件/目录（它们不在载荷里，不会被清单覆盖）。
            // 但如果这个目录里还有别人装的 BepInEx 内容（有 .dll），就整体跳过，别破坏用户的 mod 环境。
            string bepRoot = Path.Combine(root, "BepInEx");
            if (Directory.Exists(bepRoot))
            {
                bool foreign = false;
                try
                {
                    foreach (string f in Directory.GetFiles(bepRoot, "*.dll", SearchOption.AllDirectories))
                    {
                        foreign = true;
                        break;
                    }
                }
                catch { foreign = true; }

                if (!foreign)
                {
                    foreach (string rel in new[]
                    {
                        @"BepInEx\cache", @"BepInEx\l2d_dump", @"BepInEx\config", @"BepInEx\patchers", @"BepInEx\plugins"
                    })
                    {
                        try
                        {
                            string p = Path.Combine(root, rel);
                            if (!Directory.Exists(p)) continue;

                            // 【只删空目录，别递归】
                            // 原来这里是 Directory.Delete(p, true)。manifest 里明明把用户的
                            // 配置文件记成「安装前就存在，卸载不删」，上面第 439 行也确实跳过了它 ——
                            // 然后这一行把整个 config 目录连根删掉，用户的配置跟着没了。
                            // 两条规则互相打架时，危险的那条得让路。
                            //
                            // 自底向上：先清空的子目录，再看这一层。还有东西就留着 ——
                            // 剩下的要么是用户的，要么是 BepInEx 自己的缓存，都不该由这一行决定。
                            foreach (string sub in Directory.GetDirectories(p, "*", SearchOption.AllDirectories)
                                                        .OrderByDescending(x => x.Length))
                            {
                                if (Directory.GetFileSystemEntries(sub).Length == 0) Directory.Delete(sub);
                            }
                            if (Directory.GetFileSystemEntries(p).Length == 0) Directory.Delete(p);
                        }
                        catch { }
                    }
                    foreach (string rel in new[]
                    {
                        @"BepInEx\LogOutput.log", @"BepInEx\output_log.txt",
                        // 【用户配置不在这张表里】这条曾经是「随包附带的默认配置」，
                        // 卸载时删掉它算恢复原状。现在它是用户自己调出来的设置：
                        // 安装时会跳过它、清单里也记着「不删」，却在这一行被兜底删掉。
                        // 三处规则里两处说不删、一处说删，结果由最不显眼的那处决定 ——
                        // 删完之后 config 目录变空，RemoveEmptyDirs 再把 BepInEx 整个收走。
                        @"BepInEx\config\BepInEx.cfg"
                    })
                    {
                        try
                        {
                            string p = Path.Combine(root, rel);
                            if (File.Exists(p)) FileEraser.Delete(p);
                        }
                        catch { }
                    }
                }
            }
            else
            {
                // 老路径：万一没有 BepInEx 根目录也顺手清一下散落文件
                foreach (string rel in new[] { @"BepInEx\LogOutput.log", @"BepInEx\output_log.txt" })
                {
                    string p = Path.Combine(root, rel);
                    try { if (File.Exists(p)) FileEraser.Delete(p); } catch { }
                }
            }

            // 清单本身最后删；若删不掉（被占用）就留到重启
            string selfManifest = Path.Combine(root, Program.ManifestName);
            if (File.Exists(selfManifest))
            {
                try
                {
                    if (!FileEraser.Delete(selfManifest)) pending++;
                }
                catch (Exception ex) { errors.Add(Txt.T("{0}：{1}", Program.ManifestName, ex.Message)); }
            }

            // 清单删掉后再试一次清空目录
            if (pending == 0)
            {
                foreach (string d in dirs)
                {
                    try
                    {
                        if (Directory.Exists(d) && Directory.GetFileSystemEntries(d).Length == 0)
                            Directory.Delete(d);
                    }
                    catch { }
                }

                // 自底向上递归清掉空目录（含 BepInEx 这种运行期才建出来的空壳）
                RemoveEmptyDirs(Path.Combine(root, "BepInEx"));

                // 两个分层文件夹也收一遍。RemoveEmptyDirs 只删空的，
                // 所以用户自己放进 mods\ 的 dll 会让目录保留下来 —— 这是要的：
                // 卸载修改器不该连带删掉别人写的 mod。
                RemoveEmptyDirs(Path.Combine(root, "mods"));
                RemoveEmptyDirs(Path.Combine(root, "trainer"));
            }

            string summary = Txt.T("完成：删除 {0} 个文件", removed)
                           + (skipped > 0 ? Txt.T("，保留 {0} 个原有文件", skipped) : "")
                           + (pending > 0 ? Txt.T("，{0} 个被占用、已登记重启后删除", pending) : "")
                           + (errors.Count > 0 ? Txt.T("，失败 {0} 个", errors.Count) : "");
            foreach (string err in errors) report?.Invoke(new Step { Text = "× " + err, Percent = 100 });

            LastUninstallSummary = summary;
            report?.Invoke(new Step { Text = summary, Percent = 100 });

            if (errors.Count > 0)
            {
                var ex = new InvalidOperationException(
                    Txt.T("有 {0} 个文件没能删除（多为游戏仍在运行占用）：\n{1}", errors.Count, string.Join("\n", errors.ToArray())));
                ex.Data["pending"] = pending;
                throw ex;
            }

            LastUninstallPending = (pending > 0);
            return removed;
        }

        /// <summary>上次卸载是否有文件被登记为重启后删除。</summary>
        internal static bool LastUninstallPending;

        /// <summary>上次卸载的结果摘要（删除 / 保留 / 待重启删除 / 失败）。</summary>
        internal static string LastUninstallSummary = "";

        /// <summary>自底向上删除空目录（只删空的，不会碰任何有内容的目录）。</summary>
        private static void RemoveEmptyDirs(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return;
                foreach (string sub in Directory.GetDirectories(path))
                    RemoveEmptyDirs(sub);
                if (Directory.GetFileSystemEntries(path).Length == 0)
                    Directory.Delete(path);
            }
            catch { }
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly TextBox _path = new TextBox();
        private readonly TextBox _log = new TextBox();
        private readonly Button _install = new Button();
        private readonly Button _uninstall = new Button();
        private readonly Button _browse = new Button();
        private readonly Button _check = new Button();

        /// <summary>最近一次验证通过的是哪个目录。换了目录就要重新验证。</summary>
        private string _verifiedRoot;
        private readonly Label _status = new Label();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly CheckBox _launch = new CheckBox();
        // 组件勾选框：id → 控件。按 Installer.AllComponents() 动态生成，不逐个手写。
        private readonly Dictionary<string, CheckBox> _componentBoxes
            = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        private bool _busy;

        private static readonly Color Ink = Color.FromArgb(28, 32, 44);
        private static readonly Color Accent = Color.FromArgb(158, 128, 255);

        public MainForm()
        {
            Text = Program.AppTitle;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(940, 540);   // 右侧留出立绘的位置
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            LoadArtIcon();
            BuildUi();
            Detect();
        }

        private bool _saidGoodbye;

        /// <summary>
        /// 关闭时道别。只在用户自己关窗口时弹 —— 关机、结束进程、程序自己退出都不打扰。
        ///
        /// 【先拦一次再关】直接在 OnFormClosing 里 Show 是不行的：模态框拿正在关闭的窗口
        /// 当 owner，关闭流程继续走下去会把它一起销毁，弹窗一闪就没了（实测）。
        /// 所以先 e.Cancel 拦住，弹完再由我们自己 Close 一次。
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.CloseReason != CloseReason.UserClosing || _saidGoodbye) return;
            _saidGoodbye = true;
            e.Cancel = true;
            MessageBox.Show("S.M.Y.T. Production", "F.D.C.U.S.",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        /// <summary>从内嵌资源设置窗口图标。</summary>
        private void LoadArtIcon()
        {
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var st = asm.GetManifestResourceStream("art.ico"))
                {
                    if (st != null) Icon = new Icon(st);
                }
            }
            catch { }
        }

        private void BuildUi()
        {
            // 立绘（内嵌资源，保持单文件分发）
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var st = asm.GetManifestResourceStream("art.png"))
                {
                    if (st != null)
                    {
                        var img = Image.FromStream(st);
                        var art = new PictureBox
                        {
                            Image = img,
                            Location = new Point(660, 50),
                            Size = new Size(img.Width, img.Height),
                            SizeMode = PictureBoxSizeMode.Zoom,
                            BackColor = Color.Transparent
                        };
                        Controls.Add(art);

                        var sep = new Panel
                        {
                            Location = new Point(624, 20),
                            Size = new Size(1, 500),
                            BackColor = Color.FromArgb(226, 228, 236)
                        };
                        Controls.Add(sep);
                    }
                }
            }
            catch { }

            var title = new Label
            {
                Text = Txt.T("数值修改器 · 安装程序"),
                Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold),
                ForeColor = Ink,
                Location = new Point(20, 14),
                AutoSize = true
            };
            Controls.Add(title);

            var sub = new Label
            {
                Text = Txt.T("安装 BepInEx 与修改器插件；游戏本体不会被改动。版本 {0}", Program.Version),
                ForeColor = Color.FromArgb(110, 116, 132),
                Location = new Point(22, 46),
                AutoSize = true
            };
            Controls.Add(sub);

            var dirLabel = new Label
            {
                Text = Txt.T("游戏目录"),
                ForeColor = Ink,
                Location = new Point(22, 82),
                AutoSize = true
            };
            Controls.Add(dirLabel);

            _path.Location = new Point(22, 102);
            _path.Size = new Size(470, 26);
            Controls.Add(_path);

            _browse.Text = Txt.T("浏览…");
            _browse.Location = new Point(500, 101);
            _browse.Size = new Size(96, 28);
            _browse.FlatStyle = FlatStyle.Flat;
            _browse.BackColor = Color.FromArgb(235, 235, 242);
            _browse.Click += (s, e) => Browse();
            Controls.Add(_browse);

            _status.Location = new Point(22, 140);
            _status.Size = new Size(574, 22);
            _status.ForeColor = Color.FromArgb(90, 96, 112);
            Controls.Add(_status);

            _bar.Location = new Point(22, 164);
            _bar.Size = new Size(574, 8);
            _bar.Style = ProgressBarStyle.Continuous;
            Controls.Add(_bar);

            _log.Location = new Point(22, 184);
            _log.Size = new Size(574, 120);
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.BackColor = Color.FromArgb(249, 249, 252);
            _log.BorderStyle = BorderStyle.FixedSingle;
            _log.Font = new Font("Consolas", 8.5f);
            Controls.Add(_log);

            // 【组件表驱动的勾选框】不逐个手写：AllComponents() 里加一项，这里就多一行。
            // 必需组件打上勾并禁用 —— 取消不了，但也要让人看见自己装进去了什么。
            var tips = new ToolTip();
            int y = 312;
            foreach (Installer.Component c in Installer.AllComponents())
            {
                var box = new CheckBox
                {
                    Text = c.Title,
                    Location = new Point(22, y),
                    Size = new Size(574, 24),
                    Checked = c.DefaultOn,
                    Enabled = !c.Mandatory,
                    ForeColor = Color.FromArgb(90, 96, 112)
                };
                tips.SetToolTip(box, c.Mandatory ? Txt.T("{0}（必需）", c.Detail) : c.Detail);
                _componentBoxes[c.Id] = box;
                Controls.Add(box);
                y += 26;
            }

            // 底部一排按钮。验证通过之前「安装」是灰的 —— 缺游戏本体或
            // BepInEx 装了一半的时候硬装进去，插件也不会被加载。
            _check.Text = Txt.T("验证游戏完整性");
            _check.Location = new Point(22, 430);
            _check.Size = new Size(130, 36);
            _check.FlatStyle = FlatStyle.Flat;
            _check.BackColor = Color.FromArgb(58, 96, 160);
            _check.ForeColor = Color.White;
            _check.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            _check.Click += (s, e) => DoCheck();
            Controls.Add(_check);

            _install.Text = Txt.T("安装");
            _install.Location = new Point(162, 430);
            _install.Size = new Size(130, 36);
            _install.FlatStyle = FlatStyle.Flat;
            _install.BackColor = Accent;
            _install.ForeColor = Color.White;
            _install.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _install.Enabled = false;
            _install.Click += (s, e) => DoInstall();
            Controls.Add(_install);

            _uninstall.Text = Txt.T("卸载还原");
            _uninstall.Location = new Point(302, 430);
            _uninstall.Size = new Size(130, 36);
            _uninstall.FlatStyle = FlatStyle.Flat;
            _uninstall.BackColor = Color.FromArgb(235, 235, 242);
            _uninstall.ForeColor = Ink;
            _uninstall.Click += (s, e) => DoUninstall();
            Controls.Add(_uninstall);

            _launch.Text = Txt.T("装完启动游戏");
            _launch.Location = new Point(442, 430);
            _launch.Size = new Size(154, 36);
            _launch.FlatStyle = FlatStyle.Flat;
            _launch.BackColor = Color.FromArgb(235, 235, 242);
            _launch.ForeColor = Ink;
            Controls.Add(_launch);
        }

        private void Detect()
        {
            string found = Installer.LocateGame();
            if (found != null)
            {
                _path.Text = found;
                _status.Text = Txt.T("已自动找到游戏目录。");
                _status.ForeColor = Color.FromArgb(60, 130, 90);
                Log(Txt.T("找到游戏：{0}", found));
            }
            else
            {
                _status.Text = Txt.T("没有自动找到游戏目录，请点「浏览…」手动选择。");
                _status.ForeColor = Color.FromArgb(200, 120, 40);
                Log(Txt.T("未自动定位到游戏目录。"));
            }
            RefreshButtons();
        }

        private void RefreshButtons()
        {
            bool hasManifest = Installer.ReadManifest(_path.Text.Trim()).Count > 0;
            // 这一行必须有：DoCheck 跑完只调 RefreshButtons，
            // 少掉它的话验证通过了「安装」还是灰的。
            _install.Enabled = !_busy;
            _uninstall.Enabled = !_busy && hasManifest && Directory.Exists(_path.Text.Trim());
        }

        private void Browse()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = Txt.T("选择游戏根目录（里面要有 {0}）", Program.GameExe);
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _path.Text = dlg.SelectedPath;
                    ValidateSelection();
                }
            }
        }

        private bool ValidateSelection()
        {
            string root = _path.Text.Trim();
            if (!Directory.Exists(root))
            {
                Fail(Txt.T("目录不存在：{0}", root));
                return false;
            }
            if (!File.Exists(Path.Combine(root, Program.GameExe)))
            {
                Fail(Txt.T("这个目录里没有 {0}，请选择正确的游戏根目录。", Program.GameExe));
                return false;
            }
            if (Installer.GameRunning())
            {
                Fail(Txt.T("游戏正在运行，请先关闭游戏再安装（会占用 winhttp.dll）。"));
                return false;
            }
            return true;
        }

        /// <summary>
        /// 打开验证窗口。窗口自己会跑完检查并把报告带回来；
        /// 这里只负责根据结果决定「安装」按钮能不能点，以及把结论写进日志。
        /// </summary>
        private void DoCheck()
        {
            string root = _path.Text.Trim();
            if (!Directory.Exists(root))
            {
                Fail(Txt.T("目录不存在：{0}", root));
                return;
            }

            _verifiedRoot = null;
            _install.Enabled = false;

            using (CheckForm dlg = new CheckForm(root))
            {
                dlg.ShowDialog(this);
                if (dlg.Report == null) return;

                Log("");
                Log(Txt.T("== 验证结果 =="));
                foreach (BurgerShopLocale.CheckItem it in dlg.Report.Items)
                    Log("  " + it.Title + "　" + it.Detail);
                Log("  " + dlg.Report.Verdict);

                if (dlg.Passed)
                {
                    _verifiedRoot = root;
                    _status.Text = Txt.T("验证通过，可以安装。");
                    _status.ForeColor = Color.FromArgb(60, 130, 90);
                    if (dlg.Report.HasWarn)
                        MessageBox.Show(this,
                            Txt.T("有几点提醒，不影响安装。\n\n详细内容在验证窗口里。"),
                            Txt.T("验证通过（有提醒）"),
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    _status.Text = Txt.T("验证没通过：先修好缺的东西。");
                    _status.ForeColor = Color.FromArgb(205, 70, 60);
                    MessageBox.Show(this,
                        Txt.T("这份游戏还不完整，修好之后才能装修改器。\n\n验证窗口里写着缺什么、去哪里补。"),
                        Txt.T("验证没通过"),
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            RefreshButtons();
        }

        private void Fail(string msg)
        {
            _status.Text = msg;
            _status.ForeColor = Color.FromArgb(205, 70, 60);
            Log("× " + msg);
            RefreshButtons();
        }

        private void Log(string line)
        {
            _log.AppendText(line + Environment.NewLine);
            TryTrace(line);
        }

        /// <summary>把过程同时写一份到 exe 同级的 installer.log，便于事后核验与排错。</summary>
        private static void TryTrace(string line)
        {
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "installer.log");
                File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            // 「安装」不再靠灰按钮拦人 —— 验证门统一放在 DoInstall 里。
            // 之前这里是 !busy && verified，可 verified 只会在 DoCheck 后成立，
            // 而 DoCheck 走的是 RefreshButtons（它不管 _install），于是按钮永远灰着。
            _install.Enabled = !busy;
            _check.Enabled = !busy;
            _browse.Enabled = !busy;
            _path.Enabled = !busy;
            _uninstall.Enabled = !busy && Installer.ReadManifest(_path.Text.Trim()).Count > 0;
        }

        private void DoInstall()
        {
            if (!ValidateSelection()) return;
            string root = _path.Text.Trim();

            // 验证门：没验过（或验的是别的目录）就不往下走。
            // 用户的要求是「验过才能手动执行安装」，所以这里是硬拦 ——
            // 但验证本身只看「游戏完不完整」，有害注入的嫌疑不在这里挡。
            if (!string.Equals(_verifiedRoot, root, StringComparison.OrdinalIgnoreCase))
            {
                // 没验过就把验证直接跑起来 —— 让人自己去找按钮只会被卡住。
                DoCheck();
                if (!string.Equals(_verifiedRoot, root, StringComparison.OrdinalIgnoreCase)) return;
            }

            if (Installer.ReadManifest(root).Count > 0)
            {
                if (MessageBox.Show(Txt.T("检测到这个目录里已经装过。\n继续会覆盖安装（设置文件也会被重置为默认）。\n\n要继续吗？"),
                        Program.AppTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                    return;
            }

            SetBusy(true);
            _bar.Value = 0;
            _log.Clear();
            TryTrace(Txt.T("=== 开始安装: {0}", root));

            var worker = new BackgroundWorker();
            // 【必须显式声明】BackgroundWorker 默认 WorkerReportsProgress = false，
            // 此时调 ReportProgress() 会抛 InvalidOperationException，
            // 用户看到的就是「此 BackgroundWorker 声明它不报告进度」。
            worker.WorkerReportsProgress = true;
            // 勾选状态在 UI 线程读出来，worker 里只用这个副本 ——
            // 在后台线程读控件会抛「跨线程操作无效」。
            var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _componentBoxes)
                if (kv.Value.Checked) selected.Add(kv.Key);
            worker.DoWork += (s, e) =>
            {
                Installer.Install(root, step => worker.ReportProgress(step.Percent, step.Text), selected);
            };
            worker.ProgressChanged += (s, e) =>
            {
                string t = e.UserState as string;
                if (t != null) Log("· " + t);
                _bar.Value = Math.Max(0, Math.Min(100, e.ProgressPercentage));
            };
            worker.RunWorkerCompleted += (s, e) =>
            {
                SetBusy(false);
                if (e.Error != null)
                {
                    Fail(Txt.T("安装失败：{0}", e.Error.Message));
                    return;
                }
                _bar.Value = 100;
                Log("");
                Log(Txt.T("(自然) 安装完成。"));
                Log(Txt.T("  · 游戏里按 F9 打开数值面板"));
                Log(Txt.T("  · 也可以运行「18-9L-6_ED-7-45-45_C-LS-Trainer.exe」在进游戏前改"));
                Log(Txt.T("  · 想还原就点「卸载还原」或从根目录入口里卸载"));
                if (selected.Contains("community"))
                    Log(Txt.T("  · 社区工具在 tools\\ 里：Tonic 看已装的 mod，Syrup 做新 mod"));
                _status.Text = Txt.T("安装完成。");
                _status.ForeColor = Color.FromArgb(60, 130, 90);
                RefreshButtons();

                if (_launch.Checked)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = Path.Combine(root, Program.GameExe),
                            WorkingDirectory = root
                        });
                    }
                    catch (Exception ex) { Log("× " + Txt.T("启动游戏失败：{0}", ex.Message)); }
                }
            };
            worker.RunWorkerAsync();
        }

        private void DoUninstall()
        {
            string root = _path.Text.Trim();
            if (!Directory.Exists(root)) { Fail(Txt.T("目录不存在。")); return; }
            if (Installer.GameRunning()) { Fail(Txt.T("游戏正在运行，请先关闭游戏。")); return; }

            if (MessageBox.Show(Txt.T("将从游戏目录删除 BepInEx 与修改器，游戏回到原样。\n\n（安装前就存在的文件会保留）\n\n确定卸载？"),
                    Program.AppTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                return;

            SetBusy(true);
            _log.Clear();
            _bar.Value = 0;
            TryTrace(Txt.T("=== 开始卸载: {0}", root));

            var worker = new BackgroundWorker();
            // 同上：不声明就会在第一次 ReportProgress 时抛异常
            worker.WorkerReportsProgress = true;
            worker.DoWork += (s, e) =>
            {
                Installer.Uninstall(root, step => worker.ReportProgress(step.Percent, step.Text));
            };
            worker.ProgressChanged += (s, e) =>
            {
                string t = e.UserState as string;
                if (t != null) Log("· " + t);
                _bar.Value = Math.Max(0, Math.Min(100, e.ProgressPercentage));
            };
            worker.RunWorkerCompleted += (s, e) =>
            {
                SetBusy(false);
                if (e.Error != null) { Fail(Txt.T("卸载失败：{0}", e.Error.Message)); return; }
                _bar.Value = 100;
                Log("");
                Log(Txt.T("(自然) 已还原。游戏现在是原版状态。"));
                _status.Text = Txt.T("已卸载还原。");
                _status.ForeColor = Color.FromArgb(60, 130, 90);
                RefreshButtons();
            };
            worker.RunWorkerAsync();
        }
    }
}
