using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using BurgerShopLocale;

namespace Syrup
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
    /// Syrup：mod 开发机。
    ///
    /// 三件事，顺序是刻意的：从模板起一个包、在写进游戏目录之前先验一遍、然后才写。
    /// 「写进去之后才发现读不了」的代价全在玩家那边 —— 他要在游戏里看到一个不生效的包，
    /// 自己找原因，而原因只是作者少写了一个字段。
    /// </summary>
    internal sealed class MainForm : Form
    {
        private readonly Label _where = new Label();
        private readonly Label _state = new Label();
        private readonly TextBox _text = new TextBox();
        private readonly Button _asset = new Button();
        private readonly Button _extension = new Button();
        private readonly Button _preset = new Button();
        private readonly Button _validate = new Button();
        private readonly Button _write = new Button();

        private string _gameRoot;

        // 三份起点。id 故意用 yourname. 开头 —— 这是给作者改的，不是能直接装的成品。
        // syrup/templates/ 下那三份用的是 template.*，那是仓库里的校验样本，用途不同。
        private static readonly string[] TemplateAsset =
        {
            "{",
            "  \"schema\": 1,",
            "  \"id\": \"yourname.my-asset-pack\",",
            "  \"name\": \"我的资源包\",",
            "  \"version\": \"0.1.0\",",
            "  \"kind\": \"asset\",",
            "  \"author\": \"yourname\",",
            "  \"description\": \"换了哪个资源、换成什么。列表里显示的就是这一行。\",",
            "  \"targets\": [\"asset:yourname/what-this-replaces\"]",
            "}"
        };

        private static readonly string[] TemplateExtension =
        {
            "{",
            "  \"schema\": 1,",
            "  \"id\": \"yourname.my-extension\",",
            "  \"name\": \"我的扩展\",",
            "  \"version\": \"0.1.0\",",
            "  \"kind\": \"extension\",",
            "  \"author\": \"yourname\",",
            "  \"description\": \"编译好的 dll 放进这个目录。宿主加载后会自己探测它改了什么。\"",
            "}"
        };

        private static readonly string[] TemplatePreset =
        {
            "{",
            "  \"schema\": 1,",
            "  \"id\": \"yourname.my-preset\",",
            "  \"name\": \"我的预设\",",
            "  \"version\": \"0.1.0\",",
            "  \"kind\": \"preset\",",
            "  \"author\": \"yourname\",",
            "  \"description\": \"一组配置值。装上之后合并进修改器的配置，键名见说明书。\",",
            "  \"targets\": [\"config:nesarf.burgershop.modder\"]",
            "}"
        };

        internal MainForm()
        {
            Text = "Syrup —— mod 开发机";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 600);
            MinimumSize = new Size(700, 460);

            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildLayout();
            Reload();
            UseTemplate(TemplateAsset, false);
        }

        private void BuildLayout()
        {
            _where.Dock = DockStyle.Top;
            _where.Height = 62;
            _where.Padding = new Padding(14, 9, 14, 0);
            _where.TextAlign = ContentAlignment.TopLeft;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 46;
            bar.Padding = new Padding(12, 9, 12, 0);
            bar.WrapContents = false;

            Style(_asset, "资源包模板");
            Style(_extension, "扩展模板");
            Style(_preset, "预设模板");

            _asset.Click += delegate { UseTemplate(TemplateAsset, true); };
            _extension.Click += delegate { UseTemplate(TemplateExtension, true); };
            _preset.Click += delegate { UseTemplate(TemplatePreset, true); };

            Label hint = new Label();
            hint.Text = "选一个起点，改完点「验证」，通过了再写进 mods\\";
            hint.AutoSize = true;
            hint.Margin = new Padding(10, 6, 0, 0);

            bar.Controls.Add(_asset);
            bar.Controls.Add(_extension);
            bar.Controls.Add(_preset);
            bar.Controls.Add(hint);

            _text.Dock = DockStyle.Fill;
            _text.Multiline = true;
            _text.AcceptsReturn = true;
            _text.AcceptsTab = true;
            _text.WordWrap = false;
            _text.ScrollBars = ScrollBars.Both;
            _text.Font = new Font("Consolas", 10f);
            _text.MaxLength = 0;
            _text.HideSelection = false;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 46;
            bottom.Padding = new Padding(14, 8, 14, 8);

            _write.Text = "写进 mods\\";
            _write.Dock = DockStyle.Right;
            _write.Width = 130;
            _write.Click += delegate { WriteIt(); };

            _validate.Text = "验证";
            _validate.Dock = DockStyle.Right;
            _validate.Width = 90;
            _validate.Click += delegate { ValidateOnly(); };

            _state.Dock = DockStyle.Fill;
            _state.TextAlign = ContentAlignment.MiddleLeft;

            // Dock 的占位顺序和添加顺序相反：先加的 Right 靠最右，Fill 最后加才吃剩下的。
            bottom.Controls.Add(_write);
            bottom.Controls.Add(_validate);
            bottom.Controls.Add(_state);

            // Fill 最先加、最后布局；两个 Top 里后加的 _where 排在最上面。
            Controls.Add(_text);
            Controls.Add(bottom);
            Controls.Add(bar);
            Controls.Add(_where);
        }

        private static void Style(Button b, string text)
        {
            b.Text = text;
            b.Width = 110;
            b.Height = 28;
            b.Margin = new Padding(0, 0, 8, 0);
        }

        private void Reload()
        {
            _gameRoot = Community.GameRootFromLocation();
            if (string.IsNullOrEmpty(_gameRoot))
            {
                _where.ForeColor = Color.Firebrick;
                _where.Text =
                    "没有找到游戏目录：这个程序要从 游戏目录\\tools\\ 里启动。" + Environment.NewLine +
                    "现在它不在那种位置，所以不知道该往哪个 mods\\ 里写，也不会自己造一个。";
                _write.Enabled = false;
                return;
            }

            _where.ForeColor = SystemColors.ControlText;
            _where.Text = "游戏目录：" + _gameRoot + Environment.NewLine +
                          "包会写进：" + Community.ModsPath(_gameRoot);
            _write.Enabled = true;
        }

        private void UseTemplate(string[] lines, bool announce)
        {
            _text.Text = string.Join("\r\n", lines);
            _text.SelectionStart = 0;
            _text.SelectionLength = 0;

            if (announce)
                Say("模板已填入。把 yourname 改成你自己的，再点「验证」。", SystemColors.ControlText);
        }

        private void Say(string message, Color color)
        {
            _state.ForeColor = color;
            _state.Text = message;
        }

        private void ValidateOnly()
        {
            ModManifest m;
            string error;
            if (!Validate(_text.Text, out m, out error))
            {
                Say("读不过去：" + error, Color.Firebrick);
                return;
            }

            Say("读得动：" + m.Display() + " · " + KindText(m.Kind) +
                " · 声明了 " + m.Targets.Count + " 项", Color.ForestGreen);
        }

        private void WriteIt()
        {
            if (string.IsNullOrEmpty(_gameRoot))
            {
                Say("还没有定位到游戏目录，没有地方可写。", Color.Firebrick);
                return;
            }

            string mods = Community.ModsPath(_gameRoot);
            if (string.IsNullOrEmpty(mods) || !Directory.Exists(mods))
            {
                Say("这个游戏目录里还没有 mods\\ 文件夹 —— 建目录是安装程序或部署器的事。",
                    Color.Firebrick);
                return;
            }

            ModManifest m;
            string error;
            if (!Validate(_text.Text, out m, out error))
            {
                Say("没有写：这份清单读不过去 —— " + error, Color.Firebrick);
                return;
            }

            string target = Path.Combine(mods, m.Id);
            bool exists = Directory.Exists(target);
            if (exists)
            {
                DialogResult answer = MessageBox.Show(
                    this,
                    "已经有 " + m.Id + " 这个包了。" + Environment.NewLine + Environment.NewLine +
                    "继续会覆盖它的 " + ModManifest.ManifestName + "；包里的其他文件不动。",
                    "Syrup",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.OK) return;
            }

            try
            {
                Directory.CreateDirectory(target);
                File.WriteAllText(
                    Path.Combine(target, ModManifest.ManifestName),
                    _text.Text,
                    new UTF8Encoding(false));
                Say((exists ? "覆盖好了：" : "写好了：") + target, Color.ForestGreen);
            }
            catch (Exception e)
            {
                Say("写不进去：" + e.Message, Color.Firebrick);
            }
        }

        /// <summary>
        /// 在临时目录里真读一遍。清单读取器只认目录，所以先落一份临时文件 ——
        /// 于是写进游戏目录的东西一定刚刚被同一份读取器验过。
        /// 临时目录用完就删：绝不在玩家的 mods\ 里留下一个读不了的包。
        /// </summary>
        private static bool Validate(string text, out ModManifest manifest, out string error)
        {
            manifest = null;
            error = null;

            string temp = Path.Combine(Path.GetTempPath(), "syrup-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                File.WriteAllText(Path.Combine(temp, ModManifest.ManifestName),
                    text, new UTF8Encoding(false));
                return ModManifest.TryLoad(temp, out manifest, out error);
            }
            catch (Exception e)
            {
                error = "验证时出错：" + e.Message;
                return false;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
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
    }
}
