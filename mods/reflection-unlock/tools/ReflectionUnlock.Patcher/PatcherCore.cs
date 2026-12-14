using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DseCecil;
using DseCecil.Cil;

namespace ReflectionUnlock.Patcher
{
    /// <summary>
    /// 对 Assembly-CSharp.dll 做两处可选 IL 改写，用来恢复「模组通过反射访问系统/引擎内部实现」的能力。
    ///
    /// 原版 0.46D 的判定链（全部在 Assembly-CSharp.dll 里）：
    ///   ModScanner/Pass::ReflectionExternal(kind="reflection-external", location, target, allowCapability)
    ///     → ModScanner/Pass::Retiring(kind, location, target, newRule=false, allowCapability)
    ///        → if (ModCapability.Retiring.Contains(kind) &amp;&amp; ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES)
    ///             Pass::Hard(...)            ← 进 ModScanResult.HardFlags
    ///        → ModScanResult.Refused == (Error != null || HardFlags.Count > 0)
    ///        → ModLoader/TrustGate: Refused → State=Refused，模组不加载
    ///
    ///   ModCapability.Retiring = { reflection-external, native, dynamic-code, threads }
    ///   ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES 在 .cctor 里被硬编码为 true
    ///
    /// 所以只要
    ///   A) 让 ReflectionExternal 改走 Pass::Capability（记录能力但不进 HardFlags），或
    ///   B) 把 REFUSE_UNSCANNABLE_CAPABILITIES 置为 false，
    /// 被这条规则拒掉的模组就能正常加载。
    /// </summary>
    internal static class PatcherCore
    {
        private const string TypeScanner = "ModScanner";
        private const string TypePass = "ModScanner/Pass";
        private const string FieldRefuse = "REFUSE_UNSCANNABLE_CAPABILITIES";

        public static int Run(Options opt)
        {
            var target = opt.TargetAssembly;
            Console.WriteLine("== ReflectionUnlock.Patcher ==");
            Console.WriteLine("游戏目录  : " + opt.GameDir);
            Console.WriteLine("目标程序集: " + target);

            if (!File.Exists(target))
            {
                Console.Error.WriteLine("[x] 找不到 Assembly-CSharp.dll，检查 --game-dir 是否正确");
                return 3;
            }

            if (opt.Restore) return DoRestore(target);
            if (opt.Verify) return DoVerify(target);

            EnsureNotLocked(target);

            byte[] raw = File.ReadAllBytes(target);
            Console.WriteLine("文件大小  : " + raw.Length + " 字节，sha256=" + Sha256(raw).Substring(0, 16) + "…");

            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(opt.ManagedDir);
            resolver.AddSearchDirectory(Environment.CurrentDirectory);
            var readerParams = new ReaderParameters
            {
                AssemblyResolver = resolver,
                ReadingMode = ReadingMode.Immediate,
                InMemory = true,
            };

            int changed;
            using (var ms = new MemoryStream(raw, writable: false))
            using (var asm = Open(ms, readerParams))
            {
                var module = asm.MainModule;
                changed = opt.Mode == Modes.Unscannable
                    ? PatchUnscannable(module, opt.DryRun)
                    : PatchReflection(module, opt.DryRun);

                if (changed == 0)
                {
                    Console.WriteLine("[=] 目标已经是期望状态，什么都没改。");
                    return 0;
                }

                if (opt.DryRun)
                {
                    Console.WriteLine("[dry-run] 未写入磁盘。");
                    return 0;
                }

                var tmp = target + ".patched";
                if (File.Exists(tmp)) File.Delete(tmp);
                asm.Write(tmp, new WriterParameters { WriteSymbols = false });

                var backup = target + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(target, backup, false);
                Console.WriteLine("[+] 备份: " + backup);

                File.Copy(tmp, target, true);
                File.Delete(tmp);
                Console.WriteLine("[+] 已写入: " + target);
            }

            Console.WriteLine();
            Console.WriteLine("== 回读校验 ==");
            return VerifyState(target, requireMode: opt.Mode) ? 0 : 4;
        }

        // ---------------------------------------------------------------- 模式 A

        private static int PatchReflection(ModuleDefinition module, bool dryRun)
        {
            var pass = FindType(module, TypePass)
                       ?? throw new InvalidOperationException("找不到类型 " + TypePass + "（游戏是否又改了？）");

            var refl = pass.Methods.FirstOrDefault(m => m.Name == "ReflectionExternal");
            if (refl == null)
                throw new InvalidOperationException("找不到 " + TypePass + "::ReflectionExternal");

            var cap = pass.Methods.FirstOrDefault(m => m.Name == "Capability"
                                                       && m.Parameters.Count == 3
                                                       && m.Parameters.All(p => p.ParameterType.FullName == "System.String"));
            if (cap == null)
                throw new InvalidOperationException("找不到 " + TypePass + "::Capability(string,string,string)");

            if (IsReflectionAlreadyPatched(refl))
            {
                Console.WriteLine("[=] ReflectionExternal 已经是 Capability 直通状态。");
                return 0;
            }

            Console.WriteLine("---- 改写前: " + TypePass + "::ReflectionExternal ----");
            DumpIl(refl);

            var body = refl.Body;
            var il = body.Instructions;
            il.Clear();
            body.Variables.Clear();
            body.ExceptionHandlers.Clear();
            body.InitLocals = false;
            body.MaxStackSize = 8;

            // Pass::Capability(kind, location, target) —— 记录能力，不进 HardFlags
            il.Add(Instruction.Create(OpCodes.Ldarg_0));
            il.Add(Instruction.Create(OpCodes.Ldstr, "reflection-external"));
            il.Add(Instruction.Create(OpCodes.Ldarg_1));
            il.Add(Instruction.Create(OpCodes.Ldarg_2));
            il.Add(Instruction.Create(OpCodes.Call, cap));
            il.Add(Instruction.Create(OpCodes.Ret));

            Console.WriteLine();
            Console.WriteLine("---- 改写后 ----");
            DumpIl(refl);
            Console.WriteLine();
            Console.WriteLine("[+] reflection-external 不再进入 HardFlags（native / dynamic-code / threads 仍按原版拒绝）");
            return 1;
        }

        // ---------------------------------------------------------------- 模式 B

        private static int PatchUnscannable(ModuleDefinition module, bool dryRun)
        {
            var scanner = FindType(module, TypeScanner)
                          ?? throw new InvalidOperationException("找不到类型 " + TypeScanner);

            var cctor = scanner.Methods.FirstOrDefault(m => m.Name == ".cctor");
            if (cctor == null || !cctor.HasBody)
                throw new InvalidOperationException("找不到 " + TypeScanner + "::.cctor");

            var first = cctor.Body.Instructions[0];
            if (first.OpCode == OpCodes.Ldc_I4_0)
            {
                Console.WriteLine("[=] " + FieldRefuse + " 已经是 false。");
                return 0;
            }

            if (first.OpCode != OpCodes.Ldc_I4_1)
                throw new InvalidOperationException(
                    "ModScanner::.cctor 首条指令不是 ldc.i4.1（而是 " + first.OpCode + "），版本可能已变，先 --verify 再人工确认");

            Console.WriteLine("---- 改写前: " + TypeScanner + "::.cctor 前 2 条 ----");
            DumpIl(cctor, 2);

            first.OpCode = OpCodes.Ldc_I4_0;
            first.Operand = null;

            Console.WriteLine();
            Console.WriteLine("---- 改写后 ----");
            DumpIl(cctor, 2);
            Console.WriteLine();
            Console.WriteLine("[+] " + FieldRefuse + " = false：Retiring 的 4 项能力（reflection-external / native / dynamic-code / threads）改为 Pending，不再硬拒。");
            return 1;
        }

        // ---------------------------------------------------------------- 校验/还原

        private static int DoVerify(string target)
        {
            Console.WriteLine();
            Console.WriteLine("== 当前状态 ==");
            var ok = VerifyState(target, requireMode: null);
            return ok ? 0 : 0;
        }

        private static bool VerifyState(string target, string requireMode)
        {
            byte[] raw = File.ReadAllBytes(target);
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(target) ?? Environment.CurrentDirectory);

            using (var ms = new MemoryStream(raw, writable: false))
            using (var asm = Open(ms, new ReaderParameters
                   {
                       AssemblyResolver = resolver,
                       ReadingMode = ReadingMode.Immediate,
                       InMemory = true,
                   }))
            {
                var module = asm.MainModule;
                var pass = FindType(module, TypePass);
                var scanner = FindType(module, TypeScanner);

                bool reflPatched = false, unscPatched = false;

                var refl = pass?.Methods.FirstOrDefault(m => m.Name == "ReflectionExternal");
                if (refl != null) reflPatched = IsReflectionAlreadyPatched(refl);

                var cctor = scanner?.Methods.FirstOrDefault(m => m.Name == ".cctor");
                if (cctor != null && cctor.HasBody)
                    unscPatched = cctor.Body.Instructions[0].OpCode == OpCodes.Ldc_I4_0;

                Report("reflection-external 直通 (mode reflection)", reflPatched);
                Report(FieldRefuse + " = false (mode unscannable)", unscPatched);

                if (requireMode == Modes.Reflection) return reflPatched || unscPatched;
                if (requireMode == Modes.Unscannable) return unscPatched;
                return reflPatched || unscPatched;
            }
        }

        private static void Report(string what, bool ok)
        {
            Console.WriteLine((ok ? "  [已应用] " : "  [未应用] ") + what);
        }

        private static int DoRestore(string target)
        {
            var dir = Path.GetDirectoryName(target);
            var name = Path.GetFileName(target);
            var backups = Directory.GetFiles(dir, name + ".bak-*")
                                   .OrderByDescending(p => p, StringComparer.Ordinal)
                                   .ToList();
            if (backups.Count == 0)
            {
                Console.Error.WriteLine("[x] 没有找到备份 " + name + ".bak-*");
                return 5;
            }

            EnsureNotLocked(target);
            var latest = backups[0];
            File.Copy(latest, target, true);
            Console.WriteLine("[+] 已从备份还原: " + latest);
            return 0;
        }

        // ---------------------------------------------------------------- 工具

        private static void EnsureNotLocked(string path)
        {
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            catch (IOException e)
            {
                throw new IOException("目标文件被占用（游戏正在运行？先退出游戏）：" + e.Message, e);
            }
        }

        /// <summary>优先 Immediate 读取；解析不到引用程序集时退回 Deferred（属性/引用按需解析）。</summary>
        private static AssemblyDefinition Open(Stream stream, ReaderParameters immediate)
        {
            try
            {
                return AssemblyDefinition.ReadAssembly(stream, immediate);
            }
            catch (Exception e)
            {
                Console.WriteLine("[!] Immediate 读取失败（" + e.GetType().Name + "），退回 Deferred 模式");
                stream.Position = 0;
                return AssemblyDefinition.ReadAssembly(stream, new ReaderParameters
                {
                    AssemblyResolver = immediate.AssemblyResolver,
                    ReadingMode = ReadingMode.Deferred,
                    InMemory = true,
                });
            }
        }

        private static TypeDefinition FindType(ModuleDefinition module, string fullName)        {
            var stack = new Stack<TypeDefinition>(module.Types);
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                if (t.FullName == fullName) return t;
                foreach (var n in t.NestedTypes) stack.Push(n);
            }
            return null;
        }

        private static bool IsReflectionAlreadyPatched(MethodDefinition m)
        {
            if (m == null || !m.HasBody) return false;
            return m.Body.Instructions.Any(i =>
                (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
                && i.Operand is MethodReference mr
                && mr.Name == "Capability"
                && mr.DeclaringType?.Name == "Pass");
        }

        private static void DumpIl(MethodDefinition m, int limit = int.MaxValue)
        {
            if (m == null || !m.HasBody)
            {
                Console.WriteLine("  <无方法体>");
                return;
            }
            foreach (var ins in m.Body.Instructions.Take(limit))
                Console.WriteLine("  " + ins);
        }

        private static string Sha256(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
    }
}
