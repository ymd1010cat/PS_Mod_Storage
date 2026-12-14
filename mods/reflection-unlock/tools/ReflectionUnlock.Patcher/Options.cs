using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ReflectionUnlock.Patcher
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

            Options opt;
            try
            {
                opt = Options.Parse(args);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("参数错误: " + e.Message);
                Options.PrintUsage();
                return 2;
            }

            if (opt.Help)
            {
                Options.PrintUsage();
                return 0;
            }

            // DseCecil 只在运行时从游戏目录加载，避免把 370KB 的 Cecil 拷进仓库。
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                var simple = new AssemblyName(e.Name).Name;
                if (!string.Equals(simple, "DseCecil", StringComparison.OrdinalIgnoreCase))
                    return null;
                var managed = opt.ManagedDir;
                if (string.IsNullOrEmpty(managed))
                    return null;
                var path = Path.Combine(managed, "DseCecil.dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };

            try
            {
                return PatcherCore.Run(opt);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("[x] 失败: " + e.GetType().Name + ": " + e.Message);
                Console.Error.WriteLine(e.StackTrace);
                return 1;
            }
        }
    }

    internal sealed class Options
    {
        public string GameDir;
        public string Mode = Modes.Reflection;
        public bool DryRun;
        public bool Help;
        public bool Restore;
        public bool Verify;

        public string ManagedDir =>
            string.IsNullOrEmpty(GameDir) ? null : Path.Combine(GameDir, "Probably Stolen_Data", "Managed");

        public string TargetAssembly =>
            ManagedDir == null ? null : Path.Combine(ManagedDir, "Assembly-CSharp.dll");

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                var a = args[i];
                switch (a)
                {
                    case "-h":
                    case "--help":
                        o.Help = true;
                        break;
                    case "--game-dir":
                        o.GameDir = RequireValue(args, ref i, a);
                        break;
                    case "--mode":
                        o.Mode = RequireValue(args, ref i, a).ToLowerInvariant();
                        if (o.Mode != Modes.Reflection && o.Mode != Modes.Unscannable)
                            throw new ArgumentException("--mode 只能是 reflection 或 unscannable");
                        break;
                    case "--dry-run":
                        o.DryRun = true;
                        break;
                    case "--restore":
                        o.Restore = true;
                        break;
                    case "--verify":
                        o.Verify = true;
                        break;
                    default:
                        throw new ArgumentException("未知参数 " + a);
                }
            }

            if (string.IsNullOrEmpty(o.GameDir))
                o.GameDir = Environment.GetEnvironmentVariable("PS_GAME_DIR");

            if (string.IsNullOrEmpty(o.GameDir))
                o.GameDir = @"D:\SteamLibrary\steamapps\common\Probably Stolen";

            o.GameDir = Path.GetFullPath(o.GameDir);
            return o;
        }

        private static string RequireValue(string[] args, ref int i, string flag)
        {
            if (i + 1 >= args.Length) throw new ArgumentException(flag + " 缺少取值");
            return args[++i];
        }

        public static void PrintUsage()
        {
            Console.WriteLine(@"ReflectionUnlock.Patcher —— 恢复 Probably Stolen 模组的 reflection-external 能力

用法:
  ReflectionUnlock.Patcher [--game-dir <游戏目录>] [--mode reflection|unscannable] [--dry-run]
  ReflectionUnlock.Patcher [--game-dir <游戏目录>] --verify
  ReflectionUnlock.Patcher [--game-dir <游戏目录>] --restore

模式:
  reflection   (默认) 只放开 reflection-external：把 ModScanner/Pass::ReflectionExternal
               改写成记录「已检测到该能力」而不是走 Retiring 的硬拒绝分支。
               native / dynamic-code / threads 仍然按原版拒绝。
  unscannable 关闭扫描器的统一开关 ModScanner.REFUSE_UNSCANNABLE_CAPABILITIES，
               一次性放开 reflection-external + native + dynamic-code + threads。

其它:
  --dry-run   只打印将要改写的 IL，不落盘
  --verify    只读检查当前 Assembly-CSharp.dll 的补丁状态
  --restore   用最近的 .bak-<时间戳> 备份还原

环境变量:
  PS_GAME_DIR  未给 --game-dir 时使用");
        }
    }

    internal static class Modes
    {
        public const string Reflection = "reflection";
        public const string Unscannable = "unscannable";
    }
}
