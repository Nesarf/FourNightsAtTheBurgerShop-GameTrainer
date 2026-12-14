using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using BurgerShopLocale;

namespace Deployer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // 社区工具包：--community <素材目录> --out <输出.zip> [--log <日志文件>]
            // 组装、切段、自检、压包都在 Payload.BuildCommunity 里；它和 --pack 共用同一条段名约定。
            string communitySource = ArgValue(args, "--community");
            if (!string.IsNullOrEmpty(communitySource))
            {
                StringBuilder built = new StringBuilder();
                try { Payload.BuildCommunity(communitySource, ArgValue(args, "--out"), line => built.AppendLine(line)); }
                catch (Exception e) { built.AppendLine("中断了：" + e.Message); }
                WriteLog(args, built);
                return;
            }

            // 安装程序载荷：--payload <清单> --out <zip> [--dist d] [--refs r] [--bepinex b] [--repo root]
            // 清单描述载荷里有什么，这里只负责代入变量、复制、压包。
            string payloadManifest = ArgValue(args, "--payload");
            if (!string.IsNullOrEmpty(payloadManifest))
            {
                StringBuilder payloadLog = new StringBuilder();
                try
                {
                    Payload.BuildPayload(payloadManifest, ArgValue(args, "--out"),
                        ArgValue(args, "--dist"), ArgValue(args, "--refs"),
                        ArgValue(args, "--bepinex"), ArgValue(args, "--repo"),
                        line => payloadLog.AppendLine(line));
                }
                catch (Exception e) { payloadLog.AppendLine("中断了：" + e.Message); }
                WriteLog(args, payloadLog);
                return;
            }

            // 打包模式：--pack <源目录> [--out <出包目录>] [--log <日志文件>]
            // 切分与重组都在 Payload 里，所以段名约定只有一份，不会两边漂。
            string packSource = ArgValue(args, "--pack");
            if (!string.IsNullOrEmpty(packSource))
            {
                string outDir = ArgValue(args, "--out");
                if (string.IsNullOrEmpty(outDir)) outDir = packSource;

                StringBuilder packed = new StringBuilder();
                try { Payload.Pack(packSource, outDir, line => packed.AppendLine(line)); }
                catch (Exception e) { packed.AppendLine("中断了：" + e.Message); }
                WriteLog(args, packed);
                return;
            }

            // 部署模式：--root <游戏目录> [--log <日志文件>]
            // 有它才能对同一个目录重复跑、比对两次结果 —— 幂等这条判据只能在脚本里验。
            string root = ArgValue(args, "--root");
            if (!string.IsNullOrEmpty(root))
            {
                StringBuilder sb = new StringBuilder();
                try { Deploy.Run(root, line => sb.AppendLine(line)); }
                catch (Exception e) { sb.AppendLine("中断了：" + e.Message); }
                WriteLog(args, sb);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }

        private static void WriteLog(string[] args, StringBuilder sb)
        {
            string log = ArgValue(args, "--log");
            if (string.IsNullOrEmpty(log)) return;
            try { File.WriteAllText(log, sb.ToString(), new UTF8Encoding(false)); }
            catch { }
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

    /// <summary>
    /// 数据段的切分与重组。两件事放在同一个类里，是因为它们共用同一条段名约定 ——
    /// 分到两个文件（或者一个脚本加一段代码）时，改一边忘另一边是迟早的事，
    /// 而那种错表现为「部署器说找不到段」，玩家看不出是哪个环节错了。
    ///
    /// 约定：<小写载荷名>.<序号>.dat，序号从 0 起，每段 64 KB，末段可短。
    /// </summary>
    internal static class Payload
    {
        internal const int PartSize = 65536;

        /// <summary>
        /// Syrup 自带的那份编译器（Roslyn 的 net472 版本，削到 14 个文件约 15 MB）。
        ///
        /// 它不能切进 syrup.*.dat：那一条流拼回来必须是一个 exe，而这是 14 个文件。
        /// 所以走第三种载荷 —— 一个 zip，切成 syrup-net.*.dat，部署时解到 tools\syrup-net\。
        /// 玩家装完就在那里，Syrup 不必要求他再去装 .NET SDK。
        /// </summary>
        internal const string CompilerZip = "syrup-net.zip";

        internal enum PayloadKind
        {
            /// <summary>开头必须是 MZ：拼回来会被双击。</summary>
            Exe,
            /// <summary>开头必须是 PK：拼回来会被解开。</summary>
            Zip
        }

        private struct PayloadItem
        {
            internal string Name;
            internal PayloadKind Kind;

            internal PayloadItem(string name, PayloadKind kind)
            {
                Name = name;
                Kind = kind;
            }
        }

        // 顺序就是日志的顺序，也是玩家读布置说明的顺序。
        private static PayloadItem[] Items()
        {
            return new[]
            {
                new PayloadItem("Tonic.exe", PayloadKind.Exe),
                new PayloadItem("Syrup.exe", PayloadKind.Exe),
                new PayloadItem(CompilerZip, PayloadKind.Zip)
            };
        }

        /// <summary>把源目录里的载荷切成数据段，写进出包目录。</summary>
        internal static void Pack(string sourceDir, string outDir, Action<string> say)
        {
            if (!Directory.Exists(sourceDir))
            {
                say("源目录不存在：" + sourceDir);
                return;
            }

            Directory.CreateDirectory(outDir);

            PayloadItem[] items = Items();
            int done = 0;
            for (int i = 0; i < items.Length; i++)
            {
                string src = Path.Combine(sourceDir, items[i].Name);
                if (!File.Exists(src))
                {
                    say("没有找到 " + items[i].Name + "，跳过。");
                    continue;
                }

                try
                {
                    SplitOne(src, outDir, items[i].Kind, say);
                    done++;
                }
                catch (Exception e)
                {
                    say(items[i].Name + " 切分失败：" + e.Message);
                }
            }

            say("");
            say("打包完成：" + done + " 个载荷，输出到 " + outDir);
        }

        /// <summary>
        /// 把素材目录做成社区工具包：组装、切段、自检、压成一个 zip。
        ///
        /// 素材目录里要有 Tonic.exe、Syrup.exe、Deployer.exe，以及 syrup-net\（编译器目录）
        /// 或者一份现成的 syrup-net.zip。段名约定与部署端共用同一个 SplitOne，所以打包与
        /// 解包不会各说各的。
        ///
        /// 【为什么自检】段拼不回来、出包目录里多留了一个裸 exe、压缩时漏掉一段 —— 这三件事
        /// 都不会在打包时报错，只会在玩家那里变成「部署器说找不到段」或者「双击了一个不该
        /// 存在的东西」。所以出包之前自己拼一遍、自己数一遍。
        /// </summary>
        internal static void BuildCommunity(string sourceDir, string outZip, Action<string> say)
        {
            if (!Directory.Exists(sourceDir))
            {
                say("素材目录不存在：" + sourceDir);
                return;
            }
            if (string.IsNullOrEmpty(outZip))
            {
                say("没说输出到哪里。用法：--community <素材目录> --out <输出.zip>");
                return;
            }

            string work = Path.Combine(Path.GetTempPath(), "deployer-community-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(work);
                string staging = Path.Combine(work, "staging");
                Directory.CreateDirectory(staging);

                // 两个 exe 先摆进 staging，Pack 只认它那三个载荷名。
                string[] exeNames = { "Tonic.exe", "Syrup.exe" };
                for (int i = 0; i < exeNames.Length; i++)
                {
                    string src = Path.Combine(sourceDir, exeNames[i]);
                    if (!File.Exists(src))
                    {
                        say("素材目录里没有 " + exeNames[i] + "。");
                        return;
                    }
                    File.Copy(src, Path.Combine(staging, exeNames[i]), true);
                }

                // 编译器：现成的 zip 直接用，否则把目录压一份。
                string compiler = Path.Combine(sourceDir, CompilerZip);
                if (File.Exists(compiler))
                {
                    File.Copy(compiler, Path.Combine(staging, CompilerZip), true);
                }
                else
                {
                    string dir = Path.Combine(sourceDir, "syrup-net");
                    if (!Directory.Exists(dir))
                    {
                        say("素材目录里既没有 " + CompilerZip + " 也没有 syrup-net\\，编不出包。");
                        return;
                    }
                    compiler = Path.Combine(staging, CompilerZip);
                    System.IO.Compression.ZipFile.CreateFromDirectory(dir, compiler,
                        System.IO.Compression.CompressionLevel.Optimal, false);
                    say("编译器：" + (new FileInfo(compiler).Length / 1048576.0).ToString("0.00") + " MB");
                }

                string parts = Path.Combine(work, "parts");
                Directory.CreateDirectory(parts);
                Pack(staging, parts, say);

                // 玩家解压之后唯一能双击的东西。
                string self = Path.Combine(sourceDir, "Deployer.exe");
                if (!File.Exists(self)) self = Application.ExecutablePath;
                File.Copy(self, Path.Combine(parts, "Deployer.exe"), true);

                // 自检一：每个载荷拼回来要与原件逐字节一致。
                for (int i = 0; i <= exeNames.Length; i++)
                {
                    string name = i < exeNames.Length ? exeNames[i] : CompilerZip;
                    string stem = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
                    byte[] joined = JoinParts(parts, stem);
                    byte[] original = File.ReadAllBytes(Path.Combine(staging, name));
                    if (joined.Length != original.Length)
                    {
                        say("自检不通过：" + stem + " 拼回 " + joined.Length + " 字节，原件 " + original.Length + " 字节。");
                        return;
                    }
                    for (int k = 0; k < joined.Length; k++)
                    {
                        if (joined[k] != original[k])
                        {
                            say("自检不通过：" + stem + " 的第 " + k + " 个字节与原件不同。");
                            return;
                        }
                    }
                    say(stem + "：" + CountParts(parts, stem) + " 段，往返一致（" + original.Length + " 字节）");
                }

                // 自检二：出包目录里只允许一个可执行文件，而且必须是部署器自己。
                string[] exes = Directory.GetFiles(parts, "*.exe", SearchOption.TopDirectoryOnly);
                if (exes.Length != 1 ||
                    !string.Equals(Path.GetFileName(exes[0]), "Deployer.exe", StringComparison.OrdinalIgnoreCase))
                {
                    say("自检不通过：出包目录里应只有 Deployer.exe，实际 " + exes.Length + " 个 exe。");
                    return;
                }

                string parent = Path.GetDirectoryName(Path.GetFullPath(outZip));
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                if (File.Exists(outZip)) File.Delete(outZip);
                System.IO.Compression.ZipFile.CreateFromDirectory(parts, outZip,
                    System.IO.Compression.CompressionLevel.Optimal, false);

                say("");
                say("社区工具包：" + outZip + "（" + (new FileInfo(outZip).Length / 1048576.0).ToString("0.00") + " MB）");
            }
            catch (Exception e)
            {
                say("中断了：" + e.Message);
            }
            finally
            {
                try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
            }
        }

        /// <summary>
        /// 按清单组装安装程序载荷。
        ///
        /// 清单里是内容（哪个文件、从哪来、放到哪），执行器只负责代入变量、复制、压包。
        /// 写成数据的好处是「这一版装进去的是什么」可以逐行核对，不必读一段过程代码。
        ///
        /// 【它不联网】BepInEx 的官方压缩包要下载并解好，那件事留在构建脚本里；一个分发给
        /// 玩家的程序不该带着下载能力。清单里的 ${bepinex} 指向已经解好的那个目录。
        /// </summary>
        internal static void BuildPayload(string manifest, string outZip,
            string dist, string refs, string bepinex, string repo, Action<string> say)
        {
            if (!File.Exists(manifest))
            {
                say("找不到清单：" + manifest);
                return;
            }
            if (string.IsNullOrEmpty(outZip))
            {
                say("没说输出到哪里。用法：--payload <清单> --out <输出.zip>");
                return;
            }

            string installer = Path.GetDirectoryName(Path.GetFullPath(manifest));
            string root = string.IsNullOrEmpty(repo) ? installer : Path.GetFullPath(repo);

            Dictionary<string, string> vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            vars["dist"] = string.IsNullOrEmpty(dist) ? Path.Combine(root, "dist") : Path.GetFullPath(dist);
            vars["refs"] = string.IsNullOrEmpty(refs) ? Path.Combine(root, "refs") : Path.GetFullPath(refs);
            vars["bepinex"] = string.IsNullOrEmpty(bepinex) ? null : Path.GetFullPath(bepinex);
            vars["root"] = root;
            vars["installer"] = installer;

            string staging = Path.Combine(Path.GetTempPath(), "deployer-payload-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                string[] lines = File.ReadAllLines(manifest, Encoding.UTF8);
                int files = 0;

                for (int n = 0; n < lines.Length; n++)
                {
                    string line = lines[n].Trim();
                    if (line.Length == 0 || line[0] == '#') continue;

                    bool optional = line.EndsWith("?");
                    if (optional) line = line.Substring(0, line.Length - 1).TrimEnd();

                    string[] parts = line.Split(new char[] { ' ', '\t' }, 3, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 3)
                    {
                        say("清单第 " + (n + 1) + " 行读不懂：" + line);
                        return;
                    }

                    string verb = parts[0].ToLowerInvariant();
                    string from = Expand(parts[1], vars).Replace('/', Path.DirectorySeparatorChar);
                    string to = Path.Combine(staging, Expand(parts[2], vars).Replace('/', Path.DirectorySeparatorChar));

                    if (from.IndexOf("${") >= 0)
                    {
                        say("清单第 " + (n + 1) + " 行的变量没有值：" + parts[1]);
                        return;
                    }

                    if (verb == "file")
                    {
                        if (!File.Exists(from))
                        {
                            if (optional) continue;
                            say("缺文件：" + from);
                            return;
                        }
                        string parent = Path.GetDirectoryName(to);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        File.Copy(from, to, true);
                        files++;
                    }
                    else if (verb == "dir")
                    {
                        if (!Directory.Exists(from))
                        {
                            if (optional) continue;
                            say("缺目录：" + from);
                            return;
                        }
                        Directory.CreateDirectory(to);
                        string[] inner = Directory.GetFiles(from, "*", SearchOption.AllDirectories);
                        for (int k = 0; k < inner.Length; k++)
                        {
                            string rel = inner[k].Substring(from.Length).TrimStart(Path.DirectorySeparatorChar);
                            string dest = Path.Combine(to, rel);
                            string parent = Path.GetDirectoryName(dest);
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            File.Copy(inner[k], dest, true);
                            files++;
                        }
                    }
                    else
                    {
                        say("清单第 " + (n + 1) + " 行的动作不认识：" + parts[0]);
                        return;
                    }
                }

                if (File.Exists(outZip)) File.Delete(outZip);
                System.IO.Compression.ZipFile.CreateFromDirectory(staging, outZip,
                    System.IO.Compression.CompressionLevel.Optimal, false);

                say("载荷已生成：" + outZip + "（" + (new FileInfo(outZip).Length / 1048576.0).ToString("0.00") + " MB）");
                say("共 " + files + " 个文件");
            }
            catch (Exception e)
            {
                say("中断了：" + e.Message);
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
            }
        }

        /// <summary>把 ${name} 换成值；没有值的变量留着，由调用点报出来。</summary>
        private static string Expand(string text, Dictionary<string, string> vars)
        {
            foreach (KeyValuePair<string, string> kv in vars)
            {
                if (kv.Value == null) continue;
                text = text.Replace("${" + kv.Key + "}", kv.Value);
            }
            return text;
        }

        private static int CountParts(string dir, string stem)
        {
            return Directory.GetFiles(dir, stem + ".*.dat", SearchOption.TopDirectoryOnly).Length;
        }

        private static byte[] JoinParts(string dir, string stem)
        {
            string[] parts = Directory.GetFiles(dir, stem + ".*.dat", SearchOption.TopDirectoryOnly);
            Array.Sort(parts, ComparePartIndex);
            List<byte> buffer = new List<byte>();
            for (int i = 0; i < parts.Length; i++) buffer.AddRange(File.ReadAllBytes(parts[i]));
            return buffer.ToArray();
        }

        private static void SplitOne(string path, string outDir, PayloadKind kind, Action<string> say)
        {
            string stem = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            byte[] bytes = File.ReadAllBytes(path);

            // 开头对不上就当场拒绝：切一个不是它的东西进去，只会让玩家在
            // 双击（exe）或者解压（zip）的时候才发现，而那时候已经找不回原因了。
            if (kind == PayloadKind.Exe)
            {
                if (bytes.Length < 2 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
                    throw new InvalidOperationException("开头不是 MZ，这不是一个 PE 文件");
            }
            else
            {
                if (bytes.Length < 4 || bytes[0] != (byte)'P' || bytes[1] != (byte)'K')
                    throw new InvalidOperationException("开头不是 PK，这不是一个 zip");
            }

            int count = (bytes.Length + PartSize - 1) / PartSize;
            for (int i = 0; i < count; i++)
            {
                int offset = i * PartSize;
                int len = Math.Min(PartSize, bytes.Length - offset);
                byte[] slice = new byte[len];
                Array.Copy(bytes, offset, slice, 0, len);
                File.WriteAllBytes(Path.Combine(outDir, stem + "." + i + ".dat"), slice);
                say("  " + stem + "." + i + ".dat  " + len + " 字节");
            }

            say(stem + "：" + bytes.Length.ToString("N0") + " 字节 → " + count + " 段");
        }

        /// <summary>
        /// 从数据段重组一个程序放进 tools\。返回 true 表示段没找齐。
        ///
        /// 压缩包里没有能双击的 Tonic / Syrup，所以「没跑过部署器」在玩家手里
        /// 是一个硬事实：他手上没有任何一个可执行文件。
        /// </summary>
        internal static bool Restore(string fromDir, string toolsDir, string name, Action<string> say)
        {
            byte[] content;
            if (Assemble(fromDir, toolsDir, name, PayloadKind.Exe, say, out content)) return true;  // 段不全
            if (content == null) return false;   // 已经是最新的，跳过

            File.WriteAllBytes(Path.Combine(toolsDir, name), content);
            say("从数据段重组了 tools\\" + name + "（" + content.Length + " 字节）。");
            return false;
        }

        /// <summary>
        /// 重组一个 zip 载荷，解开到 tools\&lt;名字&gt;\ 下。
        ///
        /// 编译器就是这么进来的：它是 14 个文件而不是一个 exe，
        /// 所以只能整体打包、整体解开，不能像 Tonic / Syrup 那样拼回一个可双击的东西。
        /// </summary>
        internal static bool RestoreBundle(string fromDir, string toolsDir, string zipName, Action<string> say)
        {
            byte[] content;
            if (Assemble(fromDir, toolsDir, zipName, PayloadKind.Zip, say, out content)) return true;  // 段不全
            if (content == null) return false;

            string folder = Path.GetFileNameWithoutExtension(zipName);
            string dst = Path.Combine(toolsDir, folder);

            // 目录已经在了就不重解：解压比比对贵得多，而这一份内容跟着版本走，
            // 版本没变就没有理由再动玩家的磁盘。
            if (Directory.Exists(dst))
            {
                say("tools\\" + folder + "\\ 已经在了，跳过。");
                return false;
            }

            int count = 0;
            try
            {
                Directory.CreateDirectory(dst);
                using (System.IO.Compression.ZipArchive zip =
                       new System.IO.Compression.ZipArchive(
                           new System.IO.MemoryStream(content),
                           System.IO.Compression.ZipArchiveMode.Read))
                {
                    foreach (System.IO.Compression.ZipArchiveEntry entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;   // 目录条目，CreateDirectory 会建
                        string target = Path.Combine(dst, entry.FullName);
                        string parent = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                        using (Stream from = entry.Open())
                        using (FileStream to = File.Create(target))
                            from.CopyTo(to);
                        count++;
                    }
                }
            }
            catch (Exception e)
            {
                say("解不开 " + zipName + "：" + e.Message);
                try { Directory.Delete(dst, true); } catch { }
                return true;
            }

            say("从数据段解出了 tools\\" + folder + "\\（" + count + " 个文件）。");
            return false;
        }

        /// <summary>
        /// 找段、排序、拼起来、验开头。返回 false 表示成功（content 有值就是新内容，
        /// content 为 null 表示已经是新的一份、不需要写）。返回 true 表示段不全之类。
        /// </summary>
        private static bool Assemble(string fromDir, string targetDir, string name, PayloadKind kind,
            Action<string> say, out byte[] content)
        {
            content = null;
            if (string.IsNullOrEmpty(targetDir)) return true;

            string stem = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            string[] parts;
            try { parts = Directory.GetFiles(fromDir, stem + ".*.dat", SearchOption.TopDirectoryOnly); }
            catch { parts = new string[0]; }

            if (parts.Length == 0)
            {
                say("没有找到 " + name + " 的数据段（" + stem + ".*.dat）。");
                return true;
            }

            Array.Sort(parts, ComparePartIndex);

            List<byte> buffer = new List<byte>();
            for (int i = 0; i < parts.Length; i++)
            {
                byte[] slice;
                try { slice = File.ReadAllBytes(parts[i]); }
                catch (Exception ex)
                {
                    say("读不了 " + Path.GetFileName(parts[i]) + "：" + ex.Message);
                    return true;
                }
                buffer.AddRange(slice);
            }

            // 段丢了或者顺序错了，拼出来的东西不会是它本该是的东西。查开头很便宜，
            // 而且把「装进去一个坏文件、等他双击（或解压）才发现」换成「当场说段不全」——
            // 后者他能自己修。
            byte[] bytes = buffer.ToArray();
            if (kind == PayloadKind.Exe)
            {
                if (bytes.Length < 2 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
                {
                    say("拼出来的内容不像一个 exe（" + bytes.Length + " 字节，开头不是 MZ）—— 段可能不全。");
                    return true;
                }
            }
            else
            {
                if (bytes.Length < 4 || bytes[0] != (byte)'P' || bytes[1] != (byte)'K')
                {
                    say("拼出来的内容不像一个 zip（" + bytes.Length + " 字节，开头不是 PK）—— 段可能不全。");
                    return true;
                }
            }

            // 「已经是最新的」只对单文件成立 —— 目录那种由 RestoreBundle 自己判。
            if (kind == PayloadKind.Exe)
            {
                string dst = Path.Combine(targetDir, name);
                if (File.Exists(dst) && new FileInfo(dst).Length == bytes.Length)
                {
                    say("tools\\" + name + " 已经是最新的，跳过。");
                    return false;
                }
            }

            content = bytes;
            return false;
        }

        /// <summary>tonic.3.dat 里的 3。认不出数字的排到最后，不静默当成 0。</summary>
        private static int PartIndexOf(string path)
        {
            string stem = Path.GetFileNameWithoutExtension(path);   // tonic.3
            int dot = stem.LastIndexOf('.');
            int n;
            if (dot >= 0 && int.TryParse(stem.Substring(dot + 1), out n)) return n;
            return int.MaxValue;
        }

        private static int ComparePartIndex(string a, string b)
        {
            return PartIndexOf(a).CompareTo(PartIndexOf(b));
        }
    }

    /// <summary>
    /// 部署的全部动作，只有这一份。界面和命令行都调它 ——
    /// 两条路径各写一遍的结果是：图形界面装得好好的，脚本跑出来少一个目录，
    /// 而那种差异没人会发现，因为没有哪一方会去比对另一方。
    /// </summary>
    internal static class Deploy
    {
        internal const string InstalledName = ".installed.txt";

        internal static void Run(string root, Action<string> say)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                say("游戏目录无效：" + (root ?? "（空）"));
                return;
            }

            say("游戏目录：" + root);
            say("");

            string mods = Community.ModsPath(root);
            string tools = Community.ToolsPath(root);
            string trainer = Community.TrainerPath(root);

            MakeDir(mods, Community.ModsDir, say);
            MakeDir(tools, Community.ToolsDir, say);
            MakeDir(trainer, Community.TrainerDir, say);

            WriteTrainerReadme(trainer, say);

            say("");
            string here = AppDomain.CurrentDomain.BaseDirectory;
            bool missing = false;
            missing |= Payload.Restore(here, tools, "Tonic.exe", say);
            missing |= Payload.Restore(here, tools, "Syrup.exe", say);
            missing |= Payload.RestoreBundle(here, tools, Payload.CompilerZip, say);

            if (missing)
            {
                say("");
                say("有数据段没找齐。部署器要和 tonic.*.dat、syrup.*.dat、syrup-net.*.dat 放在同一个文件夹里 ——");
                say("只拿了一个部署器是装不成的，请把整个压缩包解开再跑。");
            }

            say("");
            WriteManifest(tools, say);

            say("");
            if (ModderLooksInstalled(root))
            {
                say("检测到数值修改器，mods\\ 里的包会被它读。");
            }
            else
            {
                say("没有检测到数值修改器。");
                say("所以 mods\\ 里的内容现在不会有程序去读 —— 装了 mod 也不会在游戏里看到变化。");
                say("那两个工具照样能用：Tonic 能看、Syrup 能做，只是游戏里暂时没有东西接住它们。");
            }

            say("");
            say("完成。可以再跑一次验证幂等 —— 第二次不该改动任何东西。");
        }

        private static void MakeDir(string path, string label, Action<string> say)
        {
            if (string.IsNullOrEmpty(path))
            {
                say(label + "\\ 的路径算不出来。");
                return;
            }

            if (Directory.Exists(path))
            {
                say(label + "\\ 已经在了，不动它。");
                return;
            }

            Directory.CreateDirectory(path);
            say(label + "\\ 建好了。");
        }

        private static void WriteTrainerReadme(string trainerDir, Action<string> say)
        {
            if (string.IsNullOrEmpty(trainerDir)) return;

            string path = Path.Combine(trainerDir, "README.txt");
            if (File.Exists(path))
            {
                say("trainer\\README.txt 已经在了，不覆盖。");
                return;
            }

            File.WriteAllText(path, Community.TrainerReadme, new UTF8Encoding(false));
            say("写了 trainer\\README.txt。");
        }

        private static void WriteManifest(string toolsDir, Action<string> say)
        {
            if (string.IsNullOrEmpty(toolsDir)) return;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("装于：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("版本：" + Version());
            sb.AppendLine();
            sb.AppendLine("tools\\Tonic.exe");
            sb.AppendLine("tools\\Syrup.exe");
            sb.AppendLine("trainer\\README.txt");
            sb.AppendLine();
            sb.AppendLine("这份清单是删除时的依据：这几样删掉就算卸载。");
            sb.AppendLine("mods\\ 里是玩家自己的包，不要跟着一起删。");

            File.WriteAllText(Path.Combine(toolsDir, InstalledName),
                sb.ToString(), new UTF8Encoding(false));
            say("写了 tools\\" + InstalledName + "。");
        }

        private static string Version()
        {
            try { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); }
            catch { return "unknown"; }
        }

        /// <summary>
        /// 粗判一下数值修改器在不在。只认文件名里的特征，不读配置、不碰插件。
        /// 判错的代价是一句提示不准，不改任何东西 —— 所以宁可粗。
        /// </summary>
        private static bool ModderLooksInstalled(string root)
        {
            try
            {
                string plugins = Path.Combine(root, @"BepInEx\plugins");
                if (!Directory.Exists(plugins)) return false;

                string[] dlls = Directory.GetFiles(plugins, "*.dll", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < dlls.Length; i++)
                {
                    string name = Path.GetFileName(dlls[i]).ToLowerInvariant();
                    if (name.Contains("burger") || name.Contains("[ed]")) return true;
                }
            }
            catch { }
            return false;
        }
    }

    /// <summary>
    /// 部署器：社区工具包里唯一有资格创建目录的程序。
    ///
    /// 【为什么是它】Tonic 与 Syrup 都从自己所在的位置推算游戏目录 ——
    /// 那条路只有在它们已经被装进 游戏目录\tools\ 之后才成立。
    /// 而部署器是从下载目录里被双击的那一个：它自己也不知道游戏在哪，
    /// 所以它只能问（先看盘符根的标准目录名，问不出来就让用户点选）。
    /// 这件事没有别的程序能做，所以建目录的活也只能归它。
    ///
    /// 【幂等】玩家很可能已经有 mods\（主安装器建的）。
    /// 第二次跑必须只补缺的那部分：目录已存在就不动，README 已存在就不覆盖，
    /// 程序已经是最新就跳过。否则「修复」会变成「破坏」。
    /// </summary>
    internal sealed class MainForm : Form
    {
        private readonly Label _where = new Label();
        private readonly TextBox _log = new TextBox();
        private readonly Button _browse = new Button();
        private readonly Button _go = new Button();

        private string _root;

        internal MainForm()
        {
            Text = "部署器 —— Tonic 与 Syrup";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(780, 540);
            MinimumSize = new Size(620, 420);

            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildLayout();

            _root = Community.FindGameRoot();
            ShowRoot();
        }

        private void BuildLayout()
        {
            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = 58;
            head.Padding = new Padding(14, 10, 14, 0);

            _browse.Text = "浏览…";
            _browse.Dock = DockStyle.Right;
            _browse.Width = 90;
            _browse.Click += delegate { PickFolder(); };

            _where.Dock = DockStyle.Fill;
            _where.TextAlign = ContentAlignment.MiddleLeft;
            _where.AutoEllipsis = true;

            head.Controls.Add(_browse);
            head.Controls.Add(_where);

            _log.Dock = DockStyle.Fill;
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.WordWrap = true;
            _log.BackColor = Color.White;
            _log.Font = new Font("Consolas", 9.5f);
            _log.MaxLength = 0;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 52;
            bottom.Padding = new Padding(14, 9, 14, 9);

            _go.Text = "开始安装";
            _go.Dock = DockStyle.Right;
            _go.Width = 130;
            _go.Click += delegate { Run(); };

            bottom.Controls.Add(_go);

            Controls.Add(_log);
            Controls.Add(bottom);
            Controls.Add(head);
        }

        private void PickFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选到 " + Community.GameExe + " 所在的那一层";
                if (dlg.ShowDialog() != DialogResult.OK) return;
                _root = dlg.SelectedPath;
                ShowRoot();
            }
        }

        private void ShowRoot()
        {
            if (string.IsNullOrEmpty(_root))
            {
                _where.ForeColor = Color.DarkOrange;
                _where.Text = "没有自动找到游戏目录。点「浏览…」选一下。";
                _go.Enabled = false;
                return;
            }

            _where.ForeColor = SystemColors.ControlText;
            _where.Text = "游戏目录：" + _root;
            _go.Enabled = true;
        }

        private void Run()
        {
            _log.Clear();
            _go.Enabled = false;
            try { Deploy.Run(_root, Say); }
            finally { _go.Enabled = true; }
        }

        private void Say(string line)
        {
            _log.AppendText(line + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }
    }
}
