using System;
using UnityEngine;

namespace MachineRealtime
{
    /// <summary>玩家设置项（Mods 面板 → 齿轮）。</summary>
    internal sealed class ModSettings
    {
        public ConfigEntry<bool> DumpOnLoad;
        public ConfigEntry<bool> IncludeAllTags;
        public ConfigEntry<int> MaxTagsPerMachine;
        public ConfigEntry<bool> ShowTooltip;
        public ConfigEntry<int> SecondsPerCycle;
        public ConfigEntry<bool> EngineEnabled;
        public ConfigEntry<bool> TestModeDisableCustomers;
        public ConfigEntry<bool> DifficultyScaling;
        public ConfigEntry<bool> MachinePauseButton;

        private bool _applied;
        private bool _engineApplied;

        public static ModSettings Create(ModManifest manifest)
        {
            var s = new ModSettings();
            try
            {
                ModConfig cfg = ModConfig.For(ModInfo.Id);
                s.DumpOnLoad = cfg.Define("dump_on_load", true, ModInfo.DisplayName,
                    () => "载入存档后 dump 机器清单", () => "关掉可减少日志体积；仍可用调试控制台手动 dump。", false);
                s.IncludeAllTags = cfg.Define("include_all_tags", true, ModInfo.DisplayName,
                    () => "dump 时包含全部标签", () => "关闭后只输出与机器/进度/电力相关的标签。", false);
                s.MaxTagsPerMachine = cfg.Define("max_tags_per_machine", 120, ModInfo.DisplayName,
                    () => "每台机器最多输出标签数", (int?)8, (int?)512, () => "调试用；过大可能让日志变长。", false);
                s.ShowTooltip = cfg.Define("show_tooltip", true, ModInfo.DisplayName,
                    () => "在机器 tooltip 显示实时进度条", () => "关闭后不注入任何 UI 文本。", true);
                s.SecondsPerCycle = cfg.Define("seconds_per_cycle", 300, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_seconds", new object[0]),
                    (int?)5, (int?)900,
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_seconds_tip", new object[0]), false);
                s.EngineEnabled = cfg.Define("engine_enabled", true, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_engine", new object[0]),
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_engine_tip", new object[0]), false);
                // 仅供 Debug 测试：关闭普通顾客生成，便于库存结算测试
                s.TestModeDisableCustomers = cfg.Define("test_disable_customers", false, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_test_customers", new object[0]),
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_test_customers_tip", new object[0]), false);
                s.DifficultyScaling = cfg.Define("difficulty_scaling", true, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_diffscale", new object[0]),
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_diffscale_tip", new object[0]), false);
                s.MachinePauseButton = cfg.Define("machine_pause_button", true, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_pausebutton", new object[0]),
                    () => ModHelper.GetLocalized(ModInfo.Id, "rt_opt_pausebutton_tip", new object[0]), false);
            }
            catch (Exception e)
            {
                Debug.LogWarning(ModInfo.LogPrefix + "ModSettings.Create failed (defaults will be used): " + e);
            }
            return s;
        }

        public bool GetDumpOnLoad()
        {
            try { return DumpOnLoad == null || DumpOnLoad.Value; } catch { return true; }
        }

        public bool GetIncludeAllTags()
        {
            try { return IncludeAllTags == null || IncludeAllTags.Value; } catch { return true; }
        }

        public int GetMaxTagsPerMachine()
        {
            try { return MaxTagsPerMachine == null ? 120 : MaxTagsPerMachine.Value; } catch { return 120; }
        }

        public bool GetShowTooltip()
        {
            try { return ShowTooltip == null || ShowTooltip.Value; } catch { return true; }
        }

        /// <summary>【仅供 Debug 测试】是否关闭普通顾客生成。</summary>
        public bool GetTestDisableCustomers()
        {
            try { return TestModeDisableCustomers != null && TestModeDisableCustomers.Value; } catch { return false; }
        }

        public bool GetMachinePauseButton()
        {
            try { return MachinePauseButton == null || MachinePauseButton.Value; } catch { return true; }
        }

        /// <summary>周期时间是否随难度增高（前两个难度始终不变）。</summary>
        public bool GetDifficultyScaling()
        {
            try { return DifficultyScaling == null || DifficultyScaling.Value; } catch { return true; }
        }

        public int GetSecondsPerCycle()
        {
            try { return SecondsPerCycle == null ? 300 : SecondsPerCycle.Value; } catch { return 300; }
        }

        public void SetSecondsPerCycle(int seconds)
        {
            try
            {
                if (SecondsPerCycle == null) return;
                SecondsPerCycle.Set(seconds);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 把"进度条一圈的秒数"接到规则表上：立即生效 + 玩家在 ModConfig 里改动时实时生效。
        /// 优先级：Content/machines.json 里单机 secondsPerCycle &gt; 这里的全局值 &gt; 内置默认 60。
        /// </summary>
        public void ApplyTo(RuleSet rules)
        {
            if (rules == null) return;
            try
            {
                int seconds = SecondsPerCycle == null ? 60 : SecondsPerCycle.Value;
                float clamped = ClampSeconds(seconds);
                rules.SecondsOverride = clamped;
                rules.DefaultSeconds = clamped;
                if (!_applied && SecondsPerCycle != null)
                {
                    _applied = true;
                    SecondsPerCycle.OnChanged += value =>
                    {
                        float v = ClampSeconds(value);
                        rules.SecondsOverride = v;
                        rules.DefaultSeconds = v;
                    };
                }
            }
            catch (Exception) { }
        }

        private static float ClampSeconds(int seconds)
        {
            if (seconds < 5) seconds = 5;
            if (seconds > 900) seconds = 900;
            return seconds;
        }

        /// <summary>引擎总开关（排查兼容问题时可直接在 Mods 面板关掉驱动）。</summary>
        public void ApplyTo(RealtimeEngine engine)
        {
            if (engine == null) return;
            try
            {
                engine.Enabled = EngineEnabled == null || EngineEnabled.Value;
                if (!_engineApplied && EngineEnabled != null)
                {
                    _engineApplied = true;
                    EngineEnabled.OnChanged += value => { engine.Enabled = value; };
                }
            }
            catch (Exception) { }
        }
    }
}
