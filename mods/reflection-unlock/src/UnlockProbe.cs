using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace ReflectionUnlock
{
    /// <summary>
    /// 「模组能否通过反射访问系统/引擎内部实现」的行为探针。
    /// 只看运行期结果，不去读加载器的状态字段（那些类型名在 GuardTypes 里，一引用就会被拒载）。
    /// </summary>
    internal static class UnlockProbe
    {
        private const BindingFlags All =
            BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.FlattenHierarchy;

        private sealed class Check
        {
            public string Name;
            public bool Ok;
            public string Detail;
        }

        public static void Run(string modId, ModLog log)
        {
            var checks = new List<Check>
            {
                ExternalTypeResolution(),
                EngineInternalField(),
                EngineInternalMethod(),
                SystemInternalMembers(),
                DelegateBinding(),
            };

            int ok = checks.Count(c => c.Ok);
            var sb = new StringBuilder();
            sb.AppendLine("ReflectionUnlock 能力探针 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("组件版本 " + ReflectionUnlockMod.Version);
            sb.AppendLine();
            foreach (var c in checks)
                sb.AppendLine((c.Ok ? "[OK]   " : "[FAIL] ") + c.Name + " —— " + c.Detail);
            sb.AppendLine();
            sb.AppendLine("说明：");
            sb.AppendLine("  [FAIL] 说明加载器仍在硬拒 reflection-external（或引擎版本换了内部成员名）。");
            sb.AppendLine("  修复：退出游戏后运行 tools/ReflectionUnlock.Patcher（默认 --mode reflection）。");

            var text = sb.ToString();
            log.Log(ReflectionUnlockMod.LogPrefix + "probe " + ok + "/" + checks.Count + " passed");
            foreach (var c in checks.Where(x => !x.Ok))
                log.Warning(ReflectionUnlockMod.LogPrefix + "probe FAIL: " + c.Name + " —— " + c.Detail);

            try
            {
                ModHelper.WriteModDataFileText(modId, "probe.txt", text);
                log.Log(ReflectionUnlockMod.LogPrefix + "probe report -> " + ModHelper.GetModDataFolder(modId) + "\\probe.txt");
            }
            catch (Exception e)
            {
                log.Warning(ReflectionUnlockMod.LogPrefix + "write report failed: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ checks

        private static Check ExternalTypeResolution()
        {
            var c = new Check { Name = "按程序集名解析外部类型" };
            try
            {
                var unity = Type.GetType("UnityEngine.Object, UnityEngine.CoreModule", false);
                var proc = Type.GetType("System.Diagnostics.Process, System", false);
                c.Ok = unity != null && proc != null;
                c.Detail = "UnityEngine.Object=" + (unity != null) + ", System.Diagnostics.Process=" + (proc != null);
            }
            catch (Exception e)
            {
                c.Detail = e.GetType().Name + ": " + e.Message;
            }
            return c;
        }

        private static Check EngineInternalField()
        {
            var c = new Check { Name = "读取引擎类型的私有字段元数据" };
            try
            {
                var t = Type.GetType("UnityEngine.Object, UnityEngine.CoreModule", false);
                if (t == null) { c.Detail = "UnityEngine.Object 解析失败"; return c; }

                var f = t.GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? t.GetField("m_InstanceID", BindingFlags.Instance | BindingFlags.NonPublic);

                c.Ok = f != null;
                c.Detail = f == null
                    ? "没找到 m_CachedPtr / m_InstanceID（引擎内部字段被改名或被裁剪）"
                    : "unity=" + t.FullName + "." + f.Name + " : " + f.FieldType.Name;
            }
            catch (Exception e)
            {
                c.Detail = e.GetType().Name + ": " + e.Message;
            }
            return c;
        }

        private static Check EngineInternalMethod()
        {
            var c = new Check { Name = "解析引擎类型的非公开方法" };
            try
            {
                var t = Type.GetType("UnityEngine.Object, UnityEngine.CoreModule", false);
                if (t == null) { c.Detail = "UnityEngine.Object 解析失败"; return c; }

                var m = t.GetMethod("CompareBaseObjects", BindingFlags.Static | BindingFlags.NonPublic)
                        ?? t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic).FirstOrDefault();

                c.Ok = m != null;
                c.Detail = m == null ? "没有可用非公开静态方法" : t.Name + "." + m.Name + "(" + m.GetParameters().Length + " args)";
            }
            catch (Exception e)
            {
                c.Detail = e.GetType().Name + ": " + e.Message;
            }
            return c;
        }

        private static Check SystemInternalMembers()
        {
            var c = new Check { Name = "枚举系统程序集的非公开成员" };
            try
            {
                var env = typeof(Environment);
                var privates = env.GetMethods(BindingFlags.Static | BindingFlags.NonPublic);
                var fields = env.GetFields(BindingFlags.Static | BindingFlags.NonPublic);

                c.Ok = privates.Length > 0 || fields.Length > 0;
                c.Detail = env.FullName + " 非公开静态方法 " + privates.Length + " 个 / 字段 " + fields.Length + " 个";
            }
            catch (Exception e)
            {
                c.Detail = e.GetType().Name + ": " + e.Message;
            }
            return c;
        }

        private static Check DelegateBinding()
        {
            var c = new Check { Name = "把非公开方法绑定成委托（绕开 MethodInfo.Invoke）" };
            try
            {
                var env = typeof(Environment);
                var m = env.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                           .FirstOrDefault(x => x.Name == "GetResourceString"
                                                && x.ReturnType == typeof(string)
                                                && x.GetParameters().Length == 1
                                                && x.GetParameters()[0].ParameterType == typeof(string));

                if (m == null)
                {
                    c.Ok = true;
                    c.Detail = "跳过：运行时没有 Environment.GetResourceString(string)";
                    return c;
                }

                var fn = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), m);
                var value = fn("Environment_Exit");
                c.Ok = value != null;
                c.Detail = "Environment." + m.Name + "(\"Environment_Exit\") = \"" + value + "\"";
            }
            catch (Exception e)
            {
                c.Detail = e.GetType().Name + ": " + e.Message;
            }
            return c;
        }
    }
}
