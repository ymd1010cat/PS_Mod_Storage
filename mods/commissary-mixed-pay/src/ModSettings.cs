using System;
using UnityEngine;

namespace CommissaryMixedPay
{
    /// <summary>
    /// 玩家设置（Mods 面板 → 本 mod → 齿轮）。
    /// 只有两项：启用开关 + 混合支付防抖毫秒。
    /// 刻意不做“混合支付上限”：原版 BuyItem 的硬门是 credits &lt; price 就直接 return，
    /// 任何上限都必须改 IL 才生效，违背本 mod 的纯净红线。
    /// </summary>
    internal sealed class ModSettings
    {
        internal const int DefaultDebounceMs = 100;
        internal const int MinDebounceMs = 0;
        internal const int MaxDebounceMs = 1000;

        private ConfigEntry<bool> _enabled;
        private ConfigEntry<int> _debounceMs;
        private bool _hooked;

        internal bool Enabled { get; private set; } = true;
        internal int DebounceMs { get; private set; } = DefaultDebounceMs;

        internal static ModSettings Create(ModManifest manifest)
        {
            ModSettings settings = new ModSettings();
            try
            {
                ModConfig config = ModConfig.For(ModInfo.Id);

                settings._enabled = config.Define(
                    "mixed_pay_enabled", true, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "cmp_opt_enabled", new object[0]),
                    () => ModHelper.GetLocalized(ModInfo.Id, "cmp_opt_enabled_tip", new object[0]),
                    false);

                settings._debounceMs = config.Define(
                    "debounce_ms", DefaultDebounceMs, ModInfo.DisplayName,
                    () => ModHelper.GetLocalized(ModInfo.Id, "cmp_opt_debounce", new object[0]),
                    (int?)MinDebounceMs, (int?)MaxDebounceMs,
                    () => ModHelper.GetLocalized(ModInfo.Id, "cmp_opt_debounce_tip", new object[0]),
                    false);

                settings.Read();
                settings.Hook();
            }
            catch (Exception e)
            {
                Debug.LogWarning(ModInfo.LogPrefix + "ModSettings.Create failed (defaults will be used): " + e);
            }
            return settings;
        }

        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            try { if (_enabled != null) _enabled.OnChanged += _ => Read(); } catch (Exception) { }
            try { if (_debounceMs != null) _debounceMs.OnChanged += _ => Read(); } catch (Exception) { }
        }

        private void Read()
        {
            try { Enabled = _enabled == null || _enabled.Value; }
            catch (Exception) { Enabled = true; }

            try
            {
                int ms = _debounceMs == null ? DefaultDebounceMs : _debounceMs.Value;
                if (ms < MinDebounceMs) ms = MinDebounceMs;
                if (ms > MaxDebounceMs) ms = MaxDebounceMs;
                DebounceMs = ms;
            }
            catch (Exception) { DebounceMs = DefaultDebounceMs; }
        }
    }
}
