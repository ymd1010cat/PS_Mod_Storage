using System;
using System.IO;
using System.Reflection;

namespace HarmonyShim
{
    /// <summary>
    /// 给 BepInEx 自带的 HarmonyX 2.9 补回「字符串形态」的 AccessTools 重载。
    ///
    /// 背景：游戏本体在 Probably Stolen_Data\Managed\0Harmony.dll 里自带了一份 HarmonyX（asm 版本 2.4.2.0，
    /// 代码比 BepInEx 5.4.23 的 2.9 还新），游戏模组都是对着那份编译的，会调用
    ///   HarmonyLib.AccessTools::Field(string)      e.g. AccessTools.Field("Some.Thing:member")
    ///   HarmonyLib.AccessTools::Property(string)
    /// 一旦装了 BepInEx，它自己的 0Harmony（2.9）会在 preloader 阶段抢先加载并占住 "0Harmony" 这个简单名，
    /// 模组于是绑到 2.9 上 —— 而 2.9 里没有这两个字符串重载，于是：
    ///   MissingMethodException: Method not found: System.Reflection.FieldInfo HarmonyLib.AccessTools.Field(string)
    /// 模组的 Harmony patching / Init 直接失败（Module Forge / MachineFurnace 等都中招）。
    ///
    /// 这个工具的做法：往 BepInEx 的 0Harmony 里**新增**这两个方法（不删不改原有内容），
    /// 语义按字符串解析 `Type:member`（找不到冒号时退回最后一个 '.'），实现只调用 2.9 已有的
    /// AccessTools.TypeByName / AccessTools.Field(Type,string) / AccessTools.Property(Type,string)。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

            string harmony = null, gameDir = null;
            bool dryRun = false, verify = false, restore = false, help = false, selfTest = false;

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "-h":
                    case "--help":
                        help = true;
                        break;
                    case "--harmony":
                        harmony = args[++i];
                        break;
                    case "--game-dir":
                        gameDir = args[++i];
                        break;
                    case "--dry-run":
                        dryRun = true;
                        break;
                    case "--verify":
                        verify = true;
                        break;
                    case "--self-test":
                        selfTest = true;
                        break;
                    case "--restore":
                        restore = true;
                        break;
                    default:
                        Console.Error.WriteLine("未知参数 " + args[i]);
                        PrintUsage();
                        return 2;
                }
            }

            if (help)
            {
                PrintUsage();
                return 0;
            }

            gameDir ??= Environment.GetEnvironmentVariable("PS_GAME_DIR")
                        ?? @"D:\SteamLibrary\steamapps\common\Probably Stolen";
            harmony ??= Path.Combine(gameDir, "BepInEx", "core", "0Harmony.dll");
            var managed = Path.Combine(gameDir, "Probably Stolen_Data", "Managed");

            // DseCecil 只在运行时从游戏目录加载（Main 里不出现任何 Cecil 类型，否则 JIT 会先要程序集）
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                var simple = new AssemblyName(e.Name).Name;
                if (!string.Equals(simple, "DseCecil", StringComparison.OrdinalIgnoreCase)) return null;
                var path = Path.Combine(managed, "DseCecil.dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };

            Console.WriteLine("== HarmonyShim ==");
            Console.WriteLine("目标: " + harmony);

            if (!File.Exists(harmony))
            {
                Console.Error.WriteLine("[x] 找不到 " + harmony);
                return 3;
            }

            try
            {
                if (restore) return ShimCore.Restore(harmony);
                if (verify) return ShimCore.Verify(harmony, managed);
                if (selfTest) return SelfTest(harmony);

                // 只做一次可读性检查：真正的写权限由后面的写入动作暴露（部分环境下 Open+ReadWrite+Share.None 会被拒）
                using (new FileStream(harmony, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { }
                return ShimCore.Apply(harmony, managed, dryRun);
            }
            catch (IOException e)
            {
                Console.Error.WriteLine("[x] 文件被占用（游戏在跑？）：" + e.Message);
                return 3;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("[x] " + e.GetType().Name + ": " + e.Message);
                Console.Error.WriteLine(e.StackTrace);
                return 1;
            }
        }

        /// <summary>
        /// 把打完补丁的 0Harmony 真的加载起来跑一遍新方法，确认 IL 合法（比启动游戏快得多）。
        /// 需要能加载目标框架；加载不了就只报告"跳过"。
        /// </summary>
        private static int SelfTest(string harmony)
        {
            Console.WriteLine();
            Console.WriteLine("== 自检：实际调用新方法 ==");

            Assembly asm;
            try
            {
                asm = Assembly.LoadFrom(harmony);
            }
            catch (Exception e)
            {
                Console.WriteLine("  [跳过] 无法在当前运行时加载 " + Path.GetFileName(harmony) + ": " + e.GetType().Name);
                return 0;
            }

            var at = asm.GetType("HarmonyLib.AccessTools", false);
            if (at == null)
            {
                Console.Error.WriteLine("  [x] 找不到 HarmonyLib.AccessTools");
                return 4;
            }

            var field = at.GetMethod("Field", new[] { typeof(string) });
            var prop = at.GetMethod("Property", new[] { typeof(string) });
            if (field == null || prop == null)
            {
                Console.Error.WriteLine("  [x] 新方法没找到");
                return 5;
            }

            var failures = 0;

            void Check(string label, object got, bool wantNull)
            {
                var ok = wantNull ? got == null : got != null;
                Console.WriteLine((ok ? "  [OK]   " : "  [FAIL] ") + label + " => " + (got == null ? "<null>" : got.ToString()));
                if (!ok) failures++;
            }

            try
            {
                Check("Field(\"System.String:Empty\")", field.Invoke(null, new object[] { "System.String:Empty" }), false);
                Check("Field(\"System.String.Empty\")", field.Invoke(null, new object[] { "System.String.Empty" }), false);
                Check("Field(\"No.Such:Type\")", field.Invoke(null, new object[] { "No.Such:Type" }), true);
                Check("Property(\"System.String:Length\")", prop.Invoke(null, new object[] { "System.String:Length" }), false);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("  [x] 调用抛异常: " + (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message);
                return 6;
            }

            return failures == 0 ? 0 : 7;
        }

        private static void PrintUsage()
        {
            Console.WriteLine(@"HarmonyShim —— 给 BepInEx 的 0Harmony(2.9) 补回字符串形态的 AccessTools 重载

用法:
  HarmonyShim [--game-dir <游戏目录>] [--harmony <0Harmony.dll 路径>] [--dry-run]
  HarmonyShim [--game-dir <游戏目录>] --verify
  HarmonyShim [--game-dir <游戏目录>] --restore

为什么: 游戏自带的 Managed\0Harmony.dll 是更新的 HarmonyX(asm 2.4.2.0)，模组按它编译；
        BepInEx 的 core\0Harmony.dll 是 2.9，先加载并占用同名程序集，缺 AccessTools.Field(string)。");
        }
    }
}
