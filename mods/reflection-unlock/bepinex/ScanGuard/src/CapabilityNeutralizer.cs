using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

namespace ScanGuard
{
    internal sealed class NeutralizerReport
    {
        public int PatchedMethods;
        public int ClearedFields;
        public bool RefusedForced;
        public bool CapabilityCheckPatched;
        public string Gate;
        public readonly List<string> Missing = new List<string>();
        public readonly List<string> Patched = new List<string>();

        public string Summary()
        {
            var s = "中和 " + PatchedMethods + " 处";
            if (Gate != null) s += "（共用判定门 " + Gate + "）";
            if (ClearedFields > 0) s += "，置 false 的开关 " + ClearedFields + " 个";
            if (CapabilityCheckPatched) s += "，能力检查函数已兜底 patch";
            if (RefusedForced) s += "，Refused 已强制 false";
            if (Missing.Count > 0) s += "；未找到发射点: " + string.Join(", ", Missing);
            return s;
        }
    }

    /// <summary>
    /// 定位并中和扫描器的能力判定门。
    ///
    /// 做法分两步，全程不写死任何游戏类型名/方法名：
    ///   1) 发现：用「方法体以 ldarg.0 + ldstr "&lt;能力名&gt;" 开头」这个指纹找出能力发射点，
    ///      再取发射点尾部调用的那个方法 —— 所有发射点都汇聚到同一个 5 参数判定门
    ///      （0.46D 里是 ModScanner/Pass::Retiring(string kind, string location, string target, bool, bool)）。
    ///   2) 中和：给这个判定门挂前缀，第一个参数 kind 命中配置名单时直接跳过原方法体。
    ///      这样连「写在别的分类函数里、没有独立发射点」的 threads 也能一起覆盖。
    ///
    /// 如果哪天真找不到共用门，退回逐个 patch 发射点。
    /// </summary>
    internal static class CapabilityNeutralizer
    {
        private static readonly BindingFlags AllDeclared =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        /// <summary>用来发现判定门的探针能力名（都是 Retiring 名单里的，且都有独立发射点）。</summary>
        private static readonly string[] ProbeCapabilities = { "reflection-external", "native", "dynamic-code" };

        private static readonly HashSet<string> PatchedKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> BlockedKinds = new HashSet<string>(StringComparer.Ordinal);

        private static readonly MethodInfo GatePrefixMethod =
            typeof(CapabilityNeutralizer).GetMethod(nameof(GatePrefix), BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly MethodInfo SkipPrefixMethod =
            typeof(CapabilityNeutralizer).GetMethod(nameof(SkipPrefix), BindingFlags.Static | BindingFlags.NonPublic);

        private static readonly MethodInfo RefusedPostfixMethod =
            typeof(CapabilityNeutralizer).GetMethod(nameof(RefusedPostfix), BindingFlags.Static | BindingFlags.NonPublic);

        // ---------------------------------------------------------------- Harmony 钩子

        /// <summary>
        /// 判定门前缀。<c>__args[0]</c> 是能力名（kind）；命中名单就返回 false 跳过原判定，
        /// 于是这条能力既不会进 HardFlags，也不会进 Pending/Capability。
        /// </summary>
        private static bool GatePrefix(object[] __args)
        {
            if (__args == null || __args.Length == 0) return true;
            var kind = __args[0] as string;
            if (kind == null) return true;
            return !BlockedKinds.Contains(kind);
        }

        private static bool SkipPrefix() => false;

        private static void RefusedPostfix(ref bool __result) => __result = false;

        // ---------------------------------------------------------------- 主流程

        public static NeutralizerReport Apply(
            Harmony harmony,
            Assembly game,
            string[] capabilities,
            bool clearSwitch,
            bool forceRefused,
            bool verbose,
            ManualLogSource log)
        {
            var report = new NeutralizerReport();
            foreach (var c in capabilities) BlockedKinds.Add(c);

            var types = SafeGetTypes(game, log);
            if (types.Count == 0)
            {
                log.LogError(ScanGuardPlugin.Tag + "Assembly-CSharp 里没读到任何类型");
                return report;
            }

            var hinted = types.Where(LooksScannerish).ToList();

            // ---- 1) 发现共用判定门
            var gate = DiscoverGate(types, hinted, verbose, log);
            if (gate != null)
            {
                report.Gate = IlScan.Describe(gate);
                if (PatchGate(harmony, gate, log)) report.PatchedMethods++;
            }
            else
            {
                log.LogWarning(ScanGuardPlugin.Tag + "没找到共用判定门，退回逐个中和发射点");
            }

            // ---- 2) 兜底：逐个 patch 发射点（门没找到时才是主路径；找到时跳过已覆盖的）
            foreach (var capability in capabilities)
            {
                var emitters = FindEmitters(hinted, capability);
                if (emitters.Count == 0 && hinted.Count != types.Count)
                    emitters = FindEmitters(types, capability);

                if (emitters.Count == 0)
                {
                    if (gate == null)
                    {
                        report.Missing.Add(capability);
                        log.LogWarning(ScanGuardPlugin.Tag + "没找到 " + capability + " 的发射点（扫描器结构可能变了）");
                    }
                    else if (verbose)
                    {
                        log.LogInfo(ScanGuardPlugin.Tag + capability + " 没有独立发射点，已由共用门覆盖");
                    }
                    continue;
                }

                if (gate != null)
                {
                    if (verbose)
                        log.LogInfo(ScanGuardPlugin.Tag + capability + " 的发射点 " + emitters.Count + " 个，已由共用门覆盖");
                    continue;
                }

                foreach (var method in emitters)
                    if (PatchSkip(harmony, method, log)) report.PatchedMethods++;
            }

            // ---- 3) 可选层
            if (clearSwitch)
            {
                report.ClearedFields = ClearRefuseSwitches(types, verbose, log);

                // 兜底：万一开关字段被改名/搬走，直接拦「能力是否被拒」的检查函数
                if (report.ClearedFields == 0)
                    report.CapabilityCheckPatched = PatchCapabilityCheckFallback(harmony, types, log);
            }

            if (forceRefused)
                report.RefusedForced = ForceRefusedFalse(harmony, types, log);

            foreach (var p in report.Patched) log.LogInfo(ScanGuardPlugin.Tag + p);
            return report;
        }

        // ---------------------------------------------------------------- 发现

        private static MethodBase DiscoverGate(List<Type> all, List<Type> hinted, bool verbose, ManualLogSource log)
        {
            var votes = new Dictionary<string, MethodBase>(StringComparer.Ordinal);
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var capability in ProbeCapabilities)
            {
                var emitters = FindEmitters(hinted, capability);
                if (emitters.Count == 0 && hinted.Count != all.Count)
                    emitters = FindEmitters(all, capability);

                foreach (var emitter in emitters)
                {
                    var callee = IlScan.LastCallee(emitter);
                    if (callee == null) continue;

                    var key = IlScan.Describe(callee);
                    if (!counts.ContainsKey(key)) counts[key] = 0;
                    counts[key]++;
                    votes[key] = callee;

                    if (verbose)
                        log.LogInfo(ScanGuardPlugin.Tag + "发射点 " + capability + " -> " + key);
                }
            }

            if (counts.Count == 0) return null;

            // 被多个发射点共同调用的才当判定门
            var best = counts.OrderByDescending(kv => kv.Value).First();
            if (best.Value < 2) return null;

            return votes[best.Key];
        }

        private static List<MethodBase> FindEmitters(IEnumerable<Type> types, string capability)
        {
            var found = new List<MethodBase>();
            foreach (var type in types)
            {
                MethodBase[] methods;
                try { methods = type.GetMethods(AllDeclared); }
                catch { continue; }

                foreach (var m in methods)
                    if (IlScan.IsCapabilityEmitter(m, capability))
                        found.Add(m);
            }
            return found;
        }

        private static bool LooksScannerish(Type type)
        {
            var name = type.FullName ?? string.Empty;
            return name.IndexOf("Mod", StringComparison.Ordinal) >= 0
                   || name.IndexOf("Scan", StringComparison.Ordinal) >= 0
                   || name.IndexOf("Capab", StringComparison.Ordinal) >= 0
                   || name.IndexOf("Pass", StringComparison.Ordinal) >= 0;
        }

        // ---------------------------------------------------------------- patch

        private static bool PatchGate(Harmony harmony, MethodBase gate, ManualLogSource log)
        {
            var key = "gate|" + IlScan.Describe(gate);
            if (!PatchedKeys.Add(key)) return false;

            try
            {
                harmony.Patch(gate, prefix: new HarmonyMethod(GatePrefixMethod));
                log.LogInfo(ScanGuardPlugin.Tag + "已挂判定门前缀: " + IlScan.Describe(gate) +
                            "（跳过: " + string.Join(", ", BlockedKinds) + "）");
                return true;
            }
            catch (Exception e)
            {
                log.LogError(ScanGuardPlugin.Tag + "patch 判定门失败: " + e.Message);
                return false;
            }
        }

        private static bool PatchSkip(Harmony harmony, MethodBase method, ManualLogSource log)
        {
            var key = "skip|" + IlScan.Describe(method);
            if (!PatchedKeys.Add(key)) return false;

            try
            {
                harmony.Patch(method, prefix: new HarmonyMethod(SkipPrefixMethod));
                log.LogInfo(ScanGuardPlugin.Tag + "已中和发射点: " + IlScan.Describe(method));
                return true;
            }
            catch (Exception e)
            {
                log.LogError(ScanGuardPlugin.Tag + "patch " + IlScan.Describe(method) + " 失败: " + e.Message);
                return false;
            }
        }

        // ---------------------------------------------------------------- 开关字段

        private static int ClearRefuseSwitches(IEnumerable<Type> types, bool verbose, ManualLogSource log)
        {
            var count = 0;
            foreach (var type in types)
            {
                FieldInfo[] fields;
                try { fields = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
                catch { continue; }

                foreach (var field in fields)
                {
                    if (field.FieldType != typeof(bool)) continue;
                    if (field.IsLiteral) continue;
                    if (field.Name.IndexOf("REFUSE", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    bool value;
                    try { value = (bool)field.GetValue(null); }
                    catch { continue; }

                    if (!value)
                    {
                        if (verbose)
                            log.LogInfo(ScanGuardPlugin.Tag + field.DeclaringType?.Name + "." + field.Name + " 已经是 false");
                        continue;
                    }

                    try
                    {
                        field.SetValue(null, false);
                        count++;
                        log.LogInfo(ScanGuardPlugin.Tag + "开关置 false: " + field.DeclaringType?.Name + "." + field.Name);
                    }
                    catch (Exception e)
                    {
                        log.LogWarning(ScanGuardPlugin.Tag + "置 false 失败 " + field.Name + ": " + e.Message);
                    }
                }
            }

            if (count == 0 && verbose)
                log.LogInfo(ScanGuardPlugin.Tag + "没有需要置 false 的 REFUSE* 开关");

            return count;
        }

        // ---------------------------------------------------------------- 暴力模式

        /// <summary>
        /// 开关字段找不到时的兜底：扫描器/加载器里判断「这个能力还能不能用」的函数是
        /// <c>static bool IsRefused(string)</c>（模组菜单用它拦下声明了退休能力的模组），
        /// 按签名把它后缀改成 false。
        /// </summary>
        private static bool PatchCapabilityCheckFallback(Harmony harmony, IEnumerable<Type> types, ManualLogSource log)
        {
            var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            foreach (var type in types)
            {
                MethodInfo[] methods;
                try { methods = type.GetMethods(flags); }
                catch { continue; }

                foreach (var m in methods)
                {
                    if (m.Name != "IsRefused") continue;
                    if (m.ReturnType != typeof(bool)) continue;

                    var ps = m.GetParameters();
                    if (ps.Length != 1 || ps[0].ParameterType != typeof(string)) continue;

                    try
                    {
                        harmony.Patch(m, postfix: new HarmonyMethod(RefusedPostfixMethod));
                        log.LogInfo(ScanGuardPlugin.Tag + "兜底 patch 能力检查: " + IlScan.Describe(m));
                        return true;
                    }
                    catch (Exception e)
                    {
                        log.LogWarning(ScanGuardPlugin.Tag + "兜底 patch " + IlScan.Describe(m) + " 失败: " + e.Message);
                    }
                }
            }

            return false;
        }

        private static bool ForceRefusedFalse(Harmony harmony, IEnumerable<Type> types, ManualLogSource log)
        {
            var flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            var target = types.FirstOrDefault(t =>
            {
                try { return t.GetField("HardFlags", flags) != null; }
                catch { return false; }
            });

            if (target == null)
            {
                log.LogWarning(ScanGuardPlugin.Tag + "没找到含 HardFlags 字段的扫描结果类型，ForceRefusedFalse 未生效");
                return false;
            }

            var getter = target.GetProperty("Refused", flags)?.GetGetMethod(true);
            if (getter == null)
            {
                log.LogWarning(ScanGuardPlugin.Tag + target.FullName + " 上没有 Refused 属性，ForceRefusedFalse 未生效");
                return false;
            }

            try
            {
                harmony.Patch(getter, postfix: new HarmonyMethod(RefusedPostfixMethod));
                log.LogWarning(ScanGuardPlugin.Tag + "暴力模式：已把 " + target.FullName + ".Refused 固定为 false（所有硬判定一起放过）");
                return true;
            }
            catch (Exception e)
            {
                log.LogError(ScanGuardPlugin.Tag + "patch Refused 失败: " + e.Message);
                return false;
            }
        }

        // ---------------------------------------------------------------- 工具

        private static List<Type> SafeGetTypes(Assembly assembly, ManualLogSource log)
        {
            try
            {
                return assembly.GetTypes().ToList();
            }
            catch (ReflectionTypeLoadException e)
            {
                log.LogWarning(ScanGuardPlugin.Tag + "部分类型加载失败，使用其中可用的 " +
                               (e.Types?.Count(t => t != null) ?? 0) + " 个");
                return e.Types?.Where(t => t != null).ToList() ?? new List<Type>();
            }
            catch (Exception e)
            {
                log.LogError(ScanGuardPlugin.Tag + "GetTypes 失败: " + e.Message);
                return new List<Type>();
            }
        }
    }
}
