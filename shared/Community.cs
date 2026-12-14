using System;
using System.Collections.Generic;
using System.IO;

namespace BurgerShopLocale
{
    /// <summary>
    /// 社区工具（Tonic / Syrup / 部署器）共用的三件事：找游戏目录、算三个目录的路径、读全 mods\。
    ///
    /// 【为什么和插件分开】插件跑在游戏进程里，可以用 game_Data 反推游戏根；
    /// 这三个程序是独立 exe，从自己的位置推算。两条路算出来的必须是同一个目录，
    /// 否则会出现「Tonic 看到的 mods\ 不是插件读的那个 mods\」，而那种问题玩家自己查不出来。
    ///
    /// 【为什么定位只写一份】trainer 已经有一套扫描驱动器上已知目录名的做法。
    /// 再写一份，两份迟早会对同一个游戏给出不同答案 —— 一个说在 D 盘、一个说没装。
    /// 所以这里不重写扫描，只把「从 tools\ 内部启动时上两级」这条捷径放在前面，
    /// 扫描交给已有的 GameCheck。
    /// </summary>
    internal static class Community
    {
        internal const string ModsDir = "mods";
        internal const string ToolsDir = "tools";
        internal const string TrainerDir = "trainer";

        /// <summary>
        /// 游戏主程序名。与 GameCheck.GameExe 是同一个字符串，这里重写一份是故意的：
        /// 社区工具只为这一个名字不值得把整个 GameCheck.cs（带 WinForms 依赖）拖进来。
        /// 两份值由 tools/schema_check.py 的同族检查盯着 —— 改一份忘另一份会被点名。
        /// </summary>
        internal const string GameExe = "Four Nights at the Burger Shop.exe";

        /// <summary>
        /// 从当前程序的位置推算游戏根。算不出来返回 null —— 不猜，也不往后写。
        ///
        /// 规则：程序在 &lt;游戏根&gt;\tools\ 里，游戏根就是上两级。
        /// 这条优先于扫描，因为它不需要任何启发式判断，而且正好回答
        /// 「我是不是被部署器装进来的」这个问题 —— 没装在游戏目录里就是没装。
        /// </summary>
        internal static string GameRootFromLocation()
        {
            try
            {
                string exe = System.Reflection.Assembly.GetEntryAssembly()?.Location;
                if (string.IsNullOrEmpty(exe)) return null;

                DirectoryInfo here = Directory.GetParent(exe);
                if (here == null) return null;

                // 程序自己叫 tools\ 也好，被放在 tools\ 的子目录里也好，都认
                DirectoryInfo dir = here;
                for (int depth = 0; depth < 3 && dir != null; depth++)
                {
                    if (string.Equals(dir.Name, ToolsDir, StringComparison.OrdinalIgnoreCase))
                    {
                        DirectoryInfo root = dir.Parent;
                        if (root != null && File.Exists(Path.Combine(root.FullName, GameExe)))
                            return root.FullName;
                        return null;    // 在 tools\ 里但上两级没有游戏 —— 说没装，不猜
                    }
                    dir = dir.Parent;
                }
            }
            catch { }
            return null;
        }

        /// <summary>发行版解压出来的目录名。作者把它放在盘符根下时就是这个名字。</summary>
        internal const string KnownFolderName =
            "Four Nights at the Burger Shop ～ハンバーガー食べながら食べられるミニゲーム～";

        /// <summary>
        /// 找游戏目录的保守做法：先看自己是不是就在里面，再看三个盘符根下的标准目录名。
        /// 找不到返回 null，让调用方去问用户 —— 不扫全盘猜一个。
        ///
        /// 【为什么只有这两条】trainer 一直这么做，从没找错过。
        /// 通用解是扫每个驱动器的每一层，那是分钟级的 IO，
        /// 而「装在别处」的比例，比每次启动都白扫一遍要低得多。
        ///
        /// 【为什么放在这里】部署器不在 tools\ 里，GameRootFromLocation 对它无效，
        /// 它要的正是这一份。两处各写一遍，迟早会对同一个游戏给出不同答案 ——
        /// 一个说装在 D 盘、一个说没装，而玩家没法判断哪个对。
        /// </summary>
        internal static string FindGameRoot()
        {
            string here = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrEmpty(here) && File.Exists(Path.Combine(here, GameExe)))
                return here;

            string[] roots = { "D:\\", "E:\\", "C:\\" };
            for (int i = 0; i < roots.Length; i++)
            {
                string p = Path.Combine(roots[i], KnownFolderName);
                if (File.Exists(Path.Combine(p, GameExe))) return p;

                // 发行版解压出来的目录名还带着版本尾巴（实测是 "…～ Ver. 1.2"），
                // 拼死一个名字等于要求玩家别重命名，也等于每发一版就要改一次常量。
                // 只认开头那一段，版本号留在目录名里没关系；认下来的目录里必须有游戏 exe，
                // 所以同名但不是游戏的目录会被跳过，不会认错。
                string byPrefix = FindByPrefix(roots[i]);
                if (byPrefix != null) return byPrefix;
            }
            return null;
        }

        /// <summary>
        /// 在某个盘符根下按 KnownFolderName 开头找目录，要求目录里真有游戏 exe。
        /// 找不到、或者盘不存在/不许列，都返回 null —— 这一层从不抛。
        /// </summary>
        private static string FindByPrefix(string driveRoot)
        {
            try
            {
                DirectoryInfo dir = new DirectoryInfo(driveRoot);
                DirectoryInfo[] subs = dir.GetDirectories(KnownFolderName + "*");
                for (int i = 0; i < subs.Length; i++)
                    if (File.Exists(Path.Combine(subs[i].FullName, GameExe)))
                        return subs[i].FullName;
            }
            catch { }
            return null;
        }

        internal static string ModsPath(string gameRoot)
        {
            return string.IsNullOrEmpty(gameRoot) ? null : Path.Combine(gameRoot, ModsDir);
        }

        internal static string ToolsPath(string gameRoot)
        {
            return string.IsNullOrEmpty(gameRoot) ? null : Path.Combine(gameRoot, ToolsDir);
        }

        internal static string TrainerPath(string gameRoot)
        {
            return string.IsNullOrEmpty(gameRoot) ? null : Path.Combine(gameRoot, TrainerDir);
        }

        /// <summary>
        /// 读一个 mods\ 下的所有包。读不了的进 problems，不让一个坏包挡住其余。
        /// </summary>
        internal static List<ModManifest> ReadAll(string gameRoot, out List<string> problems)
        {
            problems = new List<string>();
            string mods = ModsPath(gameRoot);
            if (string.IsNullOrEmpty(mods) || !Directory.Exists(mods)) return new List<ModManifest>();
            return ModManifest.ScanDirectory(mods, out problems);
        }

        /// <summary>
        /// 一行摘要：几个包、几处冲突、几个读不了。
        /// 数字按 包 / 冲突 / 坏 的顺序排，因为那是玩家关心的顺序 —— 先看有几个，再看有没有打架，最后才看哪几个坏了。
        /// </summary>
        internal static string Summarize(int mods, int conflicts, int problems)
        {
            return mods + " 个包，" + conflicts + " 处冲突，" + problems + " 个读不了";
        }

        /// <summary>
        /// trainer\ 的 README。这一份必须说清一件事：
        /// 目录在，不代表我们的 trainer 已经装上了 —— 这是最容易误会的地方。
        /// </summary>
        internal const string TrainerReadme =
            "这个目录是放「在游戏外改配置的那一类工具」的位置。\r\n" +
            "\r\n" +
            "注意：这个目录存在，不代表随修改器附带的那个 trainer 已经装上了。\r\n" +
            "如果你在找它，先看看它是不是就在这个目录里；不在的话，它可能根本没有安装。\r\n" +
            "\r\n" +
            "你自己写的、或者别人做的配置编辑器，放进来就能用。\r\n" +
            "它们读写的是 BepInEx\\config\\nesarf.burgershop.modder.cfg，格式与键名在说明书里，\r\n" +
            "插件下次读到配置时才生效。\r\n";
    }
}
