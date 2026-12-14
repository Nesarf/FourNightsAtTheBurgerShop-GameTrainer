using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;

namespace BurgerShopModder
{
    /// <summary>
    /// 【IL 结构风险检测】
    ///
    /// Harmony 的 detour 是现场生成的：它把原方法体搬进一个新的动态方法。
    /// 有些 IL 结构在搬迁里更容易出问题，最典型的是 `starg`（把新值写回参数）——
    /// 生成出来的方法如果参数布局对不上，Mono 的 JIT 会直接拒绝编译，
    /// 表现为 "IL Compile Error"，而补丁本身是"挂上了"的（注册成功、日志有记录）。
    ///
    /// 这不是纸上推演：一位玩家的构建上 PlayerControl.HPChange 与 EcstasyChange
    /// 都编译不过，而分界线正好是这两个方法含 starg、HPHeal 与 Update_Syasei 不含。
    /// 他用的构建是 304128 字节，和我们验证过的两份都不同。
    ///
    /// 所以启动时读一遍游戏程序集，把我们挂的每个方法体里的 starg 数出来，点名。
    /// 它拦不住失败，但能让失败在发生之前就有一句话，而不是等玩家自己写探针去试。
    /// </summary>
    internal static class IlRiskCheck
    {
        private static bool _done;
        private static readonly List<string> _risks = new List<string>();
        private static string _state = "未检查";

        /// <summary>一行结论，给面板用。没跑过就返回「未检查」。</summary>
        internal static string Summary()
        {
            return _state;
        }

        /// <summary>有风险的目标清单，给日志或诊断包用。没有风险时是空表。</summary>
        internal static IList<string> Risks()
        {
            return _risks;
        }

        /// <summary>
        /// 跑一次。幂等 —— 第二次调用直接返回。
        /// 【为什么包住整个函数】这是诊断，不是功能。它失败不该让插件起不来。
        /// </summary>
        internal static void Run()
        {
            if (_done) return;
            _done = true;
            try { RunInner(); }
            catch (Exception e)
            {
                _state = "检测失败：" + e.GetType().Name;
                if (Plugin.Log != null)
                    Plugin.Log.LogWarning("[il] 风险检测没能完成：" + e.GetType().Name + " " + e.Message);
            }
        }

        private static void RunInner()
        {
            string path = ResolveAssemblyPath();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                _state = "找不到游戏程序集";
                return;
            }

            List<MethodBase> targets = CollectOurTargets();
            if (targets.Count == 0)
            {
                _state = "没有已挂载的补丁目标";
                return;
            }

            int scanned = 0, risky = 0;

            using (AssemblyDefinition asm =
                   AssemblyDefinition.ReadAssembly(path, new ReaderParameters { ReadSymbols = false }))
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    MethodBase mb = targets[i];
                    string typeName = mb.DeclaringType != null ? mb.DeclaringType.Name : null;
                    if (string.IsNullOrEmpty(typeName)) continue;

                    TypeDefinition td = asm.MainModule.GetType(typeName);
                    if (td == null) continue;

                    MethodDefinition md = null;
                    for (int k = 0; k < td.Methods.Count; k++)
                    {
                        MethodDefinition m = td.Methods[k];
                        if (m.Name == mb.Name && m.HasBody) { md = m; break; }
                    }
                    if (md == null) continue;

                    scanned++;

                    int starg = CountStarg(md);
                    if (starg <= 0) continue;

                    risky++;
                    string line = typeName + "." + md.Name + " 有 " + starg + " 处 starg";
                    _risks.Add(line);
                    if (Plugin.Log != null)
                        Plugin.Log.LogWarning("[il] " + line
                            + " —— 这个方法的参数会被重写，detour 在这种结构上更容易被 JIT 拒绝");
                }
            }

            if (risky == 0)
            {
                _state = "已扫 " + scanned + " 个目标，没有 starg 结构";
                if (Plugin.Log != null) Plugin.Log.LogInfo("[il] " + _state);
            }
            else
            {
                _state = "已扫 " + scanned + " 个目标，其中 " + risky + " 个含 starg（可能编译不过）";
            }
        }

        private static int CountStarg(MethodDefinition md)
        {
            // 【为什么要写全名】System.Reflection 与 Mono.Cecil.Cil 都有一个 MethodBody，
            // 两个 using 同时在，不加限定就是一个 CS0104。
            // 【为什么只判 null】BepInEx 5.4 自带的是 Cecil 0.11，MethodBody 上没有
            // HasInstructions（那是更新的版本才有的）；指令表为空时 Instructions.Count 就是 0。
            Mono.Cecil.Cil.MethodBody body = md.Body;
            if (body == null || body.Instructions == null) return 0;

            int n = 0;
            for (int i = 0; i < body.Instructions.Count; i++)
            {
                Code c = body.Instructions[i].OpCode.Code;
                if (c == Code.Starg || c == Code.Starg_S) n++;
            }
            return n;
        }

        /// <summary>
        /// 从 Harmony 的补丁表里挑出我们挂的那些方法。
        /// 【为什么不复用 GameBindings.Patches】那张表只收录容易挂错的跨类同名方法，
        /// 不是全部目标 —— 用来做"挂错类"告警是对的，用来做 IL 扫描会漏掉绝大多数。
        /// </summary>
        private static List<MethodBase> CollectOurTargets()
        {
            List<MethodBase> list = new List<MethodBase>();
            try
            {
                foreach (MethodBase mb in Harmony.GetAllPatchedMethods())
                {
                    Patches info;
                    try { info = Harmony.GetPatchInfo(mb); }
                    catch { continue; }
                    if (info == null) continue;
                    if (!HasOurPatch(info)) continue;
                    list.Add(mb);
                }
            }
            catch (Exception) { }
            return list;
        }

        private static bool HasOurPatch(Patches info)
        {
            string id = Plugin.HarmonyId;
            if (info.Prefixes != null)
            {
                for (int i = 0; i < info.Prefixes.Count; i++)
                {
                    Patch p = info.Prefixes[i];
                    if (p != null && p.owner == id) return true;
                }
            }
            if (info.Postfixes != null)
            {
                for (int i = 0; i < info.Postfixes.Count; i++)
                {
                    Patch p = info.Postfixes[i];
                    if (p != null && p.owner == id) return true;
                }
            }
            return false;
        }

        private static string ResolveAssemblyPath()
        {
            try
            {
                string p = Path.Combine(Path.Combine(Application.dataPath, "Managed"), "Assembly-CSharp.dll");
                return File.Exists(p) ? p : null;
            }
            catch { return null; }
        }
    }
}
