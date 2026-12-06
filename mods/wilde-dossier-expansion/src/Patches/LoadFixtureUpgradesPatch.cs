using System;
using HarmonyLib;

namespace WildeDossierExpansion
{
    /// <summary>
    /// Postfix：读档时原版 LoadFixtureUpgrades 会把档案箱恢复成 17×10（若 DOSSIER_UPGRADE 已解锁）。
    /// 之后按玩家已解锁的最高扩容档位重新放大（只扩大、不缩小）。
    /// </summary>
    [HarmonyPatch(typeof(EmporiumEntry), "LoadFixtureUpgrades")]
    internal static class LoadFixtureUpgradesPatch
    {
        [HarmonyPostfix]
        private static void Postfix(EmporiumEntry __instance)
        {
            try { WildeDossierExpansionMod.Instance?.EnsureRegistered(); }
            catch (Exception) { }
            try { DossierExpansion.ApplyHighestTier(__instance, "load-fixture-upgrades"); }
            catch (Exception) { }
        }
    }
}
