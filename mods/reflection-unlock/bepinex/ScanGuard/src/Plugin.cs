using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace ScanGuard
{
    /// <summary>
    /// BepInEx 5 插件：在游戏自己的 ModLoader 跑扫描之前，把扫描器里「按能力名产出 finding」的发射点中和掉。
    ///
    /// 为什么能生效：BepInEx 的 Chainloader 在场景加载前就执行完了插件 Awake，
    /// 而游戏的 ModScanner 是第一个场景里的 MonoBehaviour，扫描发生在之后。
    ///
    /// 为什么不怕版本更新：这里不引用任何一个游戏类型，也不写死方法名。
    /// 判定依据是扫描器**自己的字符串常量**——它要按 "reflection-external" 分类，就必须在
    /// 发射方法里 ldstr 这个能力名。能力名是 manifest 协议的一部分，作者不会随便改。
    /// 于是「方法体以 ldarg.0 + ldstr "&lt;capability&gt;" 开头、返回 void、不是构造函数」就是发射点的稳定指纹。
    ///
    /// 本插件不改任何文件，不动 Assembly-CSharp.dll。
    /// </summary>
    [BepInPlugin(Guid, "ScanGuard", Version)]
    public sealed class ScanGuardPlugin : BaseUnityPlugin
    {
        public const string Guid = "local.ps.scanguard";
        public const string Version = "1.1.0";
        public const string Tag = "[ScanGuard] ";

        internal static ManualLogSource Log;

        private Harmony _harmony;
        private string[] _capabilities;
        private bool _clearSwitch;
        private bool _forceRefused;
        private bool _verbose;
        private bool _applied;

        private void Awake()
        {
            Log = Logger;

            var cfgCapabilities = Config.Bind(
                "1.General",
                "NeutralizeCapabilities",
                "reflection-external, native, dynamic-code, threads",
                "要中和的扫描能力，逗号分隔。命中后扫描器不再产出该能力的 finding，模组也就不会因为这条规则被拒载。" +
                "默认值是 0.46D 里 ModCapability.Retiring（被本次更新退休）的全部四项：" +
                "reflection-external / native / dynamic-code / threads。想回到最小改动就只留 reflection-external。");

            var cfgClearSwitch = Config.Bind(
                "1.General",
                "ClearUnscannableSwitch",
                true,
                "把扫描器里名字含 REFUSE 的静态 bool 开关置为 false。默认开。" +
                "这一项和 NeutralizeCapabilities 不是重复的：它同时决定 ModCapability.IsRefused，" +
                "关掉它之后，声明了这四项能力的模组在模组菜单里才不会显示 " +
                "'declares capabilities mods can no longer use' 并拒绝启用。");

            var cfgForceRefused = Config.Bind(
                "1.General",
                "ForceRefusedFalse",
                false,
                "暴力模式：让扫描结果对象的 Refused 属性恒为 false。" +
                "会把 stealer-strings / loader-target / payload-file 等硬判定一起放过，只在排查问题时开。");

            var cfgVerbose = Config.Bind("2.Debug", "Verbose", false, "打印所有候选项与被改写的字段。");

            _capabilities = (cfgCapabilities.Value ?? string.Empty)
                .Split(new[] { ',', ';', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            _clearSwitch = cfgClearSwitch.Value;
            _forceRefused = cfgForceRefused.Value;
            _verbose = cfgVerbose.Value;

            _harmony = new Harmony(Guid);

            Log.LogInfo(Tag + "v" + Version + " 启动，目标能力: " + (_capabilities.Length == 0 ? "<none>" : string.Join(", ", _capabilities)));

            if (!TryApply("Awake"))
            {
                // 极少数启动顺序下 Assembly-CSharp 还没被 Unity 载入，挂上钩子等它。
                AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
                Log.LogInfo(Tag + "Assembly-CSharp 尚未载入，已挂 AssemblyLoad 钩子");
            }
        }

        private void OnDestroy()
        {
            AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
            try { _harmony?.UnpatchSelf(); } catch { }
        }

        private void OnAssemblyLoad(object sender, AssemblyLoadEventArgs e)
        {
            if (_applied) return;
            if (e.LoadedAssembly == null) return;
            if (!string.Equals(e.LoadedAssembly.GetName().Name, "Assembly-CSharp", StringComparison.Ordinal)) return;

            AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
            TryApply("AssemblyLoad");
        }

        private bool TryApply(string stage)
        {
            Assembly game;
            try
            {
                game = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, "Assembly-CSharp", StringComparison.Ordinal));
            }
            catch (Exception e)
            {
                Log.LogError(Tag + "枚举程序集失败: " + e);
                return false;
            }

            if (game == null) return false;
            _applied = true;

            try
            {
                var report = CapabilityNeutralizer.Apply(_harmony, game, _capabilities, _clearSwitch, _forceRefused, _verbose, Log);
                Log.LogInfo(Tag + "(" + stage + ") " + report.Summary());
                if (report.PatchedMethods == 0)
                    Log.LogWarning(Tag + "没有中和任何发射点：游戏可能重构了扫描器，把 2.Debug.Verbose 打开后看 BepInEx/LogOutput.log");
            }
            catch (Exception e)
            {
                Log.LogError(Tag + "中和失败: " + e);
            }

            return true;
        }
    }
}
