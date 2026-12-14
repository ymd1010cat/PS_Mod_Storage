using System;
using System.Collections.Generic;
using System.Reflection;

namespace ScanGuard
{
    /// <summary>
    /// 只读 IL 的小工具：不做完整反汇编，只找「方法体开头是不是 ldarg.0 + ldstr &lt;能力名&gt;」。
    ///
    /// 依据：0.46D 里所有能力发射点都是这个形状
    ///   Pass::ReflectionExternal(string,String,bool) { ldarg.0; ldstr "reflection-external"; ...; call Retiring(...); ret }
    ///   Pass::Native(...)                            { ldarg.0; ldstr "native"; ... }
    ///   Pass::DynamicCode(...)                       { ldarg.0; ldstr "dynamic-code"; ... }
    ///   还有一个 "threads" 的同形状发射点
    /// 而别的出现同名常量的地方都不长这样：
    ///   ModScanner::.cctor            → ldc.i4.s 10 / newarr / ... （数组初始化）
    ///   ModScanResult::get_UsesDeprecatedReflection → ldarg.0 / ldfld / ...
    /// 所以这个指纹既能命中发射点，又不会误伤静态构造和查询属性。
    /// </summary>
    internal static class IlScan
    {
        private const byte Ldarg0 = 0x02;
        private const byte Ldstr = 0x72;
        private const int UserStringTokenPrefix = 0x70000000;

        public static byte[] GetIl(MethodBase method)
        {
            try
            {
                var body = method.GetMethodBody();
                return body?.GetILAsByteArray();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>该方法是否是 <paramref name="capability"/> 的扫描发射点。</summary>
        public static bool IsCapabilityEmitter(MethodBase method, string capability)
        {
            if (method == null || method.IsAbstract || method.IsConstructor) return false;
            if (method.ContainsGenericParameters) return false;
            if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0) return false;

            var mi = method as MethodInfo;
            if (mi == null || mi.ReturnType != typeof(void)) return false;

            var il = GetIl(method);
            if (il == null || il.Length < 6) return false;

            var i = 0;
            if (il[0] == Ldarg0) i = 1;                      // 实例方法先 ldarg.0(this)
            if (i + 5 > il.Length) return false;
            if (il[i] != Ldstr) return false;

            var token = BitConverter.ToInt32(il, i + 1);
            if ((token & unchecked((int)0xFF000000)) != UserStringTokenPrefix) return false;

            string literal;
            try
            {
                literal = method.Module.ResolveString(token);
            }
            catch
            {
                return false;
            }

            return string.Equals(literal, capability, StringComparison.Ordinal);
        }

        /// <summary>方法体里出现过的所有用户字符串（仅用于 Verbose 诊断）。</summary>
        public static IEnumerable<string> UserStrings(MethodBase method)
        {
            var il = GetIl(method);
            if (il == null) yield break;

            for (var i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != Ldstr) continue;

                var token = BitConverter.ToInt32(il, i + 1);
                if ((token & unchecked((int)0xFF000000)) != UserStringTokenPrefix) continue;

                string literal = null;
                try { literal = method.Module.ResolveString(token); } catch { }
                if (literal != null) yield return literal;
            }
        }

        /// <summary>
        /// 取方法体里最后一个 call/callvirt 的被调用方。
        /// 发射点都是 `... call &lt;共用判定门&gt;; ret` 的形状，所以这就是判定门本身。
        /// </summary>
        public static MethodBase LastCallee(MethodBase method)
        {
            var il = GetIl(method);
            if (il == null) return null;

            for (var i = il.Length - 5; i >= 0; i--)
            {
                if (il[i] != 0x28 && il[i] != 0x6F) continue;              // call / callvirt

                var token = BitConverter.ToInt32(il, i + 1);
                var table = token & unchecked((int)0xFF000000);
                if (table != 0x06000000 && table != 0x0A000000) continue;   // MethodDef / MemberRef

                try
                {
                    var args = method.DeclaringType?.GetGenericArguments();
                    return method.Module.ResolveMethod(token, args, null);
                }
                catch
                {
                    return null;
                }
            }

            return null;
        }

        public static string Describe(MethodBase method)
        {
            if (method == null) return "<null>";
            var ps = method.GetParameters();
            var names = new string[ps.Length];
            for (var i = 0; i < ps.Length; i++) names[i] = ps[i].ParameterType.Name;
            return method.DeclaringType?.FullName + "::" + method.Name + "(" + string.Join(",", names) + ")";
        }
    }
}
