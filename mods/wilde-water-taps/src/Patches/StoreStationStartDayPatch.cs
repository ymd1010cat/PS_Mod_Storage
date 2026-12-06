using System;
using HarmonyLib;

namespace WildeWaterTaps
{
    /// <summary>
    /// Harmony Postfix：每天开始时按已解锁的最高水龙头等级改写当天水质。
    /// 只改 StoreStation.todayRustwaterPurity；其余原版结算逻辑一概不碰。
    /// 同时兜底注册升级（ModHelper 就绪后）。
    /// </summary>
    [HarmonyPatch(typeof(StoreStation), "StartDay")]
    internal static class StoreStationStartDayPatch
    {
        [HarmonyPostfix]
        private static void Postfix(StoreStation __instance)
        {
            try { WildeWaterTapsMod.Instance?.EnsureRegistered(); }
            catch (Exception) { }
            try { WaterQuality.Apply(__instance); }
            catch (Exception) { }
        }
    }
}
