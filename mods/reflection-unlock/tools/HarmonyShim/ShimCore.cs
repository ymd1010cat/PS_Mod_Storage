using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DseCecil;
using DseCecil.Cil;

namespace HarmonyShim
{
    /// <summary>真正碰 Cecil 的部分（和 Program 分开，保证 AssemblyResolve 钩子先装上）。</summary>
    internal static class ShimCore
    {
        private const string AccessToolsType = "HarmonyLib.AccessTools";

        public static int Apply(string harmony, string managed, bool dryRun)
        {
            byte[] raw = File.ReadAllBytes(harmony);
            using (var ms = new MemoryStream(raw, writable: false))
            using (var asm = AssemblyDefinition.ReadAssembly(ms, ReaderParams(managed, harmony)))
            {
                var module = asm.MainModule;
                var accessTools = FindType(module, AccessToolsType);
                if (accessTools == null)
                {
                    Console.Error.WriteLine("[x] 找不到类型 " + AccessToolsType);
                    return 4;
                }

                var added = 0;
                added += EnsureStringOverload(module, accessTools, "Field", "System.Reflection.FieldInfo");
                added += EnsureStringOverload(module, accessTools, "Property", "System.Reflection.PropertyInfo");

                if (added == 0)
                {
                    Console.WriteLine("[=] 两个字符串重载都已存在，无需改动");
                    return Verify(harmony, managed);
                }

                if (dryRun)
                {
                    Console.WriteLine("[dry-run] 未落盘");
                    return 0;
                }

                var tmp = harmony + ".shim";
                if (File.Exists(tmp)) File.Delete(tmp);
                asm.Write(tmp, new WriterParameters { WriteSymbols = false });

                var backup = harmony + ".orig-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(harmony, backup, false);
                Console.WriteLine("[+] 备份: " + backup);

                try
                {
                    File.Replace(tmp, harmony, null);
                }
                catch (Exception e)
                {
                    Console.WriteLine("[!] File.Replace 失败（" + e.GetType().Name + "），改用写入后覆盖");
                    File.Copy(tmp, harmony, true);
                }
                if (File.Exists(tmp)) File.Delete(tmp);
                Console.WriteLine("[+] 已写入 " + added + " 个方法: " + harmony);
            }

            return Verify(harmony, managed);
        }

        public static int Verify(string harmony, string managed)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(harmony), writable: false))
            using (var asm = AssemblyDefinition.ReadAssembly(ms, ReaderParams(managed, harmony)))
            {
                var at = FindType(asm.MainModule, AccessToolsType);
                var f = at?.Methods.FirstOrDefault(m => m.Name == "Field" && IsStringOnly(m));
                var p = at?.Methods.FirstOrDefault(m => m.Name == "Property" && IsStringOnly(m));

                Console.WriteLine();
                Console.WriteLine("== 校验 ==");
                Console.WriteLine((f != null ? "  [已存在] " : "  [缺失]  ") + "AccessTools.Field(string)");
                Console.WriteLine((p != null ? "  [已存在] " : "  [缺失]  ") + "AccessTools.Property(string)");
                return f != null && p != null ? 0 : 5;
            }
        }

        public static int Restore(string harmony)
        {
            var dir = Path.GetDirectoryName(harmony);
            var name = Path.GetFileName(harmony);
            var backup = Directory.GetFiles(dir, name + ".orig-*")
                                  .OrderByDescending(p => p, StringComparer.Ordinal)
                                  .FirstOrDefault();
            if (backup == null)
            {
                Console.Error.WriteLine("[x] 没有找到备份 " + name + ".orig-*");
                return 5;
            }

            File.Copy(backup, harmony, true);
            Console.WriteLine("[+] 已从备份还原: " + backup);
            return 0;
        }

        // ---------------------------------------------------------------- 注入

        private static int EnsureStringOverload(ModuleDefinition module, TypeDefinition accessTools, string name, string returnTypeFullName)
        {
            if (accessTools.Methods.Any(m => m.Name == name && IsStringOnly(m)))
            {
                Console.WriteLine("[=] 已存在: AccessTools." + name + "(string)");
                return 0;
            }

            var typeByName = accessTools.Methods.FirstOrDefault(m =>
                m.Name == "TypeByName" && m.IsStatic && m.Parameters.Count == 1 &&
                m.Parameters[0].ParameterType.FullName == "System.String");
            if (typeByName == null)
                throw new InvalidOperationException("AccessTools.TypeByName(string) 不存在，2.9 结构变了");

            var twoArg = accessTools.Methods.FirstOrDefault(m =>
                m.Name == name && m.IsStatic && m.Parameters.Count == 2 &&
                m.Parameters[0].ParameterType.FullName == "System.Type" &&
                m.Parameters[1].ParameterType.FullName == "System.String");
            if (twoArg == null)
                throw new InvalidOperationException("AccessTools." + name + "(Type,string) 不存在，2.9 结构变了");

            var method = new MethodDefinition(name,
                MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
                module.ImportReference(ResolveType(module, returnTypeFullName)));
            method.Parameters.Add(new ParameterDefinition("typeColonMember", ParameterAttributes.None, module.TypeSystem.String));
            accessTools.Methods.Add(method);

            method.Body = new MethodBody(method);
            var body = method.Body;
            body.InitLocals = true;
            body.MaxStackSize = 4;
            body.Variables.Add(new VariableDefinition(module.TypeSystem.Int32));
            body.Variables.Add(new VariableDefinition(module.ImportReference(ResolveType(module, "System.Type"))));

            var il = body.GetILProcessor();
            var str = module.TypeSystem.String;

            var lastIndexOfChar = new MethodReference("LastIndexOf", module.TypeSystem.Int32, str) { HasThis = true };
            lastIndexOfChar.Parameters.Add(new ParameterDefinition(module.TypeSystem.Char));

            var substring2 = new MethodReference("Substring", str, str) { HasThis = true };
            substring2.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));
            substring2.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));

            var substring1 = new MethodReference("Substring", str, str) { HasThis = true };
            substring1.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));

            // ---- 等价 C# ----
            // var idx = s.LastIndexOf(':');
            // if (idx < 0) idx = s.LastIndexOf('.');
            // if (idx < 0) return null;
            // var t = TypeByName(s.Substring(0, idx));
            // if (t == null) return null;
            // return <Name>(t, s.Substring(idx + 1));

            var haveSeparator = Instruction.Create(OpCodes.Ldloc_0);
            var okIndex = Instruction.Create(OpCodes.Ldarg_0);
            var callMemberLookup = Instruction.Create(OpCodes.Ldloc_1);

            il.Append(Instruction.Create(OpCodes.Ldarg_0));
            il.Append(Instruction.Create(OpCodes.Ldc_I4_S, (sbyte)':'));
            il.Append(Instruction.Create(OpCodes.Callvirt, lastIndexOfChar));
            il.Append(Instruction.Create(OpCodes.Stloc_0));

            il.Append(Instruction.Create(OpCodes.Ldloc_0));
            il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
            il.Append(Instruction.Create(OpCodes.Bge_S, haveSeparator));
            il.Append(Instruction.Create(OpCodes.Ldarg_0));
            il.Append(Instruction.Create(OpCodes.Ldc_I4_S, (sbyte)'.'));
            il.Append(Instruction.Create(OpCodes.Callvirt, lastIndexOfChar));
            il.Append(Instruction.Create(OpCodes.Stloc_0));

            il.Append(haveSeparator);
            il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
            il.Append(Instruction.Create(OpCodes.Bge_S, okIndex));
            il.Append(Instruction.Create(OpCodes.Ldnull));
            il.Append(Instruction.Create(OpCodes.Ret));

            il.Append(okIndex);
            il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
            il.Append(Instruction.Create(OpCodes.Ldloc_0));
            il.Append(Instruction.Create(OpCodes.Callvirt, substring2));
            il.Append(Instruction.Create(OpCodes.Call, typeByName));
            il.Append(Instruction.Create(OpCodes.Stloc_1));

            il.Append(Instruction.Create(OpCodes.Ldloc_1));
            il.Append(Instruction.Create(OpCodes.Brtrue_S, callMemberLookup));
            il.Append(Instruction.Create(OpCodes.Ldnull));
            il.Append(Instruction.Create(OpCodes.Ret));

            il.Append(callMemberLookup);
            il.Append(Instruction.Create(OpCodes.Ldarg_0));
            il.Append(Instruction.Create(OpCodes.Ldloc_0));
            il.Append(Instruction.Create(OpCodes.Ldc_I4_1));
            il.Append(Instruction.Create(OpCodes.Add));
            il.Append(Instruction.Create(OpCodes.Callvirt, substring1));
            il.Append(Instruction.Create(OpCodes.Call, twoArg));
            il.Append(Instruction.Create(OpCodes.Ret));

            Console.WriteLine("[+] 注入 AccessTools." + name + "(string)");
            return 1;
        }

        // ---------------------------------------------------------------- 工具

        private static ReaderParameters ReaderParams(string managed, string harmony)
        {
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(managed);
            resolver.AddSearchDirectory(Path.GetDirectoryName(harmony));
            return new ReaderParameters
            {
                AssemblyResolver = resolver,
                ReadingMode = ReadingMode.Immediate,
                InMemory = true,
            };
        }

        private static bool IsStringOnly(MethodDefinition m) =>
            m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String";

        private static TypeDefinition FindType(ModuleDefinition module, string fullName)
        {
            var stack = new Stack<TypeDefinition>(module.Types);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                if (t.FullName == fullName) return t;
                foreach (var n in t.NestedTypes) stack.Push(n);
            }
            return null;
        }

        private static TypeReference ResolveType(ModuleDefinition module, string fullName)
        {
            var hit = module.GetType(fullName);
            if (hit != null) return hit;

            foreach (var tr in module.GetTypeReferences())
                if (tr.FullName == fullName) return tr;

            var ns = fullName.Contains('.') ? fullName.Substring(0, fullName.LastIndexOf('.')) : string.Empty;
            var nm = fullName.Contains('.') ? fullName.Substring(fullName.LastIndexOf('.') + 1) : fullName;
            return new TypeReference(ns, nm, module, module.TypeSystem.CoreLibrary);
        }
    }
}
