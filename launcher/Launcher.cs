using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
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
    /// 【为什么沿用旧文件名】装进游戏目录时这个 exe 叫
    /// 18-9L-6_ED-7-45-45_C-LS-Trainer.exe —— 和改造之前修改器的名字一模一样。
    /// 已经建好的桌面快捷方式因此继续有效，指向的还是同一个路径，
    /// 只是文件内容从「修改器本体」换成了「入口」。
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    internal sealed class LauncherForm : Form
    {
        private const string TrainerExeName = "18-9L-6_ED-7-45-45_C-LS-Trainer.exe";
        private const string InstallerExeName = "汉堡店修改器-安装程序.exe";
        private const string UninstallScriptName = "卸载还原.ps1";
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
            string ps1 = Path.Combine(_root, UninstallScriptName);
            if (!File.Exists(ps1))
            {
                MessageBox.Show(this,
                    "找不到卸载脚本：" + Environment.NewLine + Environment.NewLine + ps1
                    + Environment.NewLine + Environment.NewLine
                    + "也可以从系统的「应用和功能」里卸载。",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                // -ExecutionPolicy Bypass：用户机器上的策略不该挡住一次本地的、自己装的脚本。
                // -NoProfile：不加载用户的 profile，避免别人的函数改变脚本行为。
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe");
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\"";
                psi.WorkingDirectory = _root;
                psi.UseShellExecute = true;
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "启动卸载脚本失败：" + Environment.NewLine + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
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
