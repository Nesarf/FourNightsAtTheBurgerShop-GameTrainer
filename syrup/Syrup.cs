using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        private static void Main(string[] args)
        {
            // 命令行入口：不给参数就开界面。
            //
            // 【为什么要有它】「先验一遍再写进去」是这个程序的承诺，而脚本里没法打开窗口；
            // 命令行上跑的就是界面上那同一个 DeepCheck 与 CompileInto，不是另写的一份。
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
    /// 命令行入口。三个子命令，各自调界面上的同一个方法：
    ///
    ///   --validate <包目录>            读清单 + DeepCheck
    ///   --compile  <包目录> [源码.cs]   编成包里的 dll（不给源码就找 Plugin.cs）
    ///   --export   <包目录> [目标.zip]  打包（不给目标就存桌面）
    ///
    /// 退出码：0 = 没问题；1 = 有问题（清单读不了、还有待处理的项、编译失败）；
    /// 2 = 用法不对、找不到包，或者环境缺东西。
    ///
    /// 【它一个目录都不建】和界面同一条规矩：定位不到游戏就直说，不猜。
    /// 【输出】从 cmd 里跑时附加到父控制台，附加不上就只留退出码；这条路上不弹窗。
    /// </summary>
    internal static class CommandLine
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);

        internal static int Run(string[] args)
        {
            AttachConsole(-1);

            if (args.Length < 2)
            {
                Say("用法：");
                Say("  Syrup.exe --validate <包目录>");
                Say("  Syrup.exe --compile  <包目录> [源码.cs]");
                Say("  Syrup.exe --export   <包目录> [目标.zip]");
                return 2;
            }

            string verb = args[0];
            string packDir = args[1];
            string extra = args.Length > 2 ? args[2] : null;
            string gameRoot = Community.GameRootFromLocation();

            if (string.Equals(verb, "--validate", StringComparison.OrdinalIgnoreCase))
                return Validate(packDir, gameRoot);
            if (string.Equals(verb, "--compile", StringComparison.OrdinalIgnoreCase))
                return Compile(packDir, extra, gameRoot);
            if (string.Equals(verb, "--export", StringComparison.OrdinalIgnoreCase))
                return Export(packDir, extra, gameRoot);

            Say("不认识的子命令：" + verb);
            return 2;
        }

        private static int Validate(string packDir, string gameRoot)
        {
            ModManifest m;
            string why;
            if (!ModManifest.TryLoad(packDir, out m, out why))
            {
                Say("清单读不了：" + why);
                return 1;
            }

            Say("清单读得动：" + m.Display() + " · " + MainForm.KindText(m.Kind) +
                " · 声明了 " + m.Targets.Count + " 项");

            string mods = string.IsNullOrEmpty(gameRoot) ? null : Community.ModsPath(gameRoot);
            List<string> issues = MainForm.DeepCheck(m, packDir, gameRoot, mods);
            if (issues.Count == 0)
            {
                Say("挑不出别的问题。");
                return 0;
            }

            for (int i = 0; i < issues.Count; i++) Say("  " + issues[i]);
            return 1;
        }

        private static int Compile(string packDir, string sourceArg, string gameRoot)
        {
            string source;
            if (!string.IsNullOrEmpty(sourceArg))
            {
                if (!File.Exists(sourceArg))
                {
                    Say("找不到源码：" + sourceArg);
                    return 2;
                }
                source = File.ReadAllText(sourceArg, Encoding.UTF8);
            }
            else
            {
                string auto = Path.Combine(packDir, "Plugin.cs");
                if (!File.Exists(auto))
                {
                    Say("包里没有 Plugin.cs，也没说源码在哪。用法：--compile <包目录> [源码.cs]");
                    return 2;
                }
                source = File.ReadAllText(auto, Encoding.UTF8);
            }

            string message;
            string outPath;
            bool ok = MainForm.CompileInto(source, packDir, gameRoot, out message, out outPath);
            Say(message);
            return ok ? 0 : 1;
        }

        private static int Export(string packDir, string targetArg, string gameRoot)
        {
            if (!Directory.Exists(packDir))
            {
                Say("找不到包目录：" + packDir);
                return 2;
            }

            // 导出的东西别人会直接解压进 mods\，所以先按同一个判据验一遍。
            // 界面上是「问一句」，这里是「说出来然后继续」—— 命令行的调用方在看着退出码。
            int verdict = 0;
            ModManifest m;
            string why;
            if (!ModManifest.TryLoad(packDir, out m, out why))
            {
                Say("清单读不了，导出的 zip 装上去也不会生效 —— " + why);
                verdict = 1;
            }
            else
            {
                string mods = string.IsNullOrEmpty(gameRoot) ? null : Community.ModsPath(gameRoot);
                List<string> issues = MainForm.DeepCheck(m, packDir, gameRoot, mods);
                for (int i = 0; i < issues.Count; i++) Say("  " + issues[i]);
                if (issues.Count > 0) verdict = 1;
            }

            string target = targetArg;
            if (string.IsNullOrEmpty(target))
            {
                string name = Path.GetFileName(packDir.TrimEnd(Path.DirectorySeparatorChar,
                                                              Path.AltDirectorySeparatorChar));
                target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                                      name + ".zip");
            }

            try
            {
                if (File.Exists(target)) File.Delete(target);
                System.IO.Compression.ZipFile.CreateFromDirectory(packDir, target,
                    System.IO.Compression.CompressionLevel.Optimal, false);
                Say("导出好了：" + target);
            }
            catch (Exception e)
            {
                Say("导出失败：" + e.Message);
                return 1;
            }

            return verdict;
        }

        private static void Say(string message)
        {
            try { Console.Out.WriteLine(message); }
            catch { }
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

        // 下面这一组是这一版新加的：包选择、文件页、以及四个页签本身。
        private readonly TabControl _tabs = new TabControl();
        private readonly ComboBox _packs = new ComboBox();
        private readonly ListView _files = new ListView();
        private readonly Button _importFile = new Button();
        private readonly Button _deleteFile = new Button();
        private readonly Button _openPack = new Button();

        private string _gameRoot;
        private string _modsPath;

        /// <summary>
        /// 当前正在编辑的包目录。空表示「还没选定」—— 那时候写下去会按清单里的 id 新建一个。
        /// </summary>
        private string _packDir;

        /// <summary>
        /// 正在重填下拉框。填的过程中会连续触发 SelectedIndexChanged，
        /// 而那些中间状态不是用户的选择 —— 不去管它的话，每填一次就会重读一次文件列表。
        /// </summary>
        private bool _fillingPacks;

        // 编译页。源码与清单是两个页签，所以源码另占一个控件 ——
        // 复用 _text 会让「切到编译页时清单没了」，那是不可接受的。
        private readonly TextBox _code = new TextBox();
        private readonly Button _compile = new Button();
        private readonly Label _compilerInfo = new Label();
        private readonly Label _compileResult = new Label();

        // 导出页。
        private readonly Label _exportInfo = new Label();
        private readonly Button _export = new Button();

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

            // 包选择行：这一行是四个页签共用的「现在在改哪个包」。
            // 没有它，文件页不知道列谁的、导出页不知道打谁的、编译页不知道该把 dll 放哪。
            Panel packBar = new Panel();
            packBar.Dock = DockStyle.Top;
            packBar.Height = 40;
            packBar.Padding = new Padding(12, 5, 12, 5);

            Label packLabel = new Label();
            packLabel.Text = "正在改的包：";
            packLabel.Dock = DockStyle.Left;
            packLabel.Width = 88;
            packLabel.TextAlign = ContentAlignment.MiddleLeft;

            _packs.Dock = DockStyle.Fill;
            _packs.DropDownStyle = ComboBoxStyle.DropDownList;
            _packs.SelectedIndexChanged += delegate { OnPackChanged(); };

            _openPack.Text = "打开文件夹";
            _openPack.Dock = DockStyle.Right;
            _openPack.Width = 110;
            _openPack.Click += delegate { OpenPackFolder(); };

            packBar.Controls.Add(_packs);
            packBar.Controls.Add(_openPack);
            packBar.Controls.Add(packLabel);

            _tabs.Dock = DockStyle.Fill;
            _tabs.Padding = new Point(14, 6);
            _tabs.TabPages.Add(BuildManifestPage());
            _tabs.TabPages.Add(BuildFilesPage());
            _tabs.TabPages.Add(BuildCompilePage());
            _tabs.TabPages.Add(BuildExportPage());

            Controls.Add(_tabs);
            Controls.Add(packBar);
            Controls.Add(_where);
        }

        /// <summary>
        /// 「清单」页：从模板起一个包、改、验证、写进去。
        ///
        /// 这些控件原来是直接挂在窗口上的，现在挂进一个页签。
        /// 布局代码一行没改 —— 因为 TabPage 本身也是一个容器，
        /// 里面同样用 Dock 排版，所以那套「先加 Right、最后加 Fill」的次序照用。
        /// </summary>
        private TabPage BuildManifestPage()
        {
            TabPage page = new TabPage("清单");
            page.Padding = new Padding(0);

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

            // Fill 最先加、最后布局；两个 Top 里后加的 bar 排在下面。
            page.Controls.Add(_text);
            page.Controls.Add(bottom);
            page.Controls.Add(bar);

            return page;
        }

        /// <summary>
        /// 「文件」页：这个包里到底装了什么，以及把素材与 dll 放进来。
        ///
        /// 只列包自己的内容，不列 mod.json —— 它有专门的页签，
        /// 混在文件列表里会让「这个包有几个素材」这件事变得难数。
        /// </summary>
        private TabPage BuildFilesPage()
        {
            TabPage page = new TabPage("文件");
            page.Padding = new Padding(0);

            _files.Dock = DockStyle.Fill;
            _files.View = View.Details;
            _files.FullRowSelect = true;
            _files.HideSelection = false;
            _files.MultiSelect = true;
            _files.Columns.Add("相对路径", 460);
            _files.Columns.Add("大小", 90);
            _files.Columns.Add("修改时间", 150);
            _files.Resize += delegate { FitFileColumns(); };

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 46;
            bottom.Padding = new Padding(14, 8, 14, 8);

            _importFile.Text = "加入文件…";
            _importFile.Dock = DockStyle.Right;
            _importFile.Width = 120;
            _importFile.Click += delegate { ImportFiles(); };

            _deleteFile.Text = "删除选中";
            _deleteFile.Dock = DockStyle.Right;
            _deleteFile.Width = 100;
            _deleteFile.Click += delegate { DeleteSelectedFiles(); };

            Label hint = new Label();
            hint.Text = "这个包里的东西。dll 放进来之后宿主会自己加载。";
            hint.Dock = DockStyle.Fill;
            hint.TextAlign = ContentAlignment.MiddleLeft;

            // 同样先加 Right；Fill 最后加。
            bottom.Controls.Add(_importFile);
            bottom.Controls.Add(_deleteFile);
            bottom.Controls.Add(hint);

            page.Controls.Add(_files);
            page.Controls.Add(bottom);
            return page;
        }

        /// <summary>把多出来的宽度给相对路径那一列 —— 它是这里唯一会长的一列。</summary>
        private void FitFileColumns()
        {
            if (_files.Columns.Count < 3) return;
            int rest = _files.ClientSize.Width - _files.Columns[1].Width - _files.Columns[2].Width - 4;
            if (rest < 160) rest = 160;
            _files.Columns[0].Width = rest;
        }

        /// <summary>
        /// 「编译」页：把 C# 源码编成 dll 放进当前包。
        ///
        /// 这台机器上有两种编译器，优先级是刻意的：
        ///   1) tools\syrup-net\csc.exe —— 部署器从 syrup-net.*.dat 解出来的 Roslyn，现代 C#
        ///   2) %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe —— 系统自带，只有 C# 5
        ///
        /// 第二种存在性不该被当成「能编译」的证明：它是 Roslyn 之前那一代，
        /// 作者写一句字符串插值就会看到一个 CS1056，而那个错看起来像是他写错了。
        /// 所以页面上直接写明现在用的是哪一个。
        /// </summary>
        private TabPage BuildCompilePage()
        {
            TabPage page = new TabPage("编译");
            page.Padding = new Padding(0);

            _compilerInfo.Dock = DockStyle.Top;
            _compilerInfo.Height = 46;
            _compilerInfo.Padding = new Padding(14, 8, 14, 0);
            _compilerInfo.TextAlign = ContentAlignment.TopLeft;

            _code.Dock = DockStyle.Fill;
            _code.Multiline = true;
            _code.AcceptsReturn = true;
            _code.AcceptsTab = true;
            _code.WordWrap = false;
            _code.ScrollBars = ScrollBars.Both;
            _code.Font = new Font("Consolas", 10f);
            _code.MaxLength = 0;
            _code.HideSelection = false;
            _code.Text = string.Join("\r\n", TemplateSource);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 52;
            bottom.Padding = new Padding(14, 8, 14, 8);

            _compile.Text = "编译成 dll";
            _compile.Dock = DockStyle.Right;
            _compile.Width = 130;
            _compile.Click += delegate { Compile(); };

            _compileResult.Dock = DockStyle.Fill;
            _compileResult.TextAlign = ContentAlignment.MiddleLeft;

            // 先加 Right；Fill 最后加。
            bottom.Controls.Add(_compile);
            bottom.Controls.Add(_compileResult);

            page.Controls.Add(_code);
            page.Controls.Add(bottom);
            page.Controls.Add(_compilerInfo);

            return page;
        }

        /// <summary>扩展 mod 的起手源码。作者改它，而不是从空文件开始写特性与补丁骨架。</summary>
        private static readonly string[] TemplateSource =
        {
            "using BepInEx;",
            "using HarmonyLib;",
            "",
            "namespace YourName.MyExtension",
            "{",
            "    [BepInPlugin(\"yourname.my-extension\", \"我的扩展\", \"0.1.0\")]",
            "    public class MyPlugin : BaseUnityPlugin",
            "    {",
            "        private void Awake()",
            "        {",
            "            Logger.LogInfo(\"loaded\");",
            "        }",
            "    }",
            "}"
        };

        /// <summary>
        /// 「导出」页：把当前包压成一个可以发给别人的 zip。
        ///
        /// 导出的是包目录里的全部内容，包括 mod.json —— 一个没有清单的 zip
        /// 到了别人机器上会被 Tonic 当成「没有清升的文件夹」，那等于没发。
        /// </summary>
        private TabPage BuildExportPage()
        {
            TabPage page = new TabPage("导出");
            page.Padding = new Padding(14, 12, 14, 12);

            _exportInfo.Dock = DockStyle.Top;
            _exportInfo.Height = 120;
            _exportInfo.TextAlign = ContentAlignment.TopLeft;
            _exportInfo.Text =
                "把当前这个包整体打成一个 zip，可以直接发给别人。" + Environment.NewLine +
                Environment.NewLine +
                "对方把 zip 拖进 Tonic 的窗口就装上了 —— 里面有 mod.json，" +
                "所以 Tonic 认得出它是什么。" + Environment.NewLine +
                Environment.NewLine +
                "zip 默认存到桌面（可以另选位置），不落进 mods\\ —— 那里只放解压开的包。" +
                Environment.NewLine +
                Environment.NewLine +
                "导出前会先拿磁盘上的那份 mod.json 验一遍，有问题会先问你。";

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = 46;

            _export.Text = "导出 zip…";
            _export.Dock = DockStyle.Left;
            _export.Width = 130;
            _export.Click += delegate { ExportZip(); };

            bar.Controls.Add(_export);

            // Fill 留白：这里只需要一个按钮与一段说明，不需要表格。
            Panel spacer = new Panel();
            spacer.Dock = DockStyle.Fill;

            page.Controls.Add(spacer);
            page.Controls.Add(bar);
            page.Controls.Add(_exportInfo);

            return page;
        }

        /// <summary>
        /// 找编译器。返回 null 表示这个游戏目录里两种都找不到。
        ///
        /// 内置那一份优先 —— 它给现代 C#；系统那一份只在没有内置时报出来，
        /// 而且是带着「只到 C# 5」这个事实一起报的。
        /// </summary>
        internal static string FindCompiler(string gameRoot, out bool usedSystem)
        {
            usedSystem = false;
            if (string.IsNullOrEmpty(gameRoot)) return null;

            string builtIn = Path.Combine(Community.ToolsPath(gameRoot), "syrup-net", "csc.exe");
            if (File.Exists(builtIn)) return builtIn;

            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(windir))
            {
                string system = Path.Combine(windir,
                    @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
                if (File.Exists(system))
                {
                    usedSystem = true;
                    return system;
                }
            }
            return null;
        }

        /// <summary>
        /// 收集编译所需的引用，全部取自玩家自己的游戏目录。
        ///
        /// 【一条容易踩空的约定】必须把 Managed\netstandard.dll 也带上。
        /// UnityEngine 与 BepInEx 的托管程序集是对着 .NET Standard 编的，
        /// 少了这个桥就会报「类型 System.Object 在未被引用的程序集 netstandard 里定义」——
        /// 那个错的字面意思和真正的原因差得很远。
        ///
        /// 【不能用 /nostdlib】用了会让 System.dll 与 System.Core.dll 各被引两份，
        /// 直接撞 CS1703 重复引用。补一个 netstandard 就够，基类库仍用编译器自己那套。
        /// </summary>
        internal static List<string> CollectReferences(string gameRoot, out List<string> missing)
        {
            List<string> refs = new List<string>();
            missing = new List<string>();
            if (string.IsNullOrEmpty(gameRoot))
            {
                missing.Add("游戏目录");
                return refs;
            }

            string core = Path.Combine(Community.ToolsPath(gameRoot), "..", "BepInEx", "core");
            string managed = FindManagedDir(gameRoot);

            string[] names =
            {
                "BepInEx.dll", "0Harmony.dll",
                "UnityEngine.dll", "UnityEngine.CoreModule.dll",
                "UnityEngine.IMGUIModule.dll", "UnityEngine.InputLegacyModule.dll",
                "UnityEngine.TextRenderingModule.dll", "UnityEngine.ImageConversionModule.dll",
                "UnityEngine.PhysicsModule.dll", "UnityEngine.UI.dll", "UnityEngine.UIModule.dll"
            };

            for (int i = 0; i < names.Length; i++)
            {
                string a = Path.Combine(core, names[i]);
                string b = Path.Combine(managed, names[i]);
                if (File.Exists(a)) refs.Add(a);
                else if (File.Exists(b)) refs.Add(b);
                else missing.Add(names[i]);
            }

            // 游戏自己的程序集：改游戏行为要用到。
            string game = Path.Combine(managed, "Assembly-CSharp.dll");
            if (File.Exists(game)) refs.Add(game); else missing.Add("Assembly-CSharp.dll");

            // 桥。少了它上面那些一个都编不过。
            string netstandard = Path.Combine(managed, "netstandard.dll");
            if (File.Exists(netstandard)) refs.Add(netstandard); else missing.Add("netstandard.dll");

            return refs;
        }

        /// <summary>
        /// 找游戏的数据目录。名字是「&lt;游戏名&gt;_Data」，跟着 build 走 —— 写死的话游戏换一个
        /// 版本就一个引用都找不到，而玩家看到的还是同一句「没有 BepInEx 与 Managed\」。
        ///
        /// 找到唯一一个带 Managed\ 的才用；零个或多个都回到写死那个路径（它多半不存在），
        /// 于是缺什么会被逐条报出来。多个候选时不猜，是因为猜错会编出一个引用了别人家
        /// 程序集的 dll，那种错要到游戏里才炸。
        /// </summary>
        private static string FindManagedDir(string gameRoot)
        {
            string exact = Path.Combine(gameRoot, "Four Nights at the Burger Shop_Data", "Managed");
            if (Directory.Exists(exact)) return exact;

            try
            {
                string[] dirs = Directory.GetDirectories(gameRoot, "*_Data", SearchOption.TopDirectoryOnly);
                string found = null;
                for (int i = 0; i < dirs.Length; i++)
                {
                    string candidate = Path.Combine(dirs[i], "Managed");
                    if (!Directory.Exists(candidate)) continue;
                    if (found != null) return exact;      // 不止一个，不猜
                    found = candidate;
                }
                if (found != null) return found;
            }
            catch { }

            return exact;
        }

        /// <summary>
        /// 编译。失败时的错误原样显示 —— csc 报的「行号: 列号: 代码」是作者唯一能用的线索，
        /// 在这里翻译一遍只会把它变得没法搜。
        /// </summary>
        private void Compile()
        {
            string message;
            string outPath;
            bool ok = CompileInto(_code.Text, _packDir, _gameRoot, out message, out outPath);

            _compileResult.ForeColor = ok ? Color.ForestGreen : Color.Firebrick;
            _compileResult.Text = message;
            if (ok) FillFiles();
        }

        /// <summary>
        /// 编译的核心。界面上按一下「编译成 dll」和脚本里跑 --compile 走的都是这一个方法 ——
        /// 两条路各写一份的话会给出不同的 dll，而作者只会看到「界面能编、命令行不能」。
        ///
        /// 失败时的错误原样带出 —— csc 报的「行号: 列号: 代码」是作者唯一能用的线索，
        /// 在这里翻译一遍只会把它变得没法搜。
        /// </summary>
        internal static bool CompileInto(string code, string packDir, string gameRoot,
                                         out string message, out string outPath)
        {
            message = null;
            outPath = null;

            if (string.IsNullOrEmpty(packDir) || !Directory.Exists(packDir))
            {
                message = "先选一个包 —— 编出来的 dll 要有个地方放。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                message = "源码是空的。";
                return false;
            }

            bool usedSystem;
            string csc = FindCompiler(gameRoot, out usedSystem);
            if (csc == null)
            {
                message = "找不到编译器。内置那一份在 tools\\syrup-net\\ 里，跑一次部署器就会解出来。";
                return false;
            }

            List<string> missing;
            List<string> refs = CollectReferences(gameRoot, out missing);
            if (refs.Count == 0)
            {
                message = "找不到引用程序集 —— 这个游戏目录里没有 BepInEx 与 Managed\\。";
                return false;
            }

            // 这四个缺了必然编不过，而且缺了以后的报错（CS0012 之类）字面意思离真正的原因很远。
            // 其余的模块缺失只提示：不同 Unity 版本导出的模块不一样，少一个未必用得上。
            string[] required = { "BepInEx.dll", "0Harmony.dll", "Assembly-CSharp.dll", "netstandard.dll" };
            List<string> fatal = new List<string>();
            for (int i = 0; i < required.Length; i++)
            {
                if (missing.Contains(required[i])) fatal.Add(required[i]);
            }
            if (fatal.Count > 0)
            {
                message = "缺这些引用，编不过：" + string.Join("、", fatal.ToArray()) +
                          Environment.NewLine +
                          "  它们在游戏目录的 *_Data\\Managed\\ 与 tools\\BepInEx\\core\\ 里；" +
                          "先跑一次安装器或部署器把它们装回来。";
                return false;
            }

            // 文件名从清单里取 id 的最后一段，于是产物名字与包对得上。
            string stem = "plugin";
            try
            {
                ModManifest named;
                string why;
                string manifestPath = Path.Combine(packDir, ModManifest.ManifestName);
                if (File.Exists(manifestPath))
                {
                    string text = File.ReadAllText(manifestPath, Encoding.UTF8);
                    string temp = Path.GetTempPath() + "syrup-name-" + Guid.NewGuid().ToString("N");
                    Directory.CreateDirectory(temp);
                    try
                    {
                        File.WriteAllText(Path.Combine(temp, ModManifest.ManifestName), text,
                            new UTF8Encoding(false));
                        if (ModManifest.TryLoad(temp, out named, out why) && !string.IsNullOrEmpty(named.Id))
                        {
                            int dot = named.Id.LastIndexOf('.');
                            stem = dot >= 0 && dot < named.Id.Length - 1 ? named.Id.Substring(dot + 1) : named.Id;
                        }
                    }
                    finally { try { Directory.Delete(temp, true); } catch { } }
                }
            }
            catch { }

            string target = Path.Combine(packDir, stem + ".dll");

            StringBuilder args = new StringBuilder();
            args.Append("/nologo /target:library /optimize+ ");
            // 只有内置那一份认得 /langversion。系统那一份是 Roslyn 之前的一代，
            // 给它这个参数会直接报 CS1617，而那个错看起来像作者写错了版本号。
            if (!usedSystem) args.Append("/langversion:latest ");
            args.Append("/out:\"").Append(target).Append("\" ");
            for (int i = 0; i < refs.Count; i++)
                args.Append("/r:\"").Append(refs[i]).Append("\" ");

            // 源码落到临时文件：csc 要的是文件而不是标准输入。
            string source = Path.GetTempPath() + "syrup-src-" + Guid.NewGuid().ToString("N") + ".cs";
            try
            {
                File.WriteAllText(source, code, new UTF8Encoding(true));   // 带 BOM，中文注释不会乱
                args.Append("\"").Append(source).Append("\"");

                ProcessStartInfo info = new ProcessStartInfo(csc, args.ToString());
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;

                string output;
                int exit;
                using (Process p = Process.Start(info))
                {
                    output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(60000);
                    exit = p.HasExited ? p.ExitCode : -1;
                }

                if (exit == 0 && File.Exists(target))
                {
                    message = "编好了：" + Path.GetFileName(target) +
                        "（" + (usedSystem ? "系统 csc，C# 5" : "内置 Roslyn") + "）";
                    outPath = target;
                    return true;
                }

                message = "没编过：" + FirstLines(output, 3);
                return false;
            }
            catch (Exception e)
            {
                message = "编译器起不来：" + e.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(source)) File.Delete(source); } catch { }
            }
        }

        /// <summary>取前几行，够看清第一个错在哪就停 —— 一整屏输出挤在一行标签上读不了。</summary>
        private static string FirstLines(string text, int count)
        {
            if (string.IsNullOrEmpty(text)) return "（编译器没有输出）";

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            StringBuilder sb = new StringBuilder();
            int taken = 0;
            for (int i = 0; i < lines.Length && taken < count; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (taken > 0) sb.Append(" / ");
                sb.Append(line);
                taken++;
            }
            return sb.ToString();
        }

        /// <summary>
        /// 把当前包压成 zip，默认存到桌面（不存 mods\）。
        ///
        /// 【为什么不放进 mods\】放进 mods\ 的东西会被修改器当成一个包去读，
        /// 而一个 zip 不是包 —— 它会出现在「没有被读的文件夹」里，让玩家以为自己的 mods 坏了。
        /// </summary>
        private void ExportZip()
        {
            if (string.IsNullOrEmpty(_packDir) || !Directory.Exists(_packDir))
            {
                _exportInfo.ForeColor = Color.Firebrick;
                _exportInfo.Text = "先选一个包。";
                return;
            }

            // 导出也是交付：别人拿到这个 zip 会直接解压进 mods\。
            // 所以先拿磁盘上的清单验一遍 —— 编辑器里可能还躺着没写下去的改动，那不是要导出的东西。
            ModManifest onDisk;
            string readError;
            if (!ModManifest.TryLoad(_packDir, out onDisk, out readError))
            {
                if (!Confirm("这个包的清单读不了，导出的 zip 装上去也不会生效。仍然导出吗？" +
                             Environment.NewLine + Environment.NewLine + readError)) return;
            }
            else
            {
                List<string> issues = DeepCheck(onDisk, _packDir, _gameRoot, _modsPath);
                if (issues.Count > 0)
                {
                    string text = string.Join(Environment.NewLine, issues.ToArray());
                    if (!Confirm("这个包还有 " + issues.Count + " 个问题，别人装上去可能不生效：" +
                                 Environment.NewLine + Environment.NewLine +
                                 FirstLines(text, 4) + Environment.NewLine + Environment.NewLine +
                                 "仍然导出吗？")) return;
                }
            }

            string name = Path.GetFileName(_packDir);
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "导出 " + name;
                dialog.Filter = "zip 包|*.zip";
                dialog.FileName = name + ".zip";
                // 默认存桌面，不存 mods\ —— 上面那段注释说的就是这个：
                // 一个 zip 落在 mods\ 里，Tonic 会把它归进「不是包的东西」，让玩家以为自己的 mods 坏了。
                dialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    if (File.Exists(dialog.FileName)) File.Delete(dialog.FileName);
                    System.IO.Compression.ZipFile.CreateFromDirectory(
                        _packDir, dialog.FileName,
                        System.IO.Compression.CompressionLevel.Optimal, false);

                    _exportInfo.ForeColor = Color.ForestGreen;
                    _exportInfo.Text = "导出好了：" + dialog.FileName;
                }
                catch (Exception e)
                {
                    _exportInfo.ForeColor = Color.Firebrick;
                    _exportInfo.Text = "导出失败：" + e.Message;
                }
            }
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
                _modsPath = null;
                _packDir = null;
                _packs.Items.Clear();
                _files.Items.Clear();
                return;
            }

            _modsPath = Community.ModsPath(_gameRoot);
            _where.ForeColor = SystemColors.ControlText;
            _where.Text = "游戏目录：" + _gameRoot + Environment.NewLine +
                          "包在：" + _modsPath;
            _write.Enabled = true;

            FillPacks();
            UpdateCompilerInfo();
        }

        /// <summary>
        /// 把「现在用的是哪个编译器」写在编译页顶上。
        ///
        /// 这一句不是装饰：两种编译器的语法支持差着一个数量级，
        /// 作者不看到这一行，就会拿 C# 7 的写法去喂只懂 C# 5 的那一份，
        /// 然后看到一堆「这行有什么问题」的错。
        /// </summary>
        private void UpdateCompilerInfo()
        {
            bool usedSystem;
            string csc = FindCompiler(_gameRoot, out usedSystem);

            if (csc == null)
            {
                _compilerInfo.ForeColor = Color.Firebrick;
                _compilerInfo.Text =
                    "找不到编译器。" + Environment.NewLine +
                    "内置那一份在 tools\\syrup-net\\ 里 —— 跑一次部署器就会解出来。";
                _compile.Enabled = false;
                return;
            }

            _compile.Enabled = true;
            _compilerInfo.ForeColor = usedSystem ? Color.DarkOrange : SystemColors.ControlText;
            _compilerInfo.Text = usedSystem
                ? "编译器：系统自带那一份（" + Path.GetFileName(csc) + "）—— 它只到 C# 5，" +
                  "没有字符串插值、?.、nameof。" + Environment.NewLine +
                  "  内置的 Roslyn 在 tools\\syrup-net\\ 里，跑一次部署器就有。"
                : "编译器：内置 Roslyn（tools\\syrup-net\\csc.exe），现代 C#。" + Environment.NewLine +
                  "  引用取自这个游戏目录的 BepInEx\\core\\ 与 Managed\\。";
        }

        /// <summary>
        /// 把 mods\ 里现有的包填进下拉框。第一项是「新建」—— 作者不必先手动建目录，
        /// 写下去的时候按清单里的 id 新建一个。
        ///
        /// 重填之前记住当前选中的是哪个：写完一个包会触发重填，
        /// 而那时选择不该跳回「新建」，否则连着改两个包时，第二次会写错地方。
        /// </summary>
        private void FillPacks()
        {
            if (string.IsNullOrEmpty(_modsPath)) return;

            string keep = _packDir;

            _fillingPacks = true;
            try
            {
                _packs.Items.Clear();
                _packs.Items.Add("（新建一个包）");

                string[] dirs;
                try { dirs = Directory.GetDirectories(_modsPath); }
                catch { dirs = new string[0]; }

                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < dirs.Length; i++)
                {
                    // 只列真的有清单的目录 —— 和 Tonic 用同一条判据。
                    if (File.Exists(Path.Combine(dirs[i], ModManifest.ManifestName)))
                        _packs.Items.Add(new PackEntry(dirs[i]));
                }

                int index = 0;
                if (!string.IsNullOrEmpty(keep))
                {
                    for (int i = 1; i < _packs.Items.Count; i++)
                    {
                        PackEntry e = _packs.Items[i] as PackEntry;
                        if (e != null && string.Equals(e.Dir, keep, StringComparison.OrdinalIgnoreCase))
                        {
                            index = i;
                            break;
                        }
                    }
                }
                _packs.SelectedIndex = index;
            }
            finally
            {
                _fillingPacks = false;
            }

            _packDir = SelectedPackDir();
            LoadPackIntoEditor();
            FillFiles();
        }

        /// <summary>下拉项显示的是包目录名，值是这个目录的完整路径。</summary>
        private sealed class PackEntry
        {
            internal readonly string Dir;

            internal PackEntry(string dir)
            {
                Dir = dir;
            }

            public override string ToString()
            {
                return Path.GetFileName(Dir);
            }
        }

        private string SelectedPackDir()
        {
            PackEntry e = _packs.SelectedItem as PackEntry;
            return e == null ? null : e.Dir;
        }

        private void OnPackChanged()
        {
            if (_fillingPacks) return;

            _packDir = SelectedPackDir();
            LoadPackIntoEditor();
            FillFiles();
        }

        /// <summary>
        /// 把选中那个包的清单读进编辑器。选「新建」时不清空 ——
        /// 作者刚写的半份清单不该因为点了一下下拉框就没了。
        /// </summary>
        private void LoadPackIntoEditor()
        {
            if (string.IsNullOrEmpty(_packDir)) return;

            string path = Path.Combine(_packDir, ModManifest.ManifestName);
            try
            {
                _text.Text = File.ReadAllText(path, Encoding.UTF8);
                _text.SelectionStart = 0;
                _text.SelectionLength = 0;
                Say("已载入：" + Path.GetFileName(_packDir), SystemColors.ControlText);
            }
            catch (Exception e)
            {
                Say("读不了这个包的清单：" + e.Message, Color.Firebrick);
            }
        }

        private void OpenPackFolder()
        {
            if (string.IsNullOrEmpty(_packDir) || !Directory.Exists(_packDir))
            {
                Say("还没有选中一个已有的包。", Color.DarkOrange);
                return;
            }

            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + _packDir + "\""); }
            catch (Exception e) { Say("打不开文件夹：" + e.Message, Color.Firebrick); }
        }

        /// <summary>
        /// 刷新文件列表。清单本身不列 —— 它有专门的页签，
        /// 混在文件里会让「这个包带了几个素材」这件事数不清。
        /// </summary>
        private void FillFiles()
        {
            _files.BeginUpdate();
            try
            {
                _files.Items.Clear();

                bool usable = !string.IsNullOrEmpty(_packDir) && Directory.Exists(_packDir);
                _importFile.Enabled = usable;
                _deleteFile.Enabled = false;

                if (!usable)
                {
                    _openPack.Enabled = false;
                    return;
                }

                _openPack.Enabled = true;

                string[] files;
                try
                {
                    files = Directory.GetFiles(_packDir, "*", SearchOption.AllDirectories);
                }
                catch (Exception e)
                {
                    Say("列不出文件：" + e.Message, Color.Firebrick);
                    return;
                }

                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    string rel = files[i].Substring(_packDir.Length)
                        .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(rel, ModManifest.ManifestName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    FileInfo info = new FileInfo(files[i]);
                    ListViewItem row = new ListViewItem(rel);
                    row.SubItems.Add(FormatSize(info.Length));
                    row.SubItems.Add(info.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    row.Tag = files[i];
                    _files.Items.Add(row);
                }

                _deleteFile.Enabled = _files.SelectedItems.Count > 0;
            }
            finally
            {
                _files.EndUpdate();
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }

        /// <summary>把外面选中的文件拷进当前包。子目录按选中文件的原名放在包根下。</summary>
        private void ImportFiles()
        {
            if (string.IsNullOrEmpty(_packDir) || !Directory.Exists(_packDir))
            {
                Say("先选一个包 —— 或者先在「清单」页写一份、写下去把包建起来。", Color.DarkOrange);
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "放进 " + Path.GetFileName(_packDir) + " 的文件";
                dialog.Multiselect = true;
                dialog.CheckFileExists = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                int copied = 0;
                List<string> failed = new List<string>();
                for (int i = 0; i < dialog.FileNames.Length; i++)
                {
                    try
                    {
                        string name = Path.GetFileName(dialog.FileNames[i]);
                        File.Copy(dialog.FileNames[i], Path.Combine(_packDir, name), true);
                        copied++;
                    }
                    catch (Exception e)
                    {
                        failed.Add(Path.GetFileName(dialog.FileNames[i]) + "：" + e.Message);
                    }
                }

                FillFiles();
                if (failed.Count == 0)
                {
                    Say("放进来 " + copied + " 个文件。", Color.ForestGreen);
                }
                else
                {
                    Say(copied + " 个放好了，" + failed.Count + " 个没成：" + failed[0], Color.Firebrick);
                }
            }
        }

        /// <summary>
        /// 删掉选中的文件。问一次在开头，把要删的文件名列出来 ——
        /// 只说「删掉 3 个文件」的话，删错一个也看不出来。
        /// </summary>
        private void DeleteSelectedFiles()
        {
            if (_files.SelectedItems.Count == 0) return;

            StringBuilder names = new StringBuilder();
            for (int i = 0; i < _files.SelectedItems.Count; i++)
            {
                if (i > 0) names.AppendLine();
                names.Append("  ").Append(_files.SelectedItems[i].Text);
            }

            DialogResult answer = MessageBox.Show(
                this,
                "要从这个包里删掉这些文件吗？" + Environment.NewLine + Environment.NewLine +
                names.ToString() + Environment.NewLine + Environment.NewLine +
                "删掉的文件不进回收站。",
                "删除文件",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK) return;

            int deleted = 0;
            List<string> failed = new List<string>();
            for (int i = 0; i < _files.SelectedItems.Count; i++)
            {
                string path = _files.SelectedItems[i].Tag as string;
                if (string.IsNullOrEmpty(path)) continue;
                try { File.Delete(path); deleted++; }
                catch (Exception e) { failed.Add(Path.GetFileName(path) + "：" + e.Message); }
            }

            FillFiles();
            if (failed.Count == 0) Say("删掉 " + deleted + " 个文件。", Color.ForestGreen);
            else Say(deleted + " 个删了，" + failed.Count + " 个没成：" + failed[0], Color.Firebrick);
        }

        private void UseTemplate(string[] lines, bool announce)
        {
            _text.Text = string.Join("\r\n", lines);
            _text.SelectionStart = 0;
            _text.SelectionLength = 0;

            if (announce)
                Say("模板已填入。把 yourname 改成你自己的，再点「验证」。", SystemColors.ControlText);
        }

        /// <summary>
        /// 问一句要不要继续。默认按钮是「取消」—— 这些提示都出现在不可逆的动作前面。
        /// </summary>
        private bool Confirm(string message)
        {
            return MessageBox.Show(this, message, "Syrup",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.OK;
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

            List<string> deep = DeepCheck(m, _packDir, _gameRoot, _modsPath);
            if (deep.Count == 0)
            {
                Say("读得动，也挑不出别的问题：" + m.Display() + " · " + KindText(m.Kind) +
                    " · 声明了 " + m.Targets.Count + " 项", Color.ForestGreen);
                return;
            }

            Say("清单读得动，但还有 " + deep.Count + " 处要处理：" + deep[0], Color.DarkOrange);
            MessageBox.Show(this, string.Join(Environment.NewLine + Environment.NewLine, deep.ToArray()),
                "验证", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// 比「清单读得动」更深一层的检查。三件事，每一件都有具体后果：
        ///
        ///   1) requires 里写了的包在不在 mods\ 里 —— 少了它，这个包装上也起不来
        ///   2) 扩展包（kind=extension）里有没有 dll —— 没有 dll 的扩展包什么也不做
        ///   3) 资源包与预设包里除了清单还有没有别的东西 —— 只有清单等于什么也没改
        ///
        /// 【它查不到什么，也要说清】targets 里的 asset:a/b 是逻辑名，不是包内路径，
        /// 所以「声明的那个 target 到底对应哪个文件」这件事在清单里没有答案。
        /// 想查也查不了，与其编一个看起来像检查的检查，不如不查。
        ///
        /// 还没选包时（2)(3) 跳过 —— 那时候包目录都不存在，没有文件可数。
        /// </summary>
        internal static List<string> DeepCheck(ModManifest m, string packDir, string gameRoot, string modsPath)
        {
            List<string> issues = new List<string>();
            if (m == null) return issues;

            // 1. 依赖的包在不在
            if (m.Requires.Count > 0 && !string.IsNullOrEmpty(modsPath) && Directory.Exists(modsPath))
            {
                List<string> problems;
                List<ModManifest> present = Community.ReadAll(gameRoot, out problems);

                // 判据只有一份：Tonic 显示缺依赖、插件将来要拦加载，走的都是
                // ModManifest.FindMissingRequires。在这里再抄一遍循环，两处迟早会分叉 ——
                // 这里原先那份就只认包 id，不认识 provides。
                //
                // 正在编辑的这份清单也放进去：它可能还没写进 mods\，而作者要问的正是
                // 「这样写下去，依赖满不满足」。
                bool known = false;
                for (int i = 0; i < present.Count; i++)
                {
                    if (string.Equals(present[i].Id, m.Id, StringComparison.OrdinalIgnoreCase)) { known = true; break; }
                }
                if (!known) present.Add(m);

                List<ModMissing> missing = ModManifest.FindMissingRequires(present);
                for (int i = 0; i < missing.Count; i++)
                {
                    if (!string.Equals(missing[i].OwnerId, m.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    issues.Add("requires 里写着的包不在 mods\\ 里，也没有哪个启用着的包在 provides 里写出它：" +
                               missing[i].MissingId);
                }
            }

            // 后面两条要有包目录才能查。
            if (string.IsNullOrEmpty(packDir) || !Directory.Exists(packDir)) return issues;

            string[] files;
            try { files = Directory.GetFiles(packDir, "*", SearchOption.AllDirectories); }
            catch { return issues; }

            int dlls = 0;
            int others = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (string.Equals(name, ModManifest.ManifestName, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(Path.GetExtension(name), ".dll", StringComparison.OrdinalIgnoreCase)) dlls++;
                else others++;
            }

            // 2. 扩展包必须有 dll
            if (m.Kind == ModKind.Extension && dlls == 0)
            {
                issues.Add("这是个扩展包，可包里一个 .dll 都没有 —— 宿主会加载它，然后什么也发生不了。" +
                           Environment.NewLine +
                           "  「编译」页可以现编一个放进来。");
            }

            // 3. 资源包与预设包不能只有清单
            if ((m.Kind == ModKind.Asset || m.Kind == ModKind.Preset) && others == 0)
            {
                issues.Add(m.Kind == ModKind.Asset
                    ? "这是个资源包，可包里除了清单没有别的东西 —— 它声明要换的素材还不在这里。"
                    : "这是个预设包，可包里除了清单没有别的东西 —— 预设值本身还没放进来。");
            }

            return issues;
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

            // 写到哪：选了已有的包就写回那个目录；没选就按清单里的 id 新建一个。
            //
            // 目录名与 id 不强制一致 —— 作者把 id 改掉、目录还叫原来的名字，
            // 这是正常用法（改 id 意味着变成一个不同的包，但不必因此搬家）。
            // 所以「选了一个包」这个动作优先于「按 id 算路径」，否则改 id 会写出第二个包。
            bool isNew = string.IsNullOrEmpty(_packDir);
            string target = isNew ? Path.Combine(mods, m.Id) : _packDir;

            if (!isNew && Directory.Exists(target))
            {
                DialogResult answer = MessageBox.Show(
                    this,
                    "要覆盖 " + Path.GetFileName(target) + " 的 " + ModManifest.ManifestName + " 吗？" +
                    Environment.NewLine + Environment.NewLine +
                    "包里的其他文件不动。",
                    "Syrup",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.OK) return;
            }
            else if (isNew && Directory.Exists(target))
            {
                Say("mods\\ 里已经有叫 " + m.Id + " 的文件夹了 —— 从上拉框里选它，或者换一个 id。",
                    Color.Firebrick);
                return;
            }

            try
            {
                Directory.CreateDirectory(target);
                File.WriteAllText(
                    Path.Combine(target, ModManifest.ManifestName),
                    _text.Text,
                    new UTF8Encoding(false));

                _packDir = target;
                FillPacks();                 // 新建时下拉框里得出现这一项，否则接着改文件改不到它
                SelectPack(target);
                Say((isNew ? "建好了：" : "写好了：") + target, Color.ForestGreen);
            }
            catch (Exception e)
            {
                Say("写不进去：" + e.Message, Color.Firebrick);
            }
        }

        /// <summary>按目录选中下拉框里那一项，不触发一次多余的重读。</summary>
        private void SelectPack(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;

            for (int i = 0; i < _packs.Items.Count; i++)
            {
                PackEntry e = _packs.Items[i] as PackEntry;
                if (e != null && string.Equals(e.Dir, dir, StringComparison.OrdinalIgnoreCase))
                {
                    _fillingPacks = true;
                    try { _packs.SelectedIndex = i; }
                    finally { _fillingPacks = false; }
                    _packDir = dir;
                    FillFiles();
                    return;
                }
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

        internal static string KindText(ModKind kind)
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
