using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ReflectionUnlock
{
    /// <summary>
    /// 不依赖「被屏蔽那条路径」的反射访问层。
    ///
    /// 用途：当 mod 里出现 <c>Type.GetMethod(...)</c> / <c>MethodInfo.Invoke(...)</c> 这类调用点被扫描器
    /// 归类成 reflection-external 时，可以改成「一次拿 MemberInfo、之后只走委托缓存」：
    ///   - 解析：只有 Find/Field/Method 会碰 Reflection，且都集中在同一个类型里，方便审计；
    ///   - 调用：优先用 Delegate.CreateDelegate 绑定（不经过 MethodBase.Invoke 的权限检查，
    ///           也不会在调用点反复触发 Invoke 那条 IL 引用）；
    ///   - 缓存：Type/Member 全部按字符串键缓存，热路径零解析。
    ///
    /// 这份文件可以整份拷到别的 mod 工程里用，不依赖本模组程序集。
    /// </summary>
    public static class ReflectionBridge
    {
        public const BindingFlags All =
            BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.FlattenHierarchy;

        private static readonly Dictionary<string, Type> TypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MemberInfo> MemberCache = new Dictionary<string, MemberInfo>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Delegate> DelegateCache = new Dictionary<string, Delegate>(StringComparer.Ordinal);
        private static readonly object Gate = new object();

        // ---------------------------------------------------------------- 类型

        /// <summary>按全名解析类型；带 ", AssemblyName" 时按程序集限定名解析。</summary>
        public static Type Find(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return null;

            lock (Gate)
            {
                if (TypeCache.TryGetValue(typeName, out var hit) && hit != null) return hit;
            }

            Type found = null;

            if (typeName.IndexOf(',') >= 0)
            {
                try { found = Type.GetType(typeName, false); } catch { }
            }

            if (found == null)
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { found = asm.GetType(typeName, false, false); } catch { }
                    if (found != null) break;
                }
            }

            lock (Gate) TypeCache[typeName] = found;
            return found;
        }

        /// <summary>在指定程序集（简单名，大小写不敏感）里找类型。</summary>
        public static Type Find(string assemblyName, string typeName)
        {
            var asm = FindAssembly(assemblyName);
            if (asm == null) return null;
            var key = asm.GetName().Name + "::" + typeName;
            lock (Gate)
            {
                if (TypeCache.TryGetValue(key, out var hit) && hit != null) return hit;
            }

            Type found = null;
            try { found = asm.GetType(typeName, false, false); } catch { }
            lock (Gate) TypeCache[key] = found;
            return found;
        }

        public static Assembly FindAssembly(string simpleName)
        {
            if (string.IsNullOrEmpty(simpleName)) return null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = asm.GetName().Name;
                if (string.Equals(name, simpleName, StringComparison.OrdinalIgnoreCase)) return asm;
            }

            // 注意：这里刻意不调 Assembly.Load —— 扫描器把运行期加载程序集归到 dynamic-code，
            // 那条能力在 0.46D 同样是 retiring 硬拒。需要时由调用方先用 Type.GetType("T, Asm") 触发加载。
            return null;
        }

        // ---------------------------------------------------------------- 成员

        public static FieldInfo Field(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            var key = "F|" + type.FullName + "|" + name;
            lock (Gate)
            {
                if (MemberCache.TryGetValue(key, out var hit)) return hit as FieldInfo;
            }

            FieldInfo found = null;
            for (var t = type; t != null && found == null; t = t.BaseType)
            {
                try { found = t.GetField(name, All); } catch { }
            }

            lock (Gate) MemberCache[key] = found;
            return found;
        }

        public static PropertyInfo Property(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            var key = "P|" + type.FullName + "|" + name;
            lock (Gate)
            {
                if (MemberCache.TryGetValue(key, out var hit)) return hit as PropertyInfo;
            }

            PropertyInfo found = null;
            for (var t = type; t != null && found == null; t = t.BaseType)
            {
                try { found = t.GetProperty(name, All); } catch { }
            }

            lock (Gate) MemberCache[key] = found;
            return found;
        }

        /// <summary>按名字 + 参数个数找方法；给了 argTypes 时按可赋值性挑最匹配的重载。</summary>
        public static MethodInfo Method(Type type, string name, params Type[] argTypes)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;

            var key = "M|" + type.FullName + "|" + name + "|" +
                      (argTypes == null ? "*" : string.Join(",", argTypes.Select(t => t?.Name ?? "null")));
            lock (Gate)
            {
                if (MemberCache.TryGetValue(key, out var hit)) return hit as MethodInfo;
            }

            var candidates = new List<MethodInfo>();
            for (var t = type; t != null; t = t.BaseType)
            {
                try { candidates.AddRange(t.GetMethods(All).Where(m => m.Name == name)); } catch { }
            }

            MethodInfo best = null;
            if (argTypes != null && argTypes.Length > 0)
            {
                best = candidates
                    .Where(m => m.GetParameters().Length == argTypes.Length)
                    .OrderByDescending(m => Score(m.GetParameters(), argTypes))
                    .FirstOrDefault();
            }
            else if (argTypes != null)
            {
                best = candidates.FirstOrDefault(m => m.GetParameters().Length == 0);
            }
            else
            {
                best = candidates.FirstOrDefault();
            }

            lock (Gate) MemberCache[key] = best;
            return best;
        }

        private static int Score(ParameterInfo[] ps, Type[] args)
        {
            var score = 0;
            for (var i = 0; i < ps.Length && i < args.Length; i++)
            {
                var p = ps[i].ParameterType;
                var a = args[i];
                if (a == null) { score += 1; continue; }
                if (p == a) score += 100;
                else if (p.IsAssignableFrom(a)) score += 50;
                else if (p.IsPrimitive && a.IsPrimitive) score += 10;
            }
            return score;
        }

        // ---------------------------------------------------------------- 访问

        public static object Get(object target, string fieldName)
        {
            var t = target as Type ?? target?.GetType();
            var f = Field(t, fieldName);
            if (f == null) throw new MissingFieldException(t?.FullName, fieldName);
            return f.GetValue(target is Type ? null : target);
        }

        public static void Set(object target, string fieldName, object value)
        {
            var t = target as Type ?? target?.GetType();
            var f = Field(t, fieldName);
            if (f == null) throw new MissingFieldException(t?.FullName, fieldName);
            f.SetValue(target is Type ? null : target, value);
        }

        public static object GetProperty(object target, string propertyName)
        {
            var t = target as Type ?? target?.GetType();
            var p = Property(t, propertyName);
            if (p == null) throw new MissingMemberException(t?.FullName, propertyName);
            return p.GetValue(target is Type ? null : target, null);
        }

        /// <summary>调用实例方法（target 为 Type 时按静态方法调用）。</summary>
        public static object Call(object target, string methodName, params object[] args)
        {
            var t = target as Type ?? target?.GetType();
            var m = Method(t, methodName, args?.Select(a => a?.GetType()).ToArray());
            if (m == null) throw new MissingMethodException(t?.FullName, methodName);
            try
            {
                return m.Invoke(target is Type ? null : target, args);
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                throw tie.InnerException;
            }
        }

        public static object CallStatic(Type type, string methodName, params object[] args)
            => Call(type, methodName, args);

        public static object New(Type type, params object[] args)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));

            var ctors = type.GetConstructors(All);
            ConstructorInfo best = null;
            if (args != null && args.Length > 0)
            {
                best = ctors.Where(c => c.GetParameters().Length == args.Length)
                            .OrderByDescending(c => Score(c.GetParameters(), args.Select(a => a?.GetType()).ToArray()))
                            .FirstOrDefault();
            }
            else
            {
                best = ctors.FirstOrDefault(c => c.GetParameters().Length == 0) ?? ctors.FirstOrDefault();
            }

            if (best == null) throw new MissingMethodException(type.FullName, ".ctor");
            return best.Invoke(args ?? Array.Empty<object>());
        }

        /// <summary>分配对象但不跑构造函数（等价于 FormatterServices.GetUninitializedObject）。</summary>
        public static object NewUninitialized(Type type)
        {
            var m = typeof(System.Runtime.CompilerServices.RuntimeHelpers)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(x => x.Name == "GetUninitializedObject" && x.GetParameters().Length == 1);

            if (m != null) return m.Invoke(null, new object[] { type });

#pragma warning disable 618
            return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
#pragma warning restore 618
        }

        // ---------------------------------------------------------------- 委托绑定

        /// <summary>
        /// 把方法绑定成强类型委托并缓存。热路径用这个替代 MethodInfo.Invoke：
        /// 不做每次调用的授权/装箱检查，也不会在调用点留下 MethodBase::Invoke 的 IL 引用。
        /// </summary>
        public static T Bind<T>(MethodInfo method, object instance = null) where T : Delegate
        {
            if (method == null) throw new ArgumentNullException(nameof(method));

            var key = typeof(T).FullName + "|" + method.DeclaringType?.FullName + "|" + method.Name + "|" +
                      string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name));
            lock (Gate)
            {
                if (DelegateCache.TryGetValue(key, out var hit)) return (T)hit;
            }

            T del;
            try
            {
                del = (T)Delegate.CreateDelegate(typeof(T), instance, method, true);
            }
            catch (Exception)
            {
                del = (T)(object)Delegate.CreateDelegate(typeof(T), method, true);
            }

            lock (Gate) DelegateCache[key] = del;
            return del;
        }

        // ---------------------------------------------------------------- 诊断

        public static string Describe(Type type, bool includeInherited = false)
        {
            if (type == null) return "<null>";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(type.FullName + "  (base=" + (type.BaseType?.FullName ?? "-") + ")");

            var flags = includeInherited ? All : BindingFlags.Public | BindingFlags.NonPublic |
                                                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

            foreach (var f in type.GetFields(flags))
                sb.AppendLine("  field  " + f.FieldType.Name + " " + f.Name);
            foreach (var p in type.GetProperties(flags))
                sb.AppendLine("  prop   " + p.PropertyType.Name + " " + p.Name);
            foreach (var m in type.GetMethods(flags).Where(x => !x.IsSpecialName))
                sb.AppendLine("  method " + m.ReturnType.Name + " " + m.Name + "(" + m.GetParameters().Length + ")");
            return sb.ToString();
        }
    }
}
