using System;
using UnityEngine;

namespace WildeWaterTaps
{
    /// <summary>
    /// 水龙头每日水质：按"已解锁的最高水龙头等级"改写 StoreStation.StartDay 产出的
    /// todayRustwaterPurity（纯度 0~10000，/100 = 百分比）。
    ///
    /// 原版：地沟水 8000~8999、铁锈水 9000~9150（硬编码在 StoreStation.StartDay）。
    /// 本模组：基础水 9800~9899、优质水 9900~9989、纯水 9990~10000。
    /// 防御：若玩家连原版 RUSTWATER_TAP 都没解锁，直接放行，绝不改 todayGutterflowPurity。
    /// </summary>
    internal static class WaterQuality
    {
        public const int GhostMin = 9600;
        public const int GhostMax = 9699;
        public const int BasicMin = 9800;
        public const int BasicMax = 9899;
        public const int HighMin = 9900;
        public const int HighMax = 9989;
        public const int PureMin = 9990;
        public const int PureMax = 10000;

        public const int TierNone = 0;
        public const int TierGhost = 1;
        public const int TierBasic = 2;
        public const int TierHigh = 3;
        public const int TierPure = 4;

        /// <summary>当前配置是否允许高级水（优质水/纯水）。</summary>
        public static bool PremiumEnabled
        {
            get
            {
                try { return WildeWaterTapsMod.Instance != null && WildeWaterTapsMod.Instance.Config.EnablePremiumWater; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>返回已解锁的最高等级：0=没有我们的升级，1=幽灵水，2=基础水，3=优质水，4=纯水。</summary>
        public static int HighestTier()
        {
            if (PremiumEnabled && IsUnlocked(ModInfo.PureId)) return TierPure;
            if (PremiumEnabled && IsUnlocked(ModInfo.HighId)) return TierHigh;
            if (IsUnlocked(ModInfo.BasicId)) return TierBasic;
            if (IsUnlocked(ModInfo.GhostId)) return TierGhost;
            return TierNone;
        }

        private static bool IsUnlocked(string id)
        {
            try { return ModHelper.IsNetworkUpgradeUnlocked(id); }
            catch (Exception) { return false; }
        }

        /// <summary>StartDay Postfix 与升级解锁时调用：按最高等级改写当天水质。</summary>
        public static void Apply(StoreStation station)
        {
            try
            {
                if (station == null) return;

                // 防御：原版没解锁铁锈水时水龙头走 todayGutterflowPurity，此时不动任何值。
                if (!IsUnlocked(ModInfo.VanillaRustWaterId)) return;

                int tier = HighestTier();
                if (tier == TierNone) return;   // 只有原版铁锈水：保持原版 9000~9150

                int before = station.todayRustwaterPurity;
                int value;
                switch (tier)
                {
                    case TierPure:
                        value = RNG.GetRandomInt(PureMin, PureMax);
                        break;
                    case TierHigh:
                        value = RNG.GetRandomInt(HighMin, HighMax);
                        break;
                    case TierBasic:
                        value = RNG.GetRandomInt(BasicMin, BasicMax);
                        break;
                    case TierGhost:
                        value = RNG.GetRandomInt(GhostMin, GhostMax);
                        break;
                    default:
                        return;
                }
                station.todayRustwaterPurity = value;

                WildeWaterTapsMod mod = WildeWaterTapsMod.Instance;
                mod?.Log?.Log(ModInfo.LogPrefix + "daily tap purity tier=" + tier
                              + " : " + before + " -> " + value);
            }
            catch (Exception e)
            {
                WildeWaterTapsMod.Instance?.Log?.Warning(ModInfo.LogPrefix + "apply daily purity failed: " + e.Message);
            }
        }

        /// <summary>升级解锁后立刻刷新当天水质（不必等到第二天）。</summary>
        public static void ApplyForCurrentDay()
        {
            try { Apply(StoreStation.Instance); }
            catch (Exception) { }
        }
    }
}
