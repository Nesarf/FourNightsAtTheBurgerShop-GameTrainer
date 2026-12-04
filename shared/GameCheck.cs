using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BurgerShopLocale
{
    /// <summary>一条检查结果的分级。级别决定它会不会挡住安装。</summary>
    internal enum CheckLevel
    {
        /// <summary>这一项通过。</summary>
        Pass,
        /// <summary>通过，但值得让用户知道（例如检测到 DLC）。</summary>
        Note,
        /// <summary>有问题，但不挡安装 —— 例如疑似有害注入。</summary>
        Warn,
        /// <summary>缺的是必须有的东西，挡安装。</summary>
        Blocker
    }

    /// <summary>一条检查结果。</summary>
    internal sealed class CheckItem
    {
        internal CheckLevel Level;
        /// <summary>短标题，显示在列表左侧。</summary>
        internal string Title;
        /// <summary>细节：差在哪里、发现了什么。</summary>
        internal string Detail;
        /// <summary>该怎么办。可以为空。</summary>
        internal string Hint;
        /// <summary>可以给出下载地址时填这里。可以为空。</summary>
        internal string Url;

        internal CheckItem(CheckLevel level, string title, string detail, string hint, string url)
        {
            Level = level;
            Title = title;
            Detail = detail;
            Hint = hint;
            Url = url;
        }
    }

    /// <summary>一次验证的整体结论。</summary>
    internal sealed class CheckReport
    {
        internal readonly List<CheckItem> Items = new List<CheckItem>();
        internal string Root;

        /// <summary>有没有挡住安装的项。</summary>
        internal bool HasBlocker
        {
            get
            {
                foreach (CheckItem it in Items) if (it.Level == CheckLevel.Blocker) return true;
                return false;
            }
        }

        /// <summary>有没有只提醒、不挡安装的项。</summary>
        internal bool HasWarn
        {
            get
            {
                foreach (CheckItem it in Items) if (it.Level == CheckLevel.Warn) return true;
                return false;
            }
        }

        /// <summary>结论一句话。</summary>
        internal string Verdict
        {
            get
            {
                if (HasBlocker) return Txt.T("游戏不完整，修好之后才能装修改器。");
                if (HasWarn) return Txt.T("游戏本体完整。下面这几条只是提醒，不影响你继续安装。");
                return Txt.T("游戏完整，可以安装。");
            }
        }
    }

    /// <summary>
    /// 游戏完整性校验。
    ///
    /// 【为什么两个 exe 共用这一份】
    /// 安装程序要「验过才让装」，修改器本体要一个「检查游戏完整性」按钮 ——
    /// 两边看到的东西必须一致，否则用户会拿到两种互相矛盾的结论。
    ///
    /// 【分级怎么定】
    /// 挡安装的只有一种情况：游戏本体或 BepInEx 固定化组件缺了。前者装了也没用，
    /// 后者装了不生效。其余一律只提醒：
    ///   · DLC 缺了 —— 游戏照样能跑，只是内容少一块；
    ///   · 装了别的插件 —— 那是用户自己的选择，我们没资格拦；
    ///   · 疑似有害注入 —— 我们只能提醒，判断权在用户手里。这一条是刻意的：
    ///     误判一个正常插件为恶意，代价远大于漏报一条提醒。
    ///
    /// 【怎么认「我们的文件」】
    /// 前代修改器和本版本的文件都在白名单里，认文件名而不是哈希 ——
    /// 版本一多，哈希表追不上，而文件名是稳定的。白名单只影响「要不要报可疑」，
    /// 不影响任何删除逻辑。
    /// </summary>
    internal static class GameCheck
    {
        /// <summary>游戏主程序名。与安装程序用的一致。</summary>
        internal const string GameExe = "Four Nights at the Burger Shop.exe";

        /// <summary>DLC 文件名 —— 作者就是这么命名的，没有扩展名。</summary>
        internal const string DlcName = "four nights at the burger shop dlc";

        /// <summary>DLC 的魔数：UnityFS 打包。</summary>
        private static readonly byte[] UnityFsMagic = { 0x55, 0x6E, 0x69, 0x74, 0x79, 0x46, 0x53 };

        /// <summary>BepInEx 5.4.23.5 官方包，缺固定化组件时给这个地址。</summary>
        internal const string BepInExUrl =
            "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_x64_5.4.23.5.zip";

        /// <summary>BepInEx 的注入三件套 —— 缺任何一个，插件都不会被加载。</summary>
        private static readonly string[] FixedParts =
        {
            "winhttp.dll",
            "doorstop_config.ini",
            ".doorstop_version",
            @"BepInEx\core\BepInEx.Preloader.dll",
            @"BepInEx\core\BepInEx.dll",
            @"BepInEx\core\0Harmony.dll"
        };

        /// <summary>游戏本体必须有的三样。少一样就是另一份构建或装坏了。</summary>
        private static readonly string[] GameParts =
        {
            GameExe,
            "UnityPlayer.dll",
            @"Four Nights at the Burger Shop_Data\Managed\Assembly-CSharp.dll"
        };

        /// <summary>
        /// 我们自己的文件（含前代版本）。用于把「用户自己装的插件」和「疑似注入」分开。
        /// 一律小写比较。
        /// </summary>
        private static readonly string[] OwnFiles =
        {
            // 插件本体：历代程序集名
            "2×9+9L+6[ed]+7+2×45→1[c]+ls.dll",
            "burgershop.dll",
            "burgershop.modder.dll",
            // 修改器与说明
            "数值修改器.exe",
            "数值修改器.exe.config",
            "18-9l-6_ed-7-45-45_c-ls-trainer.exe",
            "18-9l-6_ed-7-45-45_c-ls-trainer.exe.config",
            "使用说明.md",
            "manual.md",
            "卸载还原.ps1",
            "burger-shop-mod.installed",
            // 我们放进去的 BepInEx 文件（与固定化组件重合，这里只为了比对时不误报）
            "winhttp.dll",
            "doorstop_config.ini",
            ".doorstop_version"
        };

        /// <summary>文件名里出现这些词，又没有在白名单里，就当作可疑。</summary>
        private static readonly string[] SuspiciousWords =
        {
            "inject", "hook", "cheat", "hack", "patch", "crack", "keygen",
            "steam_api", "steamapi", "unlock", "bypass", "loader"
        };

        /// <summary>
        /// 跑一遍全部检查。<paramref name="progress"/> 会收到 (百分比, 当前在做什么)；
        /// 传 null 就不回报进度（给控制台模式用）。
        /// </summary>
        internal static CheckReport Run(string root, Action<int, string> progress)
        {
            CheckReport report = new CheckReport();
            report.Root = root;

            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Blocker,
                    Txt.T("游戏目录"),
                    Txt.T("这个目录不存在：{0}", root ?? "（空）"),
                    Txt.T("请点「浏览…」选到 Four Nights at the Burger Shop.exe 所在的那一层。"),
                    null));
                return report;
            }

            int step = 0;
            const int total = 5;
            Action<string, string> tick = (title, message) =>
            {
                step++;
                if (progress != null) progress(Math.Min(99, step * 100 / total), message);
            };

            // ---- 1. 游戏本体 ----
            tick(Txt.T("游戏本体"), Txt.T("正在核对游戏本体…"));
            CheckGameBody(report, root);

            // ---- 2. DLC ----
            tick(Txt.T("DLC"), Txt.T("正在找 DLC…"));
            CheckDlc(report, root);

            // ---- 3. 固定化组件 ----
            tick(Txt.T("固定化组件"), Txt.T("正在核对 BepInEx…"));
            CheckFixedParts(report, root);

            // ---- 4. 自定义组件与注入 ----
            tick(Txt.T("自定义组件"), Txt.T("正在检查插件目录…"));
            CheckPlugins(report, root);

            // ---- 5. 补丁与注入面 ----
            tick(Txt.T("注入面"), Txt.T("正在检查 patchers…"));
            CheckPatchers(report, root);

            if (progress != null) progress(100, Txt.T("验证完成"));
            return report;
        }

        /// <summary>游戏本体：三个文件都在，程序集大小对得上已知构建。</summary>
        private static void CheckGameBody(CheckReport report, string root)
        {
            List<string> missing = new List<string>();
            string asm = null;
            foreach (string rel in GameParts)
            {
                string p = Path.Combine(root, rel);
                if (!File.Exists(p)) missing.Add(rel);
                else if (rel.EndsWith("Assembly-CSharp.dll", StringComparison.OrdinalIgnoreCase)) asm = p;
            }

            if (missing.Count > 0)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Blocker,
                    Txt.T("游戏本体"),
                    Txt.T("缺 {0} 个文件：{1}", missing.Count, string.Join("，", missing.ToArray())),
                    Txt.T("这份安装不完整。请重新解压游戏本体，或者用平台提供的「验证文件完整性」修一遍。"),
                    null));
                return;
            }

            // 程序集大小：我们只在两个已知构建上验证过全部挂载点。
            // 对不上不算不完整 —— 作者更新过而已，所以只提醒。
            long size = 0;
            try { size = new FileInfo(asm).Length; } catch { }
            if (size == 306176 || size == 293888)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Pass,
                    Txt.T("游戏本体"),
                    Txt.T("三个必备文件都在，程序集是验证过的构建（{0:N0} 字节）。", size),
                    null,
                    null));
            }
            else
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Warn,
                    Txt.T("游戏本体"),
                    Txt.T("文件都在，但 Assembly-CSharp.dll 是 {0:N0} 字节，不是我们验证过的那两个构建（293888 / 306176）。", size),
                    Txt.T("大概是作者更新过。数值修改器可能有个别项对不上新版本，装之前先用游戏确认一下原版数值。"),
                    null));
            }
        }

        /// <summary>DLC：作者放了一个叫「dlc」的无扩展名文件，UnityFS 打包。</summary>
        private static void CheckDlc(CheckReport report, string root)
        {
            string p = Path.Combine(root, DlcName);
            if (!File.Exists(p))
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Note,
                    Txt.T("DLC"),
                    Txt.T("没有找到「{0}」—— 这是可选的附加内容。", DlcName),
                    Txt.T("不影响修改器：修改器改的是游戏本体的数值，不读 DLC。有没有它都能装、都能用。"),
                    null));
                return;
            }

            bool looksRight = false;
            try
            {
                using (FileStream fs = File.OpenRead(p))
                {
                    byte[] head = new byte[UnityFsMagic.Length];
                    int n = fs.Read(head, 0, head.Length);
                    if (n == head.Length)
                    {
                        looksRight = true;
                        for (int i = 0; i < head.Length; i++)
                            if (head[i] != UnityFsMagic[i]) { looksRight = false; break; }
                    }
                }
            }
            catch { }

            long len = 0;
            try { len = new FileInfo(p).Length; } catch { }

            if (looksRight)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Pass,
                    Txt.T("DLC"),
                    Txt.T("找到「{0}」（{1:N0} 字节，UnityFS 打包）。", DlcName, len),
                    null,
                    null));
            }
            else
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Warn,
                    Txt.T("DLC"),
                    Txt.T("「{0}」在，但不是 UnityFS 打包 —— 可能下载不完整或被动过。", DlcName),
                    Txt.T("重新解压一遍这份文件。它坏了通常表现为游戏里某段内容加载不出来。"),
                    null));
            }
        }

        /// <summary>固定化组件：BepInEx 的注入三件套加 core。缺了就是挡安装。</summary>
        private static void CheckFixedParts(CheckReport report, string root)
        {
            List<string> missing = new List<string>();
            foreach (string rel in FixedParts)
                if (!File.Exists(Path.Combine(root, rel))) missing.Add(rel);

            if (missing.Count == 0)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Pass,
                    Txt.T("固定化组件"),
                    Txt.T("BepInEx 注入三件套与 core 齐了（{0} 项）。", FixedParts.Length),
                    null,
                    null));
                return;
            }

            // 全缺：干净的游戏目录，装修改器时本来就会一起装进去。
            bool clean = missing.Count == FixedParts.Length;
            report.Items.Add(new CheckItem(
                clean ? CheckLevel.Note : CheckLevel.Blocker,
                Txt.T("固定化组件"),
                clean
                    ? Txt.T("这个目录还是原版，没有 BepInEx —— 装修改器时会一并装好。")
                    : Txt.T("缺 {0} 项：{1}", missing.Count, string.Join("，", missing.ToArray())),
                clean
                    ? null
                    : Txt.T("这是半装状态：BepInEx 只装了一半，插件不会被加载。先手动补上 BepInEx 5.4.23.5 再装，或者用「卸载还原」清干净后重装。"),
                clean ? null : BepInExUrl));
        }

        /// <summary>插件目录：区分「我们自己的」「用户自己装的」「像注入了的」。</summary>
        private static void CheckPlugins(CheckReport report, string root)
        {
            string dir = Path.Combine(root, @"BepInEx\plugins");
            if (!Directory.Exists(dir))
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Note,
                    Txt.T("自定义组件"),
                    Txt.T("还没有 plugins 目录 —— 装完修改器才会有。"),
                    null,
                    null));
                return;
            }

            string[] dlls;
            try { dlls = Directory.GetFiles(dir, "*.dll", SearchOption.TopDirectoryOnly); }
            catch { dlls = new string[0]; }

            if (dlls.Length == 0)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Note,
                    Txt.T("自定义组件"),
                    Txt.T("plugins 目录是空的。"),
                    null,
                    null));
                return;
            }

            List<string> ours = new List<string>();
            List<string> others = new List<string>();
            foreach (string f in dlls)
            {
                string name = Path.GetFileName(f);
                if (IsOurs(name)) ours.Add(name); else others.Add(name);
            }

            if (others.Count == 0)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Pass,
                    Txt.T("自定义组件"),
                    Txt.T("plugins 里有 {0} 个插件，都是本修改器的。", ours.Count),
                    null,
                    null));
                return;
            }

            // 有别人的插件。是不是「可疑」看名字。
            List<string> flagged = new List<string>();
            foreach (string name in others)
                if (LooksSuspicious(name)) flagged.Add(name);

            if (flagged.Count == 0)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Note,
                    Txt.T("自定义组件"),
                    Txt.T("plugins 里另有 {0} 个插件：{1}", others.Count, string.Join("，", others.ToArray())),
                    Txt.T("这些是你自己装的，不是本修改器带的。如果它们不是你有意装的，去联系游戏作者确认一下。"),
                    null));
            }
            else
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Warn,
                    Txt.T("可疑注入"),
                    Txt.T("这些插件名字像注入工具：{0}", string.Join("，", flagged.ToArray())),
                    Txt.T("只是提醒，不挡你安装。如果你不记得装过它们，建议先关掉游戏、把这些文件移走，再核对一次。"),
                    null));
            }
        }

        /// <summary>patchers 目录：BepInEx 在最早期就加载它们，权限比普通插件大。</summary>
        private static void CheckPatchers(CheckReport report, string root)
        {
            string dir = Path.Combine(root, @"BepInEx\patchers");
            if (!Directory.Exists(dir))
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Pass,
                    Txt.T("注入面"),
                    Txt.T("没有 patchers 目录，注入面是干净的。"),
                    null,
                    null));
                return;
            }

            string[] files;
            try { files = Directory.GetFiles(dir, "*.dll", SearchOption.TopDirectoryOnly); }
            catch { files = new string[0]; }

            List<string> others = new List<string>();
            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                if (!IsOurs(name)) others.Add(name);
            }

            if (others.Count == 0)
            {
                report.Items.Add(new CheckItem(
                    CheckLevel.Pass,
                    Txt.T("注入面"),
                    Txt.T("patchers 目录里没有第三方补丁。"),
                    null,
                    null));
                return;
            }

            report.Items.Add(new CheckItem(
                CheckLevel.Warn,
                Txt.T("可疑注入"),
                Txt.T("patchers 里装着第三方补丁：{0}", string.Join("，", others.ToArray())),
                Txt.T("patchers 会在游戏启动最早阶段执行，权限比普通插件大。本修改器不放东西在这里。只是提醒，不挡你安装。"),
                null));
        }

        /// <summary>这个名字是不是我们自己的（含前代）。</summary>
        private static bool IsOurs(string fileName)
        {
            string n = (fileName ?? "").ToLowerInvariant();
            foreach (string own in OwnFiles)
                if (string.Equals(n, own, StringComparison.OrdinalIgnoreCase)) return true;

            // 程序集名里带 burgershop 的也算我们的（历代命名变体）。
            if (n.Contains("burgershop") || n.Contains("burger-shop")) return true;
            // 那个用乘法符号拼出来的程序集名：只要含 [ED] 和 [C]+LS 就是。
            if (n.Contains("[ed]") && n.Contains("ls")) return true;
            return false;
        }

        /// <summary>名字像不像注入工具。</summary>
        private static bool LooksSuspicious(string fileName)
        {
            string n = (fileName ?? "").ToLowerInvariant();
            foreach (string word in SuspiciousWords)
                if (n.Contains(word)) return true;
            return false;
        }

        /// <summary>
        /// 把报告渲染成一段纯文本，给控制台模式和剪贴板用。
        /// </summary>
        internal static string Render(CheckReport report)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Txt.T("== 游戏完整性检查 =="));
            sb.AppendLine(Txt.T("目录：{0}", report.Root ?? ""));
            sb.AppendLine();
            foreach (CheckItem it in report.Items)
            {
                string mark;
                switch (it.Level)
                {
                    case CheckLevel.Pass: mark = Txt.T("通过"); break;
                    case CheckLevel.Note: mark = Txt.T("说明"); break;
                    case CheckLevel.Warn: mark = Txt.T("提醒"); break;
                    default: mark = Txt.T("缺"); break;
                }
                sb.AppendLine("[" + mark + "] " + it.Title);
                if (!string.IsNullOrEmpty(it.Detail)) sb.AppendLine("    " + it.Detail);
                if (!string.IsNullOrEmpty(it.Hint)) sb.AppendLine("    " + it.Hint);
                if (!string.IsNullOrEmpty(it.Url)) sb.AppendLine("    " + it.Url);
            }
            sb.AppendLine();
            sb.AppendLine(report.Verdict);
            return sb.ToString();
        }
    }
}
