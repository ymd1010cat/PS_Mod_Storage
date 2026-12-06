using System;
using HarmonyLib;

namespace WildeDossierExpansion
{
    /// <summary>
    /// Prefix：原版 EmporiumEntry.UpgradeFixtureGrid 会把任何不是 17×10 的档案箱重置为 17×10
    /// （读档时 LoadFixtureUpgrades 会调用它）。当前箱子已是我们扩展后的尺寸时直接跳过，
    /// 避免把 20×12 / 24×14 / 28×16 缩回 17×10。
    /// </summary>
    [HarmonyPatch(typeof(EmporiumEntry), "UpgradeFixtureGrid")]
    internal static class UpgradeFixtureGridPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem __0)
        {
            try { return !DossierExpansion.ShouldSkipVanillaReset(__0); }
            catch (Exception) { return true; }
        }
    }
}
