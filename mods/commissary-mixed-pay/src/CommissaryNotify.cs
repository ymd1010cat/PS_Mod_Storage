using System;
using UnityEngine;

namespace CommissaryMixedPay
{
    /// <summary>
    /// 券 + 现金都不够时的提示。
    /// 原版是静默 return（点了没反应），这里补一条与游戏风格一致的右上角通知。
    /// 只读价格/券/现金，不改任何状态。
    /// </summary>
    internal static class CommissaryNotify
    {
        private const float MinIntervalSeconds = 0.5f;

        private static float _lastAt = float.NegativeInfinity;

        internal static void Insufficient(int price, int credits, int cash)
        {
            float now = Time.unscaledTime;
            if (now - _lastAt < MinIntervalSeconds) return;   // 连点不刷屏
            _lastAt = now;

            try
            {
                ReputationUIManager ui = ReputationUIManager.Instance;
                if (ui == null) return;

                string message = ModHelper.GetLocalized(ModInfo.Id, "cmp_insufficient",
                    new object[] { price, credits, cash });

                // 本地化还没加载时 GetLocalized 会原样返回 key，这里给一个可读兜底。
                if (string.IsNullOrEmpty(message) || message == "cmp_insufficient")
                {
                    message = "Not enough tokens or Credits (price " + price
                              + ", tokens " + credits + ", Credits " + cash + ").";
                }

                ui.Notify(message, "default");
            }
            catch (Exception e)
            {
                MixedPayRuntime.Error("notify failed: " + e.Message);
            }
        }
    }
}
