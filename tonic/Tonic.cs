using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using BurgerShopLocale;

namespace Tonic
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    /// <summary>
    /// Tonic：mods\ 的只读管理器。
    ///
    /// 【第一版只做三件事】列出来、读声明、标冲突。这三件全是只读的，做错了不会弄坏任何人的游戏 ——
    /// 而这个程序面对的是别人已经装好的游戏目录，它没有资格去改那里的文件。
    /// 启用与禁用要等这三件稳了之后才谈：那时候才有资格动文件。
    ///
    /// 【它一个目录都不建】定位不到游戏就直说，不猜，也不在下载目录里造一个 mods\。
    /// 建目录是部署器的事 —— 只有部署器能问出游戏在哪，也只有它知道自己被装到了什么地方。
    /// </summary>
    internal sealed class MainForm : Form
    {
        private readonly Label _where = new Label();
        private readonly ListView _list = new ListView();
        private readonly Label _summary = new Label();
        private readonly Button _reload = new Button();
        private readonly Button _openMods = new Button();

        private string _gameRoot;

        internal MainForm()
        {
            Text = "Tonic —— mods 管理器";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(880, 520);
            MinimumSize = new Size(660, 400);

            // 窗口图标从自己的 exe 上取，不再内嵌一份 PNG。
            // 三个程序共用 installer\art.ico 编进 PE，这里读回来的就是同一张图。
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildLayout();
            Reload();
        }

        private void BuildLayout()
        {
            _where.Dock = DockStyle.Top;
            _where.Height = 74;
            _where.Padding = new Padding(14, 9, 14, 0);
            _where.TextAlign = ContentAlignment.TopLeft;

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = false;
            // 列宽合计压到客户区以内。状态列是这张表最该看清的一列 ——
            // 它一超出，读「和谁冲突」就得先把滚动条拖过去。
            _list.Columns.Add("文件夹", 120);
            _list.Columns.Add("名称", 170);
            _list.Columns.Add("版本", 60);
            _list.Columns.Add("类型", 60);
            _list.Columns.Add("声明改了什么", 210);
            _list.Columns.Add("状态", 200);
            _list.DoubleClick += delegate { OpenSelected(); };
            _list.Resize += delegate { FitStatusColumn(); };

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 46;
            bottom.Padding = new Padding(14, 8, 14, 8);

            _openMods.Text = "打开 mods 文件夹";
            _openMods.Dock = DockStyle.Right;
            _openMods.Width = 150;
            _openMods.Click += delegate { OpenModsFolder(); };

            _reload.Text = "刷新";
            _reload.Dock = DockStyle.Right;
            _reload.Width = 84;
            _reload.Click += delegate { Reload(); };

            _summary.Dock = DockStyle.Fill;
            _summary.TextAlign = ContentAlignment.MiddleLeft;

            // Dock 的占位顺序跟添加顺序相反：先加的 Right 靠最右，Fill 最后加才吃剩下的。
            bottom.Controls.Add(_openMods);
            bottom.Controls.Add(_reload);
            bottom.Controls.Add(_summary);

            Controls.Add(_list);
            Controls.Add(bottom);
            Controls.Add(_where);
        }

        /// <summary>
        /// 把多出来的宽度给状态列。窗口拉宽时右侧不该留一片空白 ——
        /// 状态列说的正好是「哪个包要处理」，那是最值钱的一格。
        /// </summary>
        private void FitStatusColumn()
        {
            if (_list.Columns.Count == 0) return;

            int used = 0;
            for (int i = 0; i < _list.Columns.Count - 1; i++) used += _list.Columns[i].Width;

            int rest = _list.ClientSize.Width - used - 4;
            if (rest < 200) rest = 200;
            _list.Columns[_list.Columns.Count - 1].Width = rest;
        }

        /// <summary>重新定位、重新读。整个过程只读磁盘，不写任何东西。</summary>
        private void Reload()
        {
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                _summary.Text = "";
                _openMods.Enabled = false;

                _gameRoot = Community.GameRootFromLocation();
                if (string.IsNullOrEmpty(_gameRoot))
                {
                    ShowNotInstalled();
                    return;
                }

                string modsPath = Community.ModsPath(_gameRoot);
                if (!Directory.Exists(modsPath))
                {
                    ShowNoModsFolder(modsPath);
                    return;
                }

                _openMods.Enabled = true;
                Fill(modsPath);
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        private void Fill(string modsPath)
        {
            _where.ForeColor = SystemColors.ControlText;
            _where.Text = "正在看：" + modsPath;

            List<string> problems;
            List<ModManifest> mods = Community.ReadAll(_gameRoot, out problems);
            List<ModConflict> conflicts = ModManifest.FindConflicts(mods);

            // 一个包可能同时卷进好几处冲突，也可能一处都没有。
            // 先按 id 归好，填行时直接查 —— 否则每个包都要再扫一遍冲突表。
            Dictionary<string, List<ModConflict>> byId =
                new Dictionary<string, List<ModConflict>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < conflicts.Count; i++)
            {
                AddTo(byId, conflicts[i].FirstId, conflicts[i]);
                AddTo(byId, conflicts[i].SecondId, conflicts[i]);
            }

            // 坏包排在最上面。一个列表如果坏包沉在底部，玩家看到「5 个包」就以为没事了，
            // 而坏包恰恰是唯一需要他动手去修的东西。
            List<ListViewItem> broken = new List<ListViewItem>();
            List<ListViewItem> clashing = new List<ListViewItem>();
            List<ListViewItem> normal = new List<ListViewItem>();

            for (int i = 0; i < problems.Count; i++)
                broken.Add(BrokenRow(problems[i]));

            for (int i = 0; i < mods.Count; i++)
            {
                List<ModConflict> mine;
                byId.TryGetValue(mods[i].Id, out mine);
                ListViewItem row = Row(mods[i], mine);
                if (mine != null && mine.Count > 0) clashing.Add(row);
                else normal.Add(row);
            }

            _list.Items.AddRange(broken.ToArray());
            _list.Items.AddRange(clashing.ToArray());
            _list.Items.AddRange(normal.ToArray());

            string text = Community.Summarize(mods.Count, conflicts.Count, problems.Count);
            int noManifest = CountWithoutManifest(modsPath);
            if (noManifest > 0)
                text += "；另有 " + noManifest + " 个文件夹没有 " + ModManifest.ManifestName + "，不算包";
            _summary.Text = text;

            _reload.Enabled = true;
        }

        private static ListViewItem Row(ModManifest m, List<ModConflict> conflicts)
        {
            ListViewItem row = new ListViewItem(Path.GetFileName(m.Directory ?? ""));
            row.SubItems.Add(m.Name ?? "");
            row.SubItems.Add(m.Version ?? "");
            row.SubItems.Add(KindText(m.Kind));
            row.SubItems.Add(m.Targets.Count == 0 ? "（没有声明）" : string.Join("、", m.Targets.ToArray()));
            row.SubItems.Add(StatusText(m.Id, conflicts));
            row.Tag = m;

            // 橙色比红色轻：冲突说明两个包抢同一个东西，不一定谁坏了；
            // 红色留给读不出来的包，那个是真的需要处理。
            if (conflicts != null && conflicts.Count > 0)
                row.ForeColor = Color.DarkOrange;

            return row;
        }

        private static ListViewItem BrokenRow(string problem)
        {
            // ScanDirectory 交回来的形状是「文件夹：原因」，中间那个是全角冒号。
            int cut = problem.IndexOf('：');
            string folder = cut > 0 ? problem.Substring(0, cut) : "";
            string reason = cut > 0 ? problem.Substring(cut + 1) : problem;

            ListViewItem row = new ListViewItem(folder);
            row.SubItems.Add("");
            row.SubItems.Add("");
            row.SubItems.Add("");
            row.SubItems.Add("");
            row.SubItems.Add(reason);
            row.ForeColor = Color.Firebrick;
            return row;
        }

        private static string KindText(ModKind kind)
        {
            switch (kind)
            {
                case ModKind.Asset: return "资源";
                case ModKind.Extension: return "扩展";
                case ModKind.Preset: return "预设";
                default: return kind.ToString();
            }
        }

        private static string StatusText(string id, List<ModConflict> conflicts)
        {
            if (conflicts == null || conflicts.Count == 0) return "正常";

            ModConflict first = conflicts[0];
            string other = string.Equals(first.FirstId, id, StringComparison.Ordinal)
                ? first.SecondId
                : first.FirstId;

            if (conflicts.Count == 1)
                return "与 " + other + " 冲突（" + first.Target + "）";
            return "与 " + other + " 等冲突（" + conflicts.Count + " 处）";
        }

        private static void AddTo(Dictionary<string, List<ModConflict>> map, string id, ModConflict c)
        {
            List<ModConflict> list;
            if (!map.TryGetValue(id, out list))
            {
                list = new List<ModConflict>();
                map[id] = list;
            }
            list.Add(c);
        }

        /// <summary>
        /// mods\ 下有 mod.json 的目录才算包，没有的静默跳过 —— 玩家往里放别的东西是合理的。
        /// 但「我丢进来一个文件夹它怎么不显示」是真实会发生的问题，
        /// 所以这里把跳过的个数报出来，让他看见自己那个文件夹被算到了哪一类。
        /// </summary>
        private static int CountWithoutManifest(string modsPath)
        {
            try
            {
                string[] dirs = Directory.GetDirectories(modsPath);
                int n = 0;
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (!File.Exists(Path.Combine(dirs[i], ModManifest.ManifestName))) n++;
                }
                return n;
            }
            catch { return 0; }
        }

        private void ShowNotInstalled()
        {
            _where.ForeColor = Color.Firebrick;
            _where.Text =
                "没有找到游戏目录：这个程序要从 游戏目录\\tools\\ 里启动。" + Environment.NewLine +
                "现在它不在那种位置，所以它不知道该读哪个 mods\\，也不会自己建一个。" + Environment.NewLine +
                "如果你是从下载目录直接双击的，先运行部署器。";
            _summary.Text = "";
            _openMods.Enabled = false;
            _reload.Enabled = false;
        }

        private void ShowNoModsFolder(string modsPath)
        {
            _where.ForeColor = Color.DarkOrange;
            _where.Text =
                "正在看：" + modsPath + Environment.NewLine +
                "这个文件夹还不存在。装 mod 的插件会读它，但这里不建它 —— 建目录是安装程序或部署器的事。";
            _summary.Text = "";
            _openMods.Enabled = false;
            _reload.Enabled = true;
        }

        private void OpenModsFolder()
        {
            try
            {
                string modsPath = Community.ModsPath(_gameRoot);
                if (string.IsNullOrEmpty(modsPath) || !Directory.Exists(modsPath)) return;
                Process.Start("explorer.exe", "\"" + modsPath + "\"");
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "打不开文件夹：" + e.Message, "Tonic",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>双击一个包，打开它自己的文件夹 —— 看里面到底装了什么，是最常见的下一步。</summary>
        private void OpenSelected()
        {
            if (_list.SelectedItems.Count == 0) return;

            ModManifest m = _list.SelectedItems[0].Tag as ModManifest;
            if (m == null || string.IsNullOrEmpty(m.Directory)) return;

            try { Process.Start("explorer.exe", "\"" + m.Directory + "\""); }
            catch { }
        }
    }
}
