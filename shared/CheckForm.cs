using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BurgerShopLocale
{
    /// <summary>
    /// 游戏完整性验证窗口。
    ///
    /// 【它做什么】
    /// 打开就开始跑：进度条往前走，下面一行行把检查到的项目写出来。
    /// 跑完给一句结论 —— 游戏完整、只是有提醒、或者缺东西。
    ///
    /// 【为什么单开一个窗口而不是就地显示】
    /// 检查要读几十个文件、算几个哈希。主窗口卡住不动会让人以为程序死了，
    /// 所以这里是独立窗口，检查跑在后台线程上，界面照样能刷新进度。
    ///
    /// 【谁能用它】
    /// 安装程序和数值修改器共用这一个窗口 —— 两边看到的结论必须一致，
    /// 否则用户会拿到两种互相矛盾的说法。
    ///
    /// 【结论怎么用】
    /// 调用方在 ShowDialog() 之后读 <see cref="Report"/>：它不是 null 就说明
    /// 至少跑完过一次。安装程序靠 Passed 决定「安装」按钮能不能点。
    /// </summary>
    internal sealed class CheckForm : Form
    {
        private readonly string _root;
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly TextBox _log = new TextBox();
        private readonly Label _verdict = new Label();
        private readonly Button _again = new Button();
        private readonly Button _close = new Button();

        /// <summary>最近一次的检查结果。没跑完过就是 null。</summary>
        internal CheckReport Report { get; private set; }

        /// <summary>没有挡住安装的项时为 true。</summary>
        internal bool Passed { get { return Report != null && !Report.HasBlocker; } }

        internal CheckForm(string root)
        {
            _root = root ?? "";
            BuildUi();
        }

        private void BuildUi()
        {
            SuspendLayout();

            Text = Txt.T("游戏完整性检查");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(620, 480);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            BackColor = Color.FromArgb(250, 250, 252);

            Label title = new Label();
            title.Text = Txt.T("正在核对这份游戏");
            title.Font = new Font(Font.FontFamily, 13f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(38, 42, 56);
            title.AutoSize = true;
            title.Location = new Point(22, 18);
            Controls.Add(title);

            Label where = new Label();
            where.Text = _root;
            where.ForeColor = Color.FromArgb(120, 126, 140);
            where.AutoEllipsis = true;
            where.Size = new Size(576, 20);
            where.Location = new Point(24, 48);
            Controls.Add(where);

            _bar.Location = new Point(24, 76);
            _bar.Size = new Size(572, 8);
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Minimum = 0;
            _bar.Maximum = 100;
            Controls.Add(_bar);

            _log.Location = new Point(24, 96);
            _log.Size = new Size(572, 300);
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.BackColor = Color.White;
            _log.BorderStyle = BorderStyle.FixedSingle;
            _log.Font = new Font("Consolas", 9.5f);
            Controls.Add(_log);

            _verdict.Location = new Point(24, 404);
            _verdict.Size = new Size(572, 24);
            _verdict.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            _verdict.ForeColor = Color.FromArgb(38, 42, 56);
            Controls.Add(_verdict);

            _again.Text = Txt.T("重新检查");
            _again.Location = new Point(400, 436);
            _again.Size = new Size(96, 32);
            _again.Click += (s, e) => Start();
            Controls.Add(_again);

            _close.Text = Txt.T("关闭");
            _close.Location = new Point(504, 436);
            _close.Size = new Size(92, 32);
            _close.Click += (s, e) => Close();
            Controls.Add(_close);

            // 打开就开始跑，省一次点击。
            Shown += (s, e) => Start();

            ResumeLayout();
        }

        private bool _running;

        private void Start()
        {
            if (_running) return;
            _running = true;
            _again.Enabled = false;
            _log.Clear();
            _verdict.Text = Txt.T("正在检查…");
            _verdict.ForeColor = Color.FromArgb(38, 42, 56);
            _bar.Value = 0;
            Report = null;

            Task.Factory.StartNew(() =>
            {
                try
                {
                    return GameCheck.Run(_root, (pct, msg) =>
                    {
                        try
                        {
                            BeginInvoke((Action)(() =>
                            {
                                _bar.Value = Math.Max(0, Math.Min(100, pct));
                                Append("· " + msg);
                            }));
                        }
                        catch { /* 窗口关掉了就不再回报 */ }
                    });
                }
                catch (Exception ex)
                {
                    CheckReport r = new CheckReport();
                    r.Root = _root;
                    r.Items.Add(new CheckItem(
                        CheckLevel.Warn,
                        Txt.T("检查出错"),
                        ex.Message,
                        Txt.T("这一项没查完，其余项照常。可以点「重新检查」再试一次。"),
                        null));
                    return r;
                }
            }).ContinueWith(t =>
            {
                try
                {
                    BeginInvoke((Action)(() => Finish(t.Result)));
                }
                catch { }
            });
        }

        private void Finish(CheckReport report)
        {
            Report = report;
            _running = false;
            _again.Enabled = true;
            _bar.Value = 100;

            foreach (CheckItem it in report.Items)
            {
                string mark;
                switch (it.Level)
                {
                    case CheckLevel.Pass: mark = Txt.T("[通过]"); break;
                    case CheckLevel.Note: mark = Txt.T("[说明]"); break;
                    case CheckLevel.Warn: mark = Txt.T("[提醒]"); break;
                    default: mark = Txt.T("[缺]"); break;
                }
                Append("");
                Append(mark + " " + it.Title);
                if (!string.IsNullOrEmpty(it.Detail)) Append("       " + it.Detail);
                if (!string.IsNullOrEmpty(it.Hint)) Append("       " + it.Hint);
                if (!string.IsNullOrEmpty(it.Url)) Append("       " + it.Url);
            }

            Append("");
            Append(report.Verdict);

            if (report.HasBlocker)
            {
                _verdict.Text = Txt.T("不完整：修好之后才能安装。");
                _verdict.ForeColor = Color.FromArgb(180, 60, 50);
            }
            else if (report.HasWarn)
            {
                _verdict.Text = Txt.T("可以安装，上面有提醒。");
                _verdict.ForeColor = Color.FromArgb(170, 120, 30);
            }
            else
            {
                _verdict.Text = Txt.T("游戏完整，可以安装。");
                _verdict.ForeColor = Color.FromArgb(40, 130, 90);
            }
        }

        private void Append(string line)
        {
            _log.AppendText(line + Environment.NewLine);
        }
    }
}
