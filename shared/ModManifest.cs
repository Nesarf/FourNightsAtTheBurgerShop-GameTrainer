using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace BurgerShopLocale
{
    /// <summary>
    /// mod.json 里 kind 的三种取值。决定这个包交给谁处理。
    /// </summary>
    internal enum ModKind
    {
        /// <summary>资源替换。</summary>
        Asset,
        /// <summary>dll 加载，走 IBurgerShopExtension。</summary>
        Extension,
        /// <summary>配置合并。</summary>
        Preset
    }

    /// <summary>
    /// 一个 mod 包声明了什么。对应 mods/&lt;目录&gt;/mod.json。
    ///
    /// 【为什么这份代码在 shared\ 而不是 plugin\】
    /// design/mod.schema.json 第一行就写着：修改器读 mods\，Tonic 读它，Syrup 写它。
    /// 三方对同一份格式的认知必须一致，所以定义只能有一份源码 —— 两个程序集引用同一个文件，
    /// 而不是各写一遍再靠人眼对齐。各写一遍的结果是：先改的那边能跑，后改的那边安静地读错。
    ///
    /// 【为什么自己写 JSON 读取】
    /// 插件是 net472 + Unity，加不了 nuget 包；UnityEngine.JsonUtility 只适合它自己序列化出来的形状，
    /// 对「字段名是保留字」「类型要看 const」「缺字段要报错」这些都不好用。
    /// 这里要读的 JSON 结构固定且简单，一个三百行的读取器比引一个依赖更稳，
    /// 而且 Tonic 与 Syrup 能把同一份搬过去用。
    ///
    /// 【schema 版本怎么处理】
    /// 读的人见到比自己认识的大就拒绝加载，不猜、不降级、不忽略多余字段。
    /// 一个包写着 schema 2 而本程序只懂 1，说明它用了本程序不知道的语义；
    /// 勉强读进来就是把「读不懂」变成「读错了」，而读错了不报错。
    /// </summary>
    internal sealed class ModManifest
    {
        /// <summary>本程序认识的 schema 版本。加字段不算破坏性改动，改整数才算。</summary>
        internal const int SupportedSchema = 1;

        /// <summary>清单文件名。固定写在包目录下。</summary>
        internal const string ManifestName = "mod.json";

        /// <summary>id 规则与 IBurgerShopExtension.Id 同一套：作者.名字，全小写。</summary>
        private static readonly Regex IdPattern =
            new Regex(@"^[a-z0-9]+(\.[a-z0-9][a-z0-9-]*)+$", RegexOptions.CultureInvariant);

        /// <summary>语义化版本，只认三段数字。宿主不解析，只显示与比较是否相同。</summary>
        private static readonly Regex VersionPattern =
            new Regex(@"^[0-9]+\.[0-9]+\.[0-9]+$", RegexOptions.CultureInvariant);

        /// <summary>targets 每一项的形状：类型:名字。</summary>
        private static readonly Regex TargetPattern =
            new Regex(@"^(asset|patch|config):.+$", RegexOptions.CultureInvariant);

        internal int Schema;
        internal string Id;
        internal string Name;
        internal string Version;
        internal ModKind Kind;
        internal string Author;
        internal string Description;

        /// <summary>
        /// 它改了什么，写成 类型:名字。冲突检测的唯一依据 —— 两个包的 targets 有交集就是冲突。
        /// extension 类型不由作者手写，由宿主在加载后探测填入：手写等于让作者撒谎。
        /// </summary>
        internal readonly List<string> Targets = new List<string>();

        /// <summary>依赖的包 id。第一版不强制，留字段是为了以后加依赖不算破坏性改动。</summary>
        internal readonly List<string> Requires = new List<string>();

        /// <summary>提供给别的包的东西。同样先留着。</summary>
        internal readonly List<string> Provides = new List<string>();

        /// <summary>mod.json 所在目录的绝对路径。由加载方填，不从 JSON 读。</summary>
        internal string Directory;

        /// <summary>
        /// 从某个目录读清单。
        ///
        /// 失败时 error 写一句能直接给人看的话 —— 调用方多半是往日志里写，
        /// 而「读不了」三个字对玩家没有任何用处，得说清是缺文件、JSON 坏了、还是 schema 不认识。
        /// </summary>
        internal static bool TryLoad(string modDirectory, out ModManifest manifest, out string error)
        {
            manifest = null;
            error = null;

            if (string.IsNullOrEmpty(modDirectory))
            {
                error = "目录为空";
                return false;
            }

            string path = Path.Combine(modDirectory, ManifestName);
            if (!File.Exists(path))
            {
                error = "没有 " + ManifestName;
                return false;
            }

            string text;
            try { text = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception e)
            {
                error = "读不了 " + ManifestName + "：" + e.GetType().Name;
                return false;
            }

            JsonValue root;
            try { root = JsonValue.Parse(text); }
            catch (Exception e)
            {
                error = ManifestName + " 不是合法 JSON：" + e.Message;
                return false;
            }

            if (root == null || root.Kind != JsonKind.Object)
            {
                error = ManifestName + " 的顶层不是对象";
                return false;
            }

            ModManifest m = new ModManifest();
            m.Directory = modDirectory;

            // schema 第一个看 —— 版本不认识时，后面所有字段的含义都不可信。
            JsonValue schemaNode = root["schema"];
            if (schemaNode == null || schemaNode.Kind != JsonKind.Number)
            {
                error = "缺少 schema，或它不是数字";
                return false;
            }
            int schema = (int)schemaNode.Number;
            if (schema != SupportedSchema)
            {
                error = "schema " + schema + " 不认识（本程序只懂 " + SupportedSchema +
                        "），拒绝加载以免读错";
                return false;
            }
            m.Schema = schema;

            m.Id = root.String("id");
            if (string.IsNullOrEmpty(m.Id))
            {
                error = "缺少 id";
                return false;
            }
            if (!IdPattern.IsMatch(m.Id))
            {
                error = "id 「" + m.Id + "」不合规则，要形如 作者.名字 且全小写";
                return false;
            }

            m.Name = root.String("name");
            if (string.IsNullOrEmpty(m.Name))
            {
                error = "缺少 name";
                return false;
            }

            m.Version = root.String("version");
            if (string.IsNullOrEmpty(m.Version))
            {
                error = "缺少 version";
                return false;
            }
            if (!VersionPattern.IsMatch(m.Version))
            {
                error = "version 「" + m.Version + "」不是三段数字";
                return false;
            }

            string kind = root.String("kind");
            if (string.IsNullOrEmpty(kind))
            {
                error = "缺少 kind";
                return false;
            }
            switch (kind)
            {
                case "asset": m.Kind = ModKind.Asset; break;
                case "extension": m.Kind = ModKind.Extension; break;
                case "preset": m.Kind = ModKind.Preset; break;
                default:
                    error = "kind 「" + kind + "」不是 asset / extension / preset";
                    return false;
            }

            m.Author = root.String("author");
            m.Description = root.String("description");

            if (!ReadStringArray(root, "targets", m.Targets, out error)) return false;
            if (!ReadStringArray(root, "requires", m.Requires, out error)) return false;
            if (!ReadStringArray(root, "provides", m.Provides, out error)) return false;

            // targets 的形状要核对，因为它是冲突检测的唯一依据：
            // 写错一个前缀，这个包就会在所有冲突列表里消失，而且不会报错。
            for (int i = 0; i < m.Targets.Count; i++)
            {
                if (!TargetPattern.IsMatch(m.Targets[i]))
                {
                    error = "targets[" + i + "] 「" + m.Targets[i] + "」要写成 asset: / patch: / config: 开头";
                    return false;
                }
            }

            manifest = m;
            return true;
        }

        private static bool ReadStringArray(JsonValue root, string key, List<string> into, out string error)
        {
            error = null;
            JsonValue node = root[key];
            if (node == null) return true;              // 可选字段，缺了就是空
            if (node.Kind != JsonKind.Array)
            {
                error = key + " 不是数组";
                return false;
            }
            for (int i = 0; i < node.Items.Count; i++)
            {
                JsonValue item = node.Items[i];
                if (item.Kind != JsonKind.String)
                {
                    error = key + "[" + i + "] 不是字符串";
                    return false;
                }
                into.Add(item.Text);
            }
            return true;
        }

        /// <summary>
        /// 扫一个 mods\ 目录，读出所有能读的清单。
        ///
        /// 只往下走一层：mods\&lt;包名&gt;\mod.json。不递归 —— 包内可以有任意深的子目录放素材，
        /// 递归会把包里的素材目录当成包再读一遍，于是同一个 mod 出现两次。
        /// 没有 mod.json 的目录不算包，跳过且不报错：玩家往里放别的东西是合理的。
        /// </summary>
        internal static List<ModManifest> ScanDirectory(string modsRoot, out List<string> problems)
        {
            List<ModManifest> found = new List<ModManifest>();
            problems = new List<string>();

            if (string.IsNullOrEmpty(modsRoot) || !System.IO.Directory.Exists(modsRoot)) return found;

            string[] dirs;
            try { dirs = System.IO.Directory.GetDirectories(modsRoot); }
            catch (Exception e)
            {
                problems.Add("扫不了 mods\\：" + e.GetType().Name);
                return found;
            }

            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dirs.Length; i++)
            {
                ModManifest m;
                string error;
                if (TryLoad(dirs[i], out m, out error)) found.Add(m);
                else if (File.Exists(Path.Combine(dirs[i], ManifestName))) problems.Add(Path.GetFileName(dirs[i]) + "：" + error);
                // 没有 mod.json 的目录静默跳过 —— 那是玩家自己放别的东西的地方。
            }
            return found;
        }

        /// <summary>
        /// 算冲突：两个包的 targets 有交集就算一条。
        ///
        /// 同一个包重复声明同一个 target 不算冲突（那是它自己的事），
        /// 所以这里只比不同 id 之间。
        /// </summary>
        internal static List<ModConflict> FindConflicts(IList<ModManifest> mods)
        {
            List<ModConflict> conflicts = new List<ModConflict>();
            if (mods == null || mods.Count < 2) return conflicts;

            Dictionary<string, string> owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mods.Count; i++)
            {
                ModManifest m = mods[i];
                for (int t = 0; t < m.Targets.Count; t++)
                {
                    string target = m.Targets[t];
                    string first;
                    if (owner.TryGetValue(target, out first))
                    {
                        if (!string.Equals(first, m.Id, StringComparison.Ordinal))
                            conflicts.Add(new ModConflict(target, first, m.Id));
                    }
                    else
                    {
                        owner[target] = m.Id;
                    }
                }
            }
            return conflicts;
        }

        /// <summary>给人看的摘要：名字 版本（id）。</summary>
        internal string Display()
        {
            return Name + " " + Version + "（" + Id + "）";
        }
    }

    /// <summary>一条冲突：某个 target 被两个包同时声明。</summary>
    internal sealed class ModConflict
    {
        internal readonly string Target;
        internal readonly string FirstId;
        internal readonly string SecondId;

        internal ModConflict(string target, string firstId, string secondId)
        {
            Target = target;
            FirstId = firstId;
            SecondId = secondId;
        }

        public override string ToString()
        {
            return Target + "：" + FirstId + " 与 " + SecondId;
        }
    }

    internal enum JsonKind { Null, Bool, Number, String, Array, Object }

    /// <summary>
    /// 够用的 JSON 读取器。只读不写 —— 写清单的是 Syrup，它自己知道该写什么形状。
    ///
    /// 覆盖标准 JSON：对象、数组、字符串（含 \u 转义与代理对）、数字、true/false/null。
    /// 不做的两件事：保留键的顺序（读清单不需要），以及判断数字是整数还是浮点（用 Number 统一表示）。
    /// 错误一律抛异常，由调用方转成一句人话 —— 这里不吞错误，吞掉之后就没法告诉作者第几个字符有问题。
    /// </summary>
    internal sealed class JsonValue
    {
        internal JsonKind Kind;
        internal bool Bool;
        internal double Number;
        internal string Text;
        internal List<JsonValue> Items;
        internal Dictionary<string, JsonValue> Members;

        internal JsonValue this[string key]
        {
            get
            {
                if (Members == null) return null;
                JsonValue v;
                return Members.TryGetValue(key, out v) ? v : null;
            }
        }

        internal string String(string key)
        {
            JsonValue v = this[key];
            return v != null && v.Kind == JsonKind.String ? v.Text : null;
        }

        internal static JsonValue Parse(string text)
        {
            int i = 0;
            JsonValue v = ParseValue(text, ref i);
            SkipSpace(text, ref i);
            if (i < text.Length) throw new FormatException("第 " + (i + 1) + " 个字符之后还有多余内容");
            return v;
        }

        private static JsonValue ParseValue(string s, ref int i)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length) throw new FormatException("内容提前结束");

            char c = s[i];
            switch (c)
            {
                case '{': return ParseObject(s, ref i);
                case '[': return ParseArray(s, ref i);
                case '"':
                    return new JsonValue { Kind = JsonKind.String, Text = ParseString(s, ref i) };
                case 't':
                    Expect(s, ref i, "true");
                    return new JsonValue { Kind = JsonKind.Bool, Bool = true };
                case 'f':
                    Expect(s, ref i, "false");
                    return new JsonValue { Kind = JsonKind.Bool, Bool = false };
                case 'n':
                    Expect(s, ref i, "null");
                    return new JsonValue { Kind = JsonKind.Null };
                default:
                    return ParseNumber(s, ref i);
            }
        }

        private static JsonValue ParseObject(string s, ref int i)
        {
            Dictionary<string, JsonValue> members =
                new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            i++;                                        // {
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return new JsonValue { Kind = JsonKind.Object, Members = members }; }

            while (true)
            {
                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException("第 " + (i + 1) + " 个字符处该是键名");
                string key = ParseString(s, ref i);

                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("第 " + (i + 1) + " 个字符处该是冒号");
                i++;

                JsonValue value = ParseValue(s, ref i);
                // 重复键后者覆盖前者：JSON 标准没规定，而清单里出现重复键本身就是作者的错，
                // 覆盖比抛异常温和 —— 至少这个包还能读出来，问题留给 Tonic 去显示。
                members[key] = value;

                SkipSpace(s, ref i);
                if (i >= s.Length) throw new FormatException("对象没有结束");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return new JsonValue { Kind = JsonKind.Object, Members = members }; }
                throw new FormatException("第 " + (i + 1) + " 个字符处该是逗号或右花括号");
            }
        }

        private static JsonValue ParseArray(string s, ref int i)
        {
            List<JsonValue> items = new List<JsonValue>();
            i++;                                        // [
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return new JsonValue { Kind = JsonKind.Array, Items = items }; }

            while (true)
            {
                items.Add(ParseValue(s, ref i));
                SkipSpace(s, ref i);
                if (i >= s.Length) throw new FormatException("数组没有结束");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return new JsonValue { Kind = JsonKind.Array, Items = items }; }
                throw new FormatException("第 " + (i + 1) + " 个字符处该是逗号或右方括号");
            }
        }

        private static string ParseString(string s, ref int i)
        {
            i++;                                        // 开引号
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("字符串没有结束");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }

                if (i >= s.Length) throw new FormatException("转义符后面没有内容");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("\\u 后面不足四个十六进制数字");
                        string hex = s.Substring(i, 4);
                        i += 4;
                        int code;
                        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            throw new FormatException("\\u" + hex + " 不是十六进制");
                        sb.Append((char)code);
                        break;
                    default:
                        throw new FormatException("不认识的转义 \\" + e);
                }
            }
        }

        private static JsonValue ParseNumber(string s, ref int i)
        {
            int start = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' ||
                                    s[i] == '+' || s[i] == '-')) i++;
            string raw = s.Substring(start, i - start);
            double d;
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                throw new FormatException("第 " + (start + 1) + " 个字符处的数字读不出来：" + raw);
            return new JsonValue { Kind = JsonKind.Number, Number = d };
        }

        private static void Expect(string s, ref int i, string word)
        {
            if (i + word.Length > s.Length || string.CompareOrdinal(s, i, word, 0, word.Length) != 0)
                throw new FormatException("第 " + (i + 1) + " 个字符处该是 " + word);
            i += word.Length;
        }

        private static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }
    }
}
