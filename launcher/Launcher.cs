using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace BurgerShopLauncher
{
    /// <summary>
    /// 游戏根目录的统一入口。
    ///
    /// 【为什么要有它】装完之后游戏目录里以前散着一堆东西：修改器本体、安装程序、
    /// 卸载脚本、说明书。用户要记住哪个是哪个。现在根目录只留这一个 exe，
    /// 它把其余的都列出来，点一下就走。
    ///
    /// 【卸载为什么搬进来了】那个「卸载还原.ps1」已经不发了 —— 游戏目录里只该有 exe，
    /// 不该有让用户右键「使用 PowerShell 运行」的文件。删除清单本身没变，
    /// 变的只是执行者：以前起 powershell 跑脚本，现在就在这里删。
    ///
    /// 【为什么沿用旧文件名】装进游戏目录时这个 exe 叫
    /// 18-9L-6_ED-7-45-45_C-LS-Trainer.exe —— 和改造之前修改器的名字一模一样。
    /// 已经建好的桌面快捷方式因此继续有效，指向的还是同一个路径，
    /// 只是文件内容从「修改器本体」换成了「入口」。
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // --uninstall <游戏目录> [--log <日志>]：命令行卸载，不弹窗、不问。
            // 界面上那个按钮走的是同一份 RemoveModFilesAt —— 两条入口一份清单，
            // 否则「按钮删掉的」和「脚本删掉的」迟早不一样。
            string root = ArgValue(args, "--uninstall");
            if (!string.IsNullOrEmpty(root))
            {
                StringBuilder sb = new StringBuilder();
                try { sb.AppendLine(LauncherForm.RemoveModFilesAt(root)); }
                catch (Exception e) { sb.AppendLine("中断了：" + e.Message); }

                string log = ArgValue(args, "--log");
                if (!string.IsNullOrEmpty(log))
                {
                    try { File.WriteAllText(log, sb.ToString(), new UTF8Encoding(false)); }
                    catch { }
                }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }

        private static string ArgValue(string[] args, string name)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }

    internal sealed class LauncherForm : Form
    {
        private const string TrainerExeName = "18-9L-6_ED-7-45-45_C-LS-Trainer.exe";
        private const string InstallerExeName = "汉堡店修改器-安装程序.exe";
        /// <summary>旧版本随包发过的卸载脚本。现在不发了，但升级上来的用户目录里可能还留着，卸载时顺手清掉。</summary>
        private const string LegacyUninstallScript = "卸载还原.ps1";
        private const string ManualName = "使用说明.md";

        private readonly string _root;

        internal LauncherForm()
        {
            _root = ResolveRoot();

            Text = "汉堡店修改器 · 入口";
            ClientSize = new Size(430, 372);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9f);

            int y = 14;

            Label head = new Label();
            head.Text = "Four Nights at the Burger Shop";
            head.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            head.AutoSize = true;
            head.Location = new Point(20, y);
            Controls.Add(head);
            y += 28;

            Label sub = new Label();
            sub.Text = "数值修改器 v" + AppVersion();
            sub.AutoSize = true;
            sub.ForeColor = Color.DimGray;
            sub.Location = new Point(20, y);
            Controls.Add(sub);
            y += 32;

            AddButton("打开修改器  /  Trainer", y,
                delegate { Launch(Path.Combine(_root, "trainer", TrainerExeName), null, "修改器"); });
            y += 46;

            AddButton("安装 / 修复  /  Install", y,
                delegate { Launch(Path.Combine(_root, InstallerExeName), null, "安装程序"); });
            y += 46;

            AddButton("卸载  /  Uninstall", y,
                delegate { RunUninstall(); });
            y += 46;

            AddButton("mods 文件夹  /  Open mods", y,
                delegate { OpenFolder(Path.Combine(_root, "mods")); });
            y += 46;

            AddButton("使用说明  /  Manual", y,
                delegate { Launch(Path.Combine(_root, ManualName), null, "说明书"); });
            y += 54;

            Label foot = new Label();
            foot.Text = "游戏目录：" + _root;
            foot.AutoSize = false;
            foot.Size = new Size(390, 32);
            foot.ForeColor = Color.DimGray;
            foot.Location = new Point(20, y);
            Controls.Add(foot);
        }

        private static string ResolveRoot()
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(dir)) return dir;
            }
            catch { }
            return Environment.CurrentDirectory;
        }

        private static string AppVersion()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
            catch { return "?"; }
        }

        private void AddButton(string text, int y, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(390, 34);
            b.Location = new Point(20, y);
            b.Click += onClick;
            Controls.Add(b);
        }

        /// <summary>
        /// 启动一个文件。
        /// 【失败必须说出来】找不到就给路径，双击没反应是最难查的那种故障 ——
        /// 用户不知道是程序坏了还是自己点错了。
        /// </summary>
        private void Launch(string path, string args, string what)
        {
            if (!File.Exists(path))
            {
                MessageBox.Show(this,
                    "找不到" + what + "：" + Environment.NewLine + Environment.NewLine + path
                    + Environment.NewLine + Environment.NewLine
                    + "如果这一项还没装好，先运行根目录的安装程序。",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                psi.WorkingDirectory = Path.GetDirectoryName(path) ?? _root;
                psi.UseShellExecute = true;
                Process.Start(psi);
                Close();   // 入口点完就退，不在托盘或后台留东西
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "启动" + what + "失败：" + Environment.NewLine + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RunUninstall()
        {
            DialogResult confirm = MessageBox.Show(this,
                "会删除 BepInEx 与插件，把游戏还原到安装修改器之前的状态。" + Environment.NewLine
                + "游戏本体（exe、_Data、dlc）不会被改动。" + Environment.NewLine + Environment.NewLine
                + "mods\\ 与 trainer\\ 里如果还有你自己的文件，那两个文件夹会保留。" + Environment.NewLine + Environment.NewLine
                + "继续吗？",
                Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.OK) return;

            string report;
            try
            {
                report = RemoveModFilesAt(_root);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "卸载过程中出错了：" + Environment.NewLine + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            MessageBox.Show(this, report, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        /// <summary>
        /// 删除修改器装进来的东西。这份清单与安装程序的「卸载还原」是同一份 ——
        /// 两边各维护一份的结果是：一个删得干净、一个剩几个文件，而用户不知道信哪个。
        ///
        /// 【为什么是 static 且带 root】界面按钮和命令行 --uninstall 都调它。
        /// 两条入口一份清单，才谈得上「按钮删的」就是「脚本删的」。
        ///
        /// 顺序是先备份再删：备份失败不挡卸载，但要说出来。
        /// </summary>
        internal static string RemoveModFilesAt(string root)
        {
            StringBuilder sb = new StringBuilder();

            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                sb.AppendLine("游戏目录无效：" + (root ?? "（空）"));
                return sb.ToString();
            }

            sb.AppendLine("游戏目录：" + root);
            sb.AppendLine();

            // 1) 先备份配置，便于日后想找回手感参数
            string cfg = Path.Combine(root, @"BepInEx\config\nesarf.burgershop.modder.cfg");
            if (File.Exists(cfg))
            {
                string backup = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "burger-shop-mod-backup");
                try
                {
                    Directory.CreateDirectory(backup);
                    File.Copy(cfg, Path.Combine(backup, "nesarf.burgershop.modder.cfg"), true);
                    sb.AppendLine("设置已备份到：" + backup);
                    sb.AppendLine();
                }
                catch (Exception ex)
                {
                    sb.AppendLine("备份设置失败（继续卸载）：" + ex.Message);
                    sb.AppendLine();
                }
            }

            // 2) BepInEx 那一套。最后一项是旧版本留下的卸载脚本，顺手清掉。
            string[] targets =
            {
                "BepInEx",
                "winhttp.dll",
                "doorstop_config.ini",
                ".doorstop_version",
                "changelog.txt",
                "output_log.txt",
                LegacyUninstallScript
            };

            int removed = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                string p = Path.Combine(root, targets[i]);
                if (Directory.Exists(p))
                {
                    Directory.Delete(p, true);
                    removed++;
                    sb.AppendLine("已删除：" + targets[i]);
                }
                else if (File.Exists(p))
                {
                    File.Delete(p);
                    removed++;
                    sb.AppendLine("已删除：" + targets[i]);
                }
            }

            // 3) 两个分层文件夹：只有「我们放的那份 README.txt」时才删。
            //    里面还有别的文件，就说明用户或别人往里面放了东西 —— 整个跳过。
            //    宁可留下一个空壳，也不要删掉别人写的 mod。
            string[] layered = { "mods", "trainer" };
            for (int i = 0; i < layered.Length; i++)
            {
                string p = Path.Combine(root, layered[i]);
                if (!Directory.Exists(p)) continue;

                bool onlyOurs = true;
                foreach (string entry in Directory.GetFileSystemEntries(p))
                {
                    if (Path.GetFileName(entry) != "README.txt") { onlyOurs = false; break; }
                }

                if (onlyOurs)
                {
                    Directory.Delete(p, true);
                    removed++;
                    sb.AppendLine("已删除：" + layered[i]);
                }
                else
                {
                    sb.AppendLine("保留：" + layered[i] + "（里面还有别的文件）");
                }
            }

            sb.AppendLine();
            if (removed == 0)
            {
                sb.AppendLine("没有发现需要删除的内容，游戏已经是干净状态。");
            }
            else
            {
                sb.AppendLine("完成：游戏已还原到安装修改器之前的状态。");
            }

            sb.AppendLine();
            sb.AppendLine("提示：若开启过「解锁全部章节」，进度在注册表");
            sb.AppendLine(@"HKCU\Software\幻夢劇場シャルロッテ 下。");
            sb.AppendLine("需要连它一起清掉的话手动删除即可，不删也不影响还原。");

            return sb.ToString();
        }

        /// <summary>
        /// 打开文件夹。用 UseShellExecute 交给系统，比自己起 explorer 更可靠
        /// （某些机器上 explorer.exe 会被策略挡住）。
        /// 这一项不关闭窗口 —— 用户开完文件夹往往还想点别的。
        /// </summary>
        private void OpenFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开文件夹失败：" + Environment.NewLine + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
