using HarmonyLib;

namespace CommissaryMixedPay.Patches
{
    /// <summary>
    /// 购买前置门。<see cref="CommissaryUIManager.CanBuy"/> 只被 CommissaryElement.OnBuyClick 调用
    /// （已用 Cecil 全程序集扫描确认），且原版只比较 redeemedCredit。
    /// 不改它的话，券不足时点击会在 BuyItem 之前就被吞掉，混合支付永远走不到。
    ///
    /// 原版实现还有一个隐患：GetItemDataStatic(id) 没有 null 检查，非法 id 会 NRE；
    /// 这里顺手兜住（返回 false），行为上仍然是“不可买”。
    /// </summary>
    [HarmonyPatch(typeof(CommissaryUIManager), nameof(CommissaryUIManager.CanBuy))]
    internal static class CommissaryCanBuyPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(string id, ref bool __result)
        {
            // 总开关关闭 → 完全回到原版（连这里的判断都不做）。
            if (!MixedPayRuntime.Enabled) return true;

            PlayerStore store = PlayerStore.Instance;
            CommissaryData data = store != null ? store.commissaryData : null;
            if (data == null)
            {
                __result = false;
                return false;
            }

            CommissaryItemData item = data.GetItemData(id);
            if (item == null || item.StockCount <= 0)
            {
                __result = false;
                return false;
            }

            // 唯一语义变化：券 + 现金 >= 价格 即可买。用 long 避免极端数值溢出。
            long affordable = (long)data.redeemedCredit + store.GetCash();
            bool canBuy = affordable >= item.price;
            __result = canBuy;

            // CanBuy 是 OnBuyClick 的第一道门：券+现金都不够时点击在这里就被吞掉，
            // BuyItem 不会被调用。所以“不足提示”必须在这里发出（带 0.5s 节流）。
            if (!canBuy)
            {
                CommissaryNotify.Insufficient(item.price, data.redeemedCredit, store.GetCash());
            }
            return false;
        }
    }
}
