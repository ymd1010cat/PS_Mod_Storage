using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace MachineRealtime
{
    /// <summary>
    /// Content/machines.json 的反序列化结构。
    /// 用 Newtonsoft.Json（游戏自带 13.0）而不是 UnityEngine.JsonUtility：
    /// JsonUtility 对"非 public 类型 + 自定义类型数组"存在静默丢字段的情况
    /// （实测 0.46D 上 machines 数组被解析成空，导致规则 0 条）。
    /// </summary>
    [Serializable]
    internal sealed class RuleFile
    {
        public bool enabled = true;
        public float secondsPerCycle = 300f;
        public float globalSpeed = 1f;
        public bool simulateNightContext = true;   // 调用原版周期回调时把 isNightCycle 置 true（模拟结算上下文）
        public bool updateStolenOnCycle = true;    // 与原版 EndNight 对齐：先 StolenHelper.UpdateStolenItem
        public bool catchUpOnNight = false;        // 过夜时是否补一个周期（默认不补）
        public string batteryCheck = "auto";       // auto | always | never（电池槽检查策略）
        // 批量兼容：自动接管"带 machinery 标签 + 有夜间周期回调"的机器（含其它 Mod 加的机器）
        public bool autoCompatibility = true;
        // 自动接管的第三方机器是否强制"有电池槽就必须有电"（默认 true；没有电池槽的机器不受影响）
        public bool autoBatteryCheck = true;
        // 自动接管排除名单（支持结尾 * 通配）；默认排除售货机（其回调是真实售卖结算）
        public string[] autoExclude = new string[] { "vending_machine" };
        public MachineRule[] machines = new MachineRule[0];
    }

    [Serializable]
    internal sealed class MachineRule
    {
        public string id = "";
        public bool enabled = true;
        public float secondsPerCycle = 0f;         // 0 = 用全局值
        public float speed = 0f;                   // 0 = 用全局 speed

        /// <summary>运行时标记：该规则由自动兼容生成（不来自配置文件）。</summary>
        [JsonIgnore] public bool auto;

        /// <summary>支持结尾 * 的通配（例如 "printer*"）。</summary>
        public bool Matches(string identifier)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(identifier)) return false;
            if (id == identifier) return true;
            if (id.EndsWith("*", StringComparison.Ordinal))
            {
                string prefix = id.Substring(0, id.Length - 1);
                return identifier.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
    }

    /// <summary>
    /// 规则表：读 Content/machines.json。
    /// 注意：Mod 的 Init/OnEnable 早于加载器把本 mod 注册进 LoadedMod 列表，
    /// 那时 ModHelper.ReadModFileText 会报 "Unknown mod" —— 所以配置必须**延迟加载**：
    /// 由引擎/Tooltip 在运行期调用 EnsureLoaded()，失败则继续用内置默认并定时重试。
    /// </summary>
    internal sealed class RuleSet
    {
        public bool Enabled = true;
        public float DefaultSeconds = 300f;
        public float GlobalSpeed = 1f;
        public bool SimulateNightContext = true;
        public bool UpdateStolenOnCycle = true;
        public bool CatchUpOnNight = false;
        public BatteryPolicy BatteryCheck = BatteryPolicy.Auto;

        /// <summary>批量兼容开关：默认 true —— 自动接管"machinery 标签 + 有夜间周期回调"的机器。</summary>
        public bool AutoCompatibility = true;

        /// <summary>自动接管的第三方机器是否强制"有电池槽就必须有电"（默认 true）。</summary>
        public bool AutoBatteryCheck = true;

        /// <summary>自动接管排除名单（identifier，支持结尾 * 通配）。</summary>
        public readonly List<string> AutoExclude = new List<string> { "vending_machine" };

        /// <summary>ModConfig 里"一圈秒数"的覆盖值（&gt;0 时优先于 JSON 的全局 secondsPerCycle）。</summary>
        public float SecondsOverride = 0f;
        public readonly List<MachineRule> Rules = new List<MachineRule>();

        private readonly ModLog _log;
        private bool _loaded;
        private bool _warned;
        private int _failedAttempts;

        public RuleSet(ModLog log)
        {
            _log = log;
            // 内置默认：保证即使读不到配置文件也能工作（printer + furnace）
            ApplyDefaults(silent: true);
        }

        public bool IsLoaded { get { return _loaded; } }

        /// <summary>确保配置已加载；未就绪时返回 false（调用方本轮跳过）。约 20 秒都失败则退回默认。</summary>
        public bool EnsureLoaded()
        {
            if (_loaded) return true;

            try
            {
                string text = ModHelper.ReadModFileText(ModInfo.Id, "Content/machines.json");
                if (!string.IsNullOrEmpty(text))
                {
                    RuleFile file = JsonConvert.DeserializeObject<RuleFile>(text);
                    if (file != null)
                    {
                        Apply(file);
                        _loaded = true;
                        _log.Log(ModInfo.LogPrefix + "rules loaded: " + Rules.Count + " entr(ies) from "
                                 + text.Length + " chars, default " + DefaultSeconds
                                 + "s/cycle, globalSpeed=" + GlobalSpeed
                                 + (Enabled ? "" : " (globally disabled)"));
                        return true;
                    }
                }
                WarnOnce("Content/machines.json is empty or unparsable; keeping built-in defaults for now.");
            }
            catch (Exception e)
            {
                WarnOnce("read Content/machines.json failed (" + e.Message + "); will retry.");
            }

            _failedAttempts++;
            if (_failedAttempts >= 40)   // ~20 秒（引擎每帧调用，但计数按调用次数粗略估计）
            {
                _loaded = true;
                _log.Warning(ModInfo.LogPrefix + "config never became readable; using built-in defaults (printer, furnace).");
            }
            return _loaded;
        }

        /// <summary>调试命令用：强制重新读配置。</summary>
        public void Reload()
        {
            _loaded = false;
            _warned = false;
            _failedAttempts = 0;
            if (EnsureLoaded())
            {
                _log.Log(ModInfo.LogPrefix + "rules reloaded: " + Rules.Count + " entr(ies)");
            }
            else
            {
                _log.Warning(ModInfo.LogPrefix + "rules reload failed (content not readable yet)");
            }
        }

        private void WarnOnce(string message)
        {
            if (_warned) return;
            _warned = true;
            _log.Warning(ModInfo.LogPrefix + message);
        }

        private void Apply(RuleFile file)
        {
            Enabled = file.enabled;
            DefaultSeconds = file.secondsPerCycle > 0.1f ? file.secondsPerCycle : 300f;
            GlobalSpeed = file.globalSpeed > 0.01f ? file.globalSpeed : 1f;
            SimulateNightContext = file.simulateNightContext;
            UpdateStolenOnCycle = file.updateStolenOnCycle;
            CatchUpOnNight = file.catchUpOnNight;
            BatteryCheck = ParseBatteryPolicy(file.batteryCheck);
            AutoCompatibility = file.autoCompatibility;
            AutoBatteryCheck = file.autoBatteryCheck;
            AutoExclude.Clear();
            if (file.autoExclude != null)
            {
                foreach (string s in file.autoExclude)
                {
                    if (!string.IsNullOrEmpty(s)) AutoExclude.Add(s.Trim());
                }
            }
            if (SecondsOverride > 0.1f) DefaultSeconds = SecondsOverride;

            Rules.Clear();
            if (file.machines != null)
            {
                foreach (MachineRule r in file.machines)
                {
                    if (r != null && !string.IsNullOrEmpty(r.id)) Rules.Add(r);
                }
            }
            if (Rules.Count == 0 && !AutoCompatibility)
            {
                _log.Warning(ModInfo.LogPrefix + "config has no machines and autoCompatibility is off; nothing will be driven.");
            }
            _log.Log(ModInfo.LogPrefix + "auto compatibility = " + AutoCompatibility
                     + (AutoExclude.Count > 0 ? ", exclude[" + string.Join(",", AutoExclude.ToArray()) + "]" : ""));
        }

        private static BatteryPolicy ParseBatteryPolicy(string value)
        {
            if (string.IsNullOrEmpty(value)) return BatteryPolicy.Auto;
            if (value.Equals("always", StringComparison.OrdinalIgnoreCase)) return BatteryPolicy.Always;
            if (value.Equals("never", StringComparison.OrdinalIgnoreCase)) return BatteryPolicy.Never;
            return BatteryPolicy.Auto;
        }

        private void ApplyDefaults(bool silent)
        {
            Rules.Clear();
            Rules.Add(new MachineRule { id = "printer*", enabled = true, secondsPerCycle = 0f });
            Rules.Add(new MachineRule { id = "furnace", enabled = true, secondsPerCycle = 0f });
            Enabled = true;
            DefaultSeconds = 300f;
            GlobalSpeed = 1f;
            SimulateNightContext = true;
            UpdateStolenOnCycle = true;
            CatchUpOnNight = false;
            BatteryCheck = BatteryPolicy.Auto;
            if (SecondsOverride > 0.1f) DefaultSeconds = SecondsOverride;
            if (!silent) _log.Log(ModInfo.LogPrefix + "using built-in default rules (printer*, furnace)");
        }

        public MachineRule Match(string identifier)
        {
            for (int i = 0; i < Rules.Count; i++)
            {
                MachineRule r = Rules[i];
                if (r != null && r.enabled && r.Matches(identifier)) return r;
            }
            return null;
        }

        /// <summary>显式规则匹配（含 enabled=false 的条目）——用于让配置文件里的"关闭"永久优先生效。</summary>
        public MachineRule ExplicitMatch(string identifier)
        {
            if (string.IsNullOrEmpty(identifier)) return null;
            for (int i = 0; i < Rules.Count; i++)
            {
                MachineRule r = Rules[i];
                if (r != null && !r.auto && r.Matches(identifier)) return r;
            }
            return null;
        }

        /// <summary>机器类物品判定：原版多数机器带 "machinery" 标签，但像"充能器(recharger)"只有
        /// "MACHINE" 物品类型标签。两者任一满足即视为机器，保证批量兼容能覆盖充能器。</summary>
        public static bool IsMachineLike(GameItem item)
        {
            if (item == null) return false;
            try { if (item.IsTag(Tags.Machinery)) return true; } catch (Exception) { }
            try { if (item.IsGameItemType("MACHINE")) return true; } catch (Exception) { }
            return false;
        }

        /// <summary>批量兼容：机器带 machinery 标签且有任意一段夜间周期回调，即视为"有工作方式"。</summary>
        public static bool HasCycleHandler(GameItem item)
        {
            if (item == null) return false;
            try
            {
                return item.onCycleEndEarlySlotItemFunc != null
                       || item.onCycleEndSlotItemFunc != null
                       || item.onCycleEndLateSlotItemFunc != null;
            }
            catch (Exception) { return false; }
        }

        /// <summary>identifier 是否在自动接管排除名单里（支持结尾 * 通配）。</summary>
        public bool IsAutoExcluded(string identifier)
        {
            if (string.IsNullOrEmpty(identifier)) return true;
            for (int i = 0; i < AutoExclude.Count; i++)
            {
                string pattern = AutoExclude[i];
                if (string.IsNullOrEmpty(pattern)) continue;
                if (pattern.EndsWith("*", StringComparison.Ordinal))
                {
                    if (identifier.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (string.Equals(pattern, identifier, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 解析某台机器最终用哪条规则：
        ///   ① 配置里有显式规则 → 用它（enabled=false 时返回 null，即持久化关闭）；
        ///   ② 否则若开启批量兼容、未排除、且有周期回调 → 自动生成一条规则；
        ///   ③ 都不满足 → null（不接管）。
        /// </summary>
        public MachineRule ResolveFor(GameItem item)
        {
            if (item == null) return null;
            string id = null;
            try { id = item.identifier; } catch (Exception) { }
            if (string.IsNullOrEmpty(id)) return null;

            MachineRule explicitRule = ExplicitMatch(id);
            if (explicitRule != null) return explicitRule.enabled ? explicitRule : null;

            if (!AutoCompatibility) return null;
            if (IsAutoExcluded(id)) return null;
            if (!HasCycleHandler(item)) return null;

            MachineRule existing = Match(id);
            if (existing != null) return existing;

            var rule = new MachineRule { id = id, enabled = true, secondsPerCycle = 0f, speed = 0f, auto = true };
            Rules.Add(rule);
            _log.Log(ModInfo.LogPrefix + "auto rule added: " + id + " (machinery tag + night cycle handler)");
            return rule;
        }

        public float SecondsOf(MachineRule rule)
        {
            if (rule != null && rule.secondsPerCycle > 0.1f) return rule.secondsPerCycle;
            return DefaultSeconds;
        }

        public float SpeedOf(MachineRule rule)
        {
            if (rule != null && rule.speed > 0.01f) return rule.speed;
            return GlobalSpeed;
        }
    }
}
