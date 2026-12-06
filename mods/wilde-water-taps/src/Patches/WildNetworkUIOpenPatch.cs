using System;
using HarmonyLib;

namespace WildeWaterTaps
{
    /// <summary>
    /// 打开王尔德升级界面时确保模组升级已注册（兜底：OnEnable 阶段 ModHelper 尚未就绪，
    /// OnGameLoadedNormal 之外再给一个时机，保证第一次打开界面就能看到注入的升级项）。
    /// Prefix 在界面构建前执行。
    /// </summary>
    [HarmonyPatch(typeof(WildNetworkUI), "Open")]
    internal static class WildNetworkUIOpenPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            try { WildeWaterTapsMod.Instance?.EnsureRegistered(); }
            catch (Exception) { }
        }
    }
}
