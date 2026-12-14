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
        private static void Main(string[] args)
        {
            // 命令行入口：--install <目录或 zip>…        不带参数就开界面。
            //
            // 【为什么要有它】拖入安装走的是 OLE 拖放，脚本没法模拟它；玩家遇到「拖不进去」时
            // 也没有第二条路。两条路共用 InstallOne，所以命令行上跑的就是界面上那同一个方法，
            // 不存在「验证用的实现」和「真的实现」两份。
            if (args != null && args.Length > 0)
            {
                Environment.ExitCode = CommandLine.Run(args);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    /// <summary>
    /// 命令行入口。只做界面也能做的那一件事：把目录或 zip 装进 mods\。
    ///
    /// 【它一个目录都不建】和界面同一条规矩 —— 定位不到游戏就直说，不猜，也不在下载目录里造
    /// 一个 mods\。建目录是安装程序与部署器的事。
    ///
    /// 【输出】从 cmd 里跑时会附加到父控制台；附加不上（比如从资源管理器双击）就只留退出码。
    /// 这条路上绝不弹窗 —— 被脚本调用时，一个模态窗口等于卡死。
    /// </summary>
    internal static class CommandLine
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);

        private const int AttachParentProcess = -1;

        /// <summary>0 = 全部装上；1 = 至少一个没装上；2 = 找不到游戏，或者没有 mods\ 可写。</summary>
        internal static int Run(string[] args)
        {
            AttachConsole(AttachParentProcess);

            if (args.Length < 2 || !string.Equals(args[0], "--install", StringComparison.OrdinalIgnoreCase))
            {
                Say("用法：Tonic.exe --install <目录或 zip> [更多…]");
                return 2;
            }

            string root = Community.GameRootFromLocation();
            if (string.IsNullOrEmpty(root))
            {
                Say("没找到游戏目录。Tonic 要从 游戏目录\\tools\\ 里启动。");
                return 2;
            }

            string mods = Community.ModsPath(root);
            if (string.IsNullOrEmpty(mods) || !Directory.Exists(mods))
            {
                Say("这个游戏目录里还没有 mods\\ 文件夹 —— 建目录是安装程序或部署器的事。");
                return 2;
            }

            int failed = 0;
            for (int i = 1; i < args.Length; i++)
            {
                string error;
                if (MainForm.InstallOne(args[i], mods, out error))
                {
                    Say("装好了：" + Path.GetFileName(args[i].TrimEnd(Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar)) + " -> " + mods);
                }
                else
                {
                    Say("没装上：" + args[i] + " —— " + error);
                    failed++;
                }
            }

            Say(failed == 0 ? "共 " + (args.Length - 1) + " 个，全部装上。" 
                            : "共 " + (args.Length - 1) + " 个，" + failed + " 个没装上。");
            return failed == 0 ? 0 : 1;
        }

        private static void Say(string message)
        {
            try { Console.Out.WriteLine(message); }
            catch { }
        }
    }

    /// <summary>
    /// Tonic：mods\ 的管理器。
    ///
    /// 【第一版只做三件事】列出来、读声明、标冲突。这三件全是只读的，做错了不会弄坏任何人的游戏 ——
    /// 而这个程序面对的是别人已经装好的游戏目录，它没有资格去改那里的文件。
    ///
    /// 【现在多做的三件】启用/禁用、拖入安装、卸载。它们都改磁盘，所以每一条都守同一个规矩：
    /// 改动只落在包自己那个目录里，或者只删它自己那个目录。跨包的东西（mods\ 本身、
    /// 别人的包）一概不碰 —— 一个管理器把玩家的两个 mod 一起弄坏，比它什么都不做还糟。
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
        private readonly Button _toggle = new Button();
        private readonly Button _uninstall = new Button();
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();

        private string _gameRoot;
        private string _modsPath;

        /// <summary>
        /// 当前显示顺序。右键菜单的上下移改的是它，改完写回 mods\order.txt。
        /// 存一份而不是每次重读磁盘：拖动与连点上下移时，中间状态必须立刻生效，
        /// 否则第二次点击会基于一个还没写盘的世界去算。
        /// </summary>
        private List<ModManifest> _ordered = new List<ModManifest>();

        internal MainForm()
        {
            Text = "Tonic —— mods 管理器";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(880, 520);
            MinimumSize = new Size(660, 400);
            AllowDrop = true;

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

            // 顺序右起：打开文件夹、卸载、启用/禁用、刷新。
            // 最右那个用得最多，最左那个删东西 —— 中间隔着一个按钮，
            // 免得「打开文件夹」按偏一格变成了「卸载」。
            _uninstall.Text = "卸载…";
            _uninstall.Dock = DockStyle.Right;
            _uninstall.Width = 84;
            _uninstall.Enabled = false;
            _uninstall.Click += delegate { UninstallSelected(); };

            _toggle.Text = "禁用";
            _toggle.Dock = DockStyle.Right;
            _toggle.Width = 84;
            _toggle.Enabled = false;
            _toggle.Click += delegate { ToggleSelected(); };

            _summary.Dock = DockStyle.Fill;
            _summary.TextAlign = ContentAlignment.MiddleLeft;

            // Dock 的占位顺序跟添加顺序相反：先加的 Right 靠最右，Fill 最后加才吃剩下的。
            bottom.Controls.Add(_openMods);
            bottom.Controls.Add(_uninstall);
            bottom.Controls.Add(_toggle);
            bottom.Controls.Add(_reload);
            bottom.Controls.Add(_summary);

            _list.SelectedIndexChanged += delegate { SyncButtons(); };

            BuildMenu();
            _list.ContextMenuStrip = _menu;

            // 拖入安装：把一个装好的包目录、或者一个 zip 拖到窗口上。
            DragEnter += delegate(object sender, DragEventArgs e)
            {
                e.Effect = CanAcceptDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object sender, DragEventArgs e) { AcceptDrop(e.Data); };

            Controls.Add(_list);
            Controls.Add(bottom);
            Controls.Add(_where);
        }

        /// <summary>
        /// 选中项变了，按钮跟着变。
        ///
        /// 选中一个坏包（读不出清单的那行）时两个都不给用：坏包没有 Directory 可以动，
        /// 而「禁用」一个读不出来的包没有意义 —— 它本来就不会被加载。
        /// </summary>
        private void SyncButtons()
        {
            ModManifest m = SelectedManifest();
            bool usable = m != null && !string.IsNullOrEmpty(m.Directory);
            _toggle.Enabled = usable;
            _uninstall.Enabled = usable;
            _toggle.Text = usable && m.Enabled ? "禁用" : "启用";
        }

        private ModManifest SelectedManifest()
        {
            if (_list.SelectedItems.Count == 0) return null;
            return _list.SelectedItems[0].Tag as ModManifest;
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
                _modsPath = modsPath;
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

            // 按 mods\order.txt 排，再把结果记进 _ordered —— 右键的上移下移改的是它。
            List<string> orderProblems;
            List<string> order = ModManifest.ReadOrder(modsPath, out orderProblems);
            List<string> unknownIds;
            mods = ModManifest.ApplyOrder(mods, order, out unknownIds);
            _ordered = mods;

            List<ModConflict> conflicts = ModManifest.FindConflicts(mods);

            // 缺依赖：requires 写了本机没有任何包满足的 id。
            // 这一条和冲突是两件事：冲突是两个包抢同一个 target，谁都没坏；
            // 缺依赖是这个包一定跑不起来，所以它的行色比冲突重。
            List<ModMissing> missing = ModManifest.FindMissingRequires(mods);

            // 一个包可能同时卷进好几处冲突，也可能一处都没有。
            // 先按 id 归好，填行时直接查 —— 否则每个包都要再扫一遍冲突表。
            Dictionary<string, List<ModConflict>> byId =
                new Dictionary<string, List<ModConflict>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < conflicts.Count; i++)
            {
                AddTo(byId, conflicts[i].FirstId, conflicts[i]);
                AddTo(byId, conflicts[i].SecondId, conflicts[i]);
            }

            Dictionary<string, List<ModMissing>> missingById =
                new Dictionary<string, List<ModMissing>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < missing.Count; i++) AddMissingTo(missingById, missing[i].OwnerId, missing[i]);

            // 坏包排在最上面。一个列表如果坏包沉在底部，玩家看到「5 个包」就以为没事了，
            // 而坏包恰恰是唯一需要他动手去修的东西。
            //
            // 四组的顺序是「这个包还能不能跑」：读不出来的最前，其次是缺依赖，
            // 再次是冲突，最后是正常。缺依赖排在冲突前面，因为它一定跑不起来，
            // 而冲突的两个包可能相安无事 —— 玩家按这个顺序从上往下修，前一个修完再往下的才是真问题。
            List<ListViewItem> broken = new List<ListViewItem>();
            List<ListViewItem> lacking = new List<ListViewItem>();
            List<ListViewItem> clashing = new List<ListViewItem>();
            List<ListViewItem> normal = new List<ListViewItem>();

            for (int i = 0; i < problems.Count; i++)
                broken.Add(BrokenRow(problems[i]));

            for (int i = 0; i < mods.Count; i++)
            {
                List<ModConflict> mine;
                byId.TryGetValue(mods[i].Id, out mine);
                List<ModMissing> lacks;
                missingById.TryGetValue(mods[i].Id, out lacks);
                ListViewItem row = Row(mods[i], mine, lacks);
                if (lacks != null && lacks.Count > 0) lacking.Add(row);
                else if (mine != null && mine.Count > 0) clashing.Add(row);
                else normal.Add(row);
            }

            _list.Items.AddRange(broken.ToArray());
            _list.Items.AddRange(lacking.ToArray());
            _list.Items.AddRange(clashing.ToArray());
            _list.Items.AddRange(normal.ToArray());

            string text = Community.Summarize(mods.Count, conflicts.Count, problems.Count);

            // 缺依赖单独说一句。不说的话，玩家看到的是「3 个包，0 处冲突」，
            // 然后去游戏里发现有一个包什么都没做，而在 Tonic 里它看起来完全正常。
            int lackingCount = 0;
            for (int i = 0; i < mods.Count; i++)
            {
                List<ModMissing> mine;
                if (missingById.TryGetValue(mods[i].Id, out mine) && mine != null && mine.Count > 0) lackingCount++;
            }
            if (lackingCount > 0)
                text += "；" + lackingCount + " 个包缺依赖（" + missing[0].MissingId + " 等）";

            int noManifest = CountWithoutManifest(modsPath);
            if (noManifest > 0)
                text += "；另有 " + noManifest + " 个文件夹没有 " + ModManifest.ManifestName + "，不算包";

            // order.txt 里写了却没有对应包的 id：多半是包被删了而文件没跟着改，
            // 或者 id 拼错了。不说出来的后果是玩家改了半天顺序，发现某个包怎么也不动。
            if (orderProblems.Count > 0)
                text += "；" + ModManifest.OrderFileName + " 读不了（" + orderProblems[0] + "），现在按目录名排";
            else if (unknownIds.Count > 0)
                text += "；" + ModManifest.OrderFileName + " 里还写着 " + unknownIds.Count +
                        " 个不存在的包（" + string.Join("、", unknownIds.ToArray()) + "）";

            int disabledCount = 0;
            for (int i = 0; i < mods.Count; i++) if (!mods[i].Enabled) disabledCount++;
            if (disabledCount > 0) text += "；其中 " + disabledCount + " 个已禁用";

            _summary.ForeColor = SystemColors.ControlText;
            _summary.Text = text;

            _reload.Enabled = true;
        }

        private static ListViewItem Row(ModManifest m, List<ModConflict> conflicts, List<ModMissing> lacks)
        {
            ListViewItem row = new ListViewItem(Path.GetFileName(m.Directory ?? ""));
            row.SubItems.Add(m.Name ?? "");
            row.SubItems.Add(m.Version ?? "");
            row.SubItems.Add(KindText(m.Kind));
            row.SubItems.Add(m.Targets.Count == 0 ? "（没有声明）" : string.Join("、", m.Targets.ToArray()));
            row.SubItems.Add(StatusText(m, conflicts, lacks));
            row.Tag = m;

            // 三种行色的轻重按「这个包还能不能跑」排：
            // 灰是玩家自己关掉的，他不需要做什么；橙是抢了同一个 target，可能相安无事；
            // Crimson 是缺依赖，那个包一定跑不起来 —— 比冲突重，比读不出来轻。
            // Firebrick 留给读不出来的包，那个连清单都没有。
            if (!m.Enabled)
                row.ForeColor = SystemColors.GrayText;
            else if (lacks != null && lacks.Count > 0)
                row.ForeColor = Color.Crimson;
            else if (conflicts != null && conflicts.Count > 0)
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

        private static string StatusText(ModManifest m, List<ModConflict> conflicts, List<ModMissing> lacks)
        {
            // 顺序是「这个包还能不能跑」：不能跑的最先说。
            // 禁用排在最前，因为那是玩家自己按的，他多半正想知道自己关了哪些。
            if (!m.Enabled) return "已禁用";

            // 缺依赖排在冲突前面：缺依赖的包一定跑不起来，冲突的两个包可能相安无事。
            // 把冲突排在前面，玩家会先去调顺序，而真正该做的是去装那个缺的包。
            if (lacks != null && lacks.Count > 0)
            {
                if (lacks.Count == 1) return "缺依赖：" + lacks[0].MissingId;
                return "缺 " + lacks.Count + " 个依赖：" + lacks[0].MissingId + " 等";
            }

            string id = m.Id;
            if (conflicts == null || conflicts.Count == 0) return "正常";

            ModConflict first = conflicts[0];
            string other = string.Equals(first.FirstId, id, StringComparison.Ordinal)
                ? first.SecondId
                : first.FirstId;

            if (conflicts.Count == 1)
                return "与 " + other + " 冲突（" + first.Target + "）";
            return "与 " + other + " 等冲突（" + conflicts.Count + " 处）";
        }

        private static void AddMissingTo(Dictionary<string, List<ModMissing>> map, string id, ModMissing m)
        {
            List<ModMissing> list;
            if (!map.TryGetValue(id, out list))
            {
                list = new List<ModMissing>();
                map[id] = list;
            }
            list.Add(m);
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

        /// <summary>
        /// 右键菜单。底部只有两个按钮的位置，而这里要做的事有六件 ——
        /// 挤成一排的结果是每个都窄到看不清字，于是玩家去猜哪个是哪个。
        /// </summary>
        private void BuildMenu()
        {
            _menu.Items.Add("启用 / 禁用", null, delegate { ToggleSelected(); });
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("上移（更早加载）", null, delegate { MoveSelected(-1); });
            _menu.Items.Add("下移（更晚加载）", null, delegate { MoveSelected(1); });
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("打开文件夹", null, delegate { OpenSelected(); });
            _menu.Items.Add("卸载…", null, delegate { UninstallSelected(); });

            _menu.Opening += delegate
            {
                ModManifest m = SelectedManifest();
                bool usable = m != null && !string.IsNullOrEmpty(m.Directory);
                // 只读不出来的行（坏包）一个都不给用：它没有目录可动。
                for (int i = 0; i < _menu.Items.Count; i++) _menu.Items[i].Enabled = usable;

                if (!usable) return;

                int index = _ordered.IndexOf(m);
                _menu.Items[2].Enabled = index > 0;
                _menu.Items[3].Enabled = index >= 0 && index < _ordered.Count - 1;
                _menu.Items[0].Text = m.Enabled ? "禁用" : "启用";
            };
        }

        /// <summary>
        /// 把选中的包往上或往下挪一格，然后写回 mods\order.txt。
        ///
        /// 挪的是 _ordered 里的位置，不是表格行的位置 —— 表格是它渲染出来的结果。
        /// 反过来做（先动行、再从行推数组）在坏包混在里面时会对不上：
        /// 那些行没有 ModManifest，挪它们等于挪一个空位。
        /// </summary>
        private void MoveSelected(int delta)
        {
            ModManifest m = SelectedManifest();
            if (m == null) return;

            int index = _ordered.IndexOf(m);
            if (index < 0) return;

            int target = index + delta;
            if (target < 0 || target >= _ordered.Count) return;

            if (!m.Enabled)
            {
                SetHint("禁用的包不参与加载顺序，先启用它。");
                return;
            }

            ModManifest other = _ordered[target];
            _ordered[target] = m;
            _ordered[index] = other;

            string error;
            if (!ModManifest.WriteOrder(_modsPath, _ordered, out error))
            {
                MessageBox.Show(this, error, "Tonic", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string keep = m.Id;
            Reload();
            Reselect(keep);
            SetHint("已挪到第 " + (target + 1) + " 位（更" + (delta < 0 ? "早" : "晚") + "加载）：" + keep);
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

        /// <summary>
        /// 启用 / 禁用选中的包。
        ///
        /// 只写或删那个标记文件，包里的别的东西一概不碰 —— 所以反复开关不会改坏任何人的作品。
        /// 改完整体重读一遍，而不是只改那一行的颜色：状态列还要重算冲突，
        /// 而冲突是跨包的，手改一行必然和真实情况对不上。
        /// </summary>
        private void ToggleSelected()
        {
            ModManifest m = SelectedManifest();
            if (m == null || string.IsNullOrEmpty(m.Directory)) return;

            bool target = !m.Enabled;
            string error;
            if (!ModManifest.SetEnabled(m.Directory, target, out error))
            {
                // 返回 false 有两种意思：已经是要的状态（不是错），或者真出错了。
                // 前者不该弹框 —— 玩家连点两下不该看到警告。
                if (!string.IsNullOrEmpty(error))
                {
                    MessageBox.Show(this, error, "Tonic",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }

            string keep = m.Id;
            Reload();
            Reselect(keep);
            SetHint((target ? "已启用：" : "已禁用：") + keep);
        }

        /// <summary>
        /// 卸载选中的包。删的是这个包自己那个目录，别的一概不碰。
        ///
        /// 确认框里要写清「删掉整个文件夹」而不是「删掉这个 mod」——
        /// 后者听起来像还能从别处恢复，而这里真的是把那些文件删了。
        /// </summary>
        private void UninstallSelected()
        {
            ModManifest m = SelectedManifest();
            if (m == null || string.IsNullOrEmpty(m.Directory)) return;

            if (!Directory.Exists(m.Directory))
            {
                SetHint("这个目录已经不在了：" + m.Directory);
                Reload();
                return;
            }

            DialogResult answer = MessageBox.Show(
                this,
                "要删掉这个包的整个文件夹吗？" + Environment.NewLine + Environment.NewLine +
                m.Display() + Environment.NewLine +
                m.Directory + Environment.NewLine + Environment.NewLine +
                "里面的文件会被真正删除，不进回收站。" + Environment.NewLine +
                "想留着以后再用的话，先自己备份一份。",
                "卸载 " + m.Id,
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK) return;

            try
            {
                Directory.Delete(m.Directory, true);
                SetHint("已删除：" + m.Id);
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "删不掉：" + e.Message, "Tonic",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Reload();
        }

        private void SetHint(string text)
        {
            _summary.ForeColor = Color.ForestGreen;
            _summary.Text = text;
        }

        /// <summary>按 id 找回原来选中的那一条 —— 刷新之后选择不该跳走。</summary>
        private void Reselect(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = 0; i < _list.Items.Count; i++)
            {
                ModManifest m = _list.Items[i].Tag as ModManifest;
                if (m != null && string.Equals(m.Id, id, StringComparison.Ordinal))
                {
                    _list.Items[i].Selected = true;
                    _list.Items[i].Focused = true;
                    _list.EnsureVisible(i);
                    return;
                }
            }
        }

        /// <summary>
        /// 拖进来的东西能不能收。只认两样：一个带 mod.json 的目录，或者一个 zip。
        ///
        /// 别的都拒绝 —— 拖进来一张图就把它当包收下的后果，是玩家的 mods\ 里
        /// 多出一个他不知道为什么在那里的文件夹。
        /// </summary>
        private bool CanAcceptDrop(IDataObject data)
        {
            if (data == null || string.IsNullOrEmpty(_modsPath)) return false;
            if (!Directory.Exists(_modsPath)) return false;

            string[] paths = GetDroppedPaths(data);
            if (paths == null || paths.Length == 0) return false;

            for (int i = 0; i < paths.Length; i++)
            {
                if (Directory.Exists(paths[i]))
                {
                    if (File.Exists(Path.Combine(paths[i], ModManifest.ManifestName))) return true;
                }
                else if (File.Exists(paths[i]))
                {
                    if (string.Equals(Path.GetExtension(paths[i]), ".zip", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static string[] GetDroppedPaths(IDataObject data)
        {
            try
            {
                if (!data.GetDataPresent(DataFormats.FileDrop)) return null;
                return data.GetData(DataFormats.FileDrop) as string[];
            }
            catch { return null; }
        }

        /// <summary>
        /// 收下一个包：目录整个拷进 mods\，zip 解开到 mods\&lt;zip 名&gt;\。
        ///
        /// 先拷到临时目录、验过清单、再挪进 mods\ —— 顺序是这个功能的全部要害。
        /// 直接写进 mods\ 的话，中途失败会留下一个读不出来的包，
        /// 而玩家的第一反应是「这个 mod 有问题」，不是「拷贝被打断了」。
        /// </summary>
        private void AcceptDrop(IDataObject data)
        {
            string[] paths = GetDroppedPaths(data);
            if (paths == null || paths.Length == 0) return;

            int installed = 0;
            List<string> failed = new List<string>();

            for (int i = 0; i < paths.Length; i++)
            {
                try
                {
                    string error;
                    if (InstallOne(paths[i], _modsPath, out error)) installed++;
                    else failed.Add(Path.GetFileName(paths[i]) + "：" + error);
                }
                catch (Exception e)
                {
                    failed.Add(Path.GetFileName(paths[i]) + "：" + e.Message);
                }
            }

            Reload();

            if (failed.Count == 0)
            {
                SetHint(installed > 0 ? "装好了 " + installed + " 个包。" : "没有被收下的文件。");
                return;
            }

            _summary.ForeColor = Color.Firebrick;
            _summary.Text = installed + " 个装好了，" + failed.Count + " 个没收下";
            MessageBox.Show(this, string.Join(Environment.NewLine, failed.ToArray()), "Tonic",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>装一个东西，成功返回 true。error 是给人看的一句话。</summary>
        /// <summary>
        /// 装一个目录或一个 zip 进 mods\。静态且显式收 modsPath：命令行那条路没有窗体，
        /// 而这两条路必须是同一份实现。
        /// </summary>
        internal static bool InstallOne(string path, string modsPath, out string error)
        {
            error = null;
            if (Directory.Exists(path))
                return InstallFromDirectory(path, modsPath, out error);
            if (File.Exists(path) && string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
                return InstallFromZip(path, modsPath, out error);

            error = "既不是文件夹也不是 zip";
            return false;
        }

        internal static bool InstallFromDirectory(string sourceDir, string modsPath, out string error)
        {
            error = null;

            ModManifest probe;
            string why;
            if (!ModManifest.TryLoad(sourceDir, out probe, out why))
            {
                error = "这个文件夹里没有能读的 " + ModManifest.ManifestName + " —— " + why;
                return false;
            }

            string target = Path.Combine(modsPath, Path.GetFileName(sourceDir.TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

            if (Directory.Exists(target))
            {
                error = target + " 已经有了，先自己处理掉那个再拖";
                return false;
            }

            CopyDirectory(sourceDir, target);
            return true;
        }

        internal static bool InstallFromZip(string zipPath, string modsPath, out string error)
        {
            error = null;
            string name = Path.GetFileNameWithoutExtension(zipPath);
            if (string.IsNullOrEmpty(name))
            {
                error = "zip 名字是空的";
                return false;
            }

            string target = Path.Combine(modsPath, name);
            if (Directory.Exists(target))
            {
                error = target + " 已经有了，先自己处理掉那个再拖";
                return false;
            }

            // 解到 mods\ 里一个带前缀的临时目录，验过清单再改名。
            // 同一个卷内改目录名是原子的，所以玩家看到的要么什么都没有、要么是一个完整的包。
            string staging = Path.Combine(modsPath, ".tonic-staging-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                using (System.IO.Compression.ZipArchive zip =
                       System.IO.Compression.ZipFile.OpenRead(zipPath))
                {
                    foreach (System.IO.Compression.ZipArchiveEntry entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;   // 目录条目
                        string dest = Path.Combine(staging, entry.FullName);
                        string parent = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        using (Stream from = entry.Open())
                        using (FileStream to = File.Create(dest))
                            from.CopyTo(to);
                    }
                }

                ModManifest probe;
                string why;
                if (!ModManifest.TryLoad(staging, out probe, out why))
                {
                    error = "解开以后没有能读的 " + ModManifest.ManifestName + " —— " + why;
                    return false;
                }

                Directory.Move(staging, target);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            }
        }

        private static void CopyDirectory(string from, string to)
        {
            Directory.CreateDirectory(to);
            string[] files = Directory.GetFiles(from);
            for (int i = 0; i < files.Length; i++)
            {
                File.Copy(files[i], Path.Combine(to, Path.GetFileName(files[i])), true);
            }
            string[] dirs = Directory.GetDirectories(from);
            for (int i = 0; i < dirs.Length; i++)
            {
                CopyDirectory(dirs[i], Path.Combine(to, Path.GetFileName(dirs[i])));
            }
        }
    }
}
