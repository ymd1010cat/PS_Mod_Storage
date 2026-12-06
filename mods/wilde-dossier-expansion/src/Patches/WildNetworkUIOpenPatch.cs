using System;
using HarmonyLib;

namespace WildeDossierExpansion
{
    /// <summary>
    /// 打开王尔德升级界面时确保模组升级已注册（OnEnable 阶段 ModHelper 尚未就绪，
    /// 这里在界面构建前兜底注册一次，保证第一次打开就能看到扩容项）。
    /// </summary>
    [HarmonyPatch(typeof(WildNetworkUI), "Open")]
    internal static class WildNetworkUIOpenPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            try { WildeDossierExpansionMod.Instance?.EnsureRegistered(); }
            catch (Exception) { }
        }
    }
}
