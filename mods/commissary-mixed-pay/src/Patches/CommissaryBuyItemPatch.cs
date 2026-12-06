using System;
using HarmonyLib;
using UnityEngine;

namespace CommissaryMixedPay.Patches
{
    /// <summary>
    /// 混合支付核心补丁。原版 <see cref="CommissaryData.BuyItem"/> 的 IL 顺序：
    ///   GetItemData → (redeemedCredit &lt; price) return → (StockCount &lt;= 0) return
    ///   → redeemedCredit -= price → StockCount -= 1
    ///   → EmporiumEntry.TryAddToAfterhourInv(DirectoryMaster.Item(id, true)) → 收款机音效
    ///
    /// 本补丁只做一件事：在“券不够”时，用现金按 1:1 把差额补成信用点（redeemedCredit 临时置为 price），
    /// 然后 return true 让原版照常执行它自己的扣券、扣库存、发物品与音效。
    ///
    /// 因此：
    ///   - 库存上限/补货逻辑零接触（RestockTypes / HandleTypeRestock / HandleEventRestock / OnNewDay 均未引用）；
    ///   - StockCount 的 -1 仍由原版完成，mod 从不写这个字段；
    ///   - 券的净变化与纯原版语义完全一致：购买后 redeemedCredit == 0（当且仅当本次走了混合支付）。
    /// </summary>
    [HarmonyPatch(typeof(CommissaryData), nameof(CommissaryData.BuyItem))]
    internal static class CommissaryBuyItemPatch
    {
        /// <summary>事务槽 = 重入锁 + 回滚快照。非 null 表示一次混合支付正在进行中。</summary>
        private static PurchaseTxn _txn;

        // 防抖：只作用于混合支付路径，纯券连买完全不受影响。
        private static string _lastId;
        private static float _lastAt = float.NegativeInfinity;
        private static int _lastFrame = -1;

        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static bool Prefix(CommissaryData __instance, string id)
        {
            if (!MixedPayRuntime.Enabled) return true;   // 开关关闭 = 纯原版
            if (__instance == null) return true;

            // ① 重入锁必须在“纯券提前返回”之前判定：
            //    事务进行中 redeemedCredit 被临时抬高到 price，若此时有嵌套购买（例如别的 mod
            //    在发物品回调里再买一次），它会误判“券够”并用不存在的券白嫖。fail-closed。
            if (_txn != null)
            {
                MixedPayRuntime.Warn("reentrant BuyItem blocked (id=" + id + ")");
                return false;
            }

            CommissaryItemData item = __instance.GetItemData(id);
            if (item == null || item.StockCount <= 0) return true;   // 原版自己会静默 return

            int price = item.price;
            int credits = __instance.redeemedCredit;

            // 券够 → 纯原版路径，零介入（连防抖都不参与）。
            if (credits >= price) return true;

            PlayerStore store = PlayerStore.Instance;
            if (store == null) return false;

            int deficit = price - credits;              // ★ Deficit = Price - Credits
            if (deficit <= 0) return true;              // 双保险

            // ② 防抖：同 id、同帧或窗口内的重复混合支付点击直接丢弃。
            if (Debounced(id)) return false;

            // ③ 原子性前提：先确认现金足够，再动钱。
            //    PayMoney / ModCash 都不做下限钳制（IL 只有 sub/add + stfld），
            //    所以这道检查是必需品，而不是优化。
            if (!store.HasCredit(deficit))
            {
                MixedPayRuntime.Warn("mixed pay blocked: item=" + id
                    + " price=" + price + " credits=" + credits
                    + " deficit=" + deficit + " cash=" + store.GetCash());
                CommissaryNotify.Insufficient(price, credits, store.GetCash());
                return false;                           // 券 + 现金不足 → 拦截
            }

            // ④ 提交。检查与扣款在主线程上相邻执行，中间无 yield / 无事件派发，因此不可被插入。
            int stockBefore = item.StockCount;
            int cashBefore = store.GetCash();

            store.PayMoney(deficit, false);             // 静音：原版 BuyItem 结尾本来就会播收款机音效
            __instance.redeemedCredit = price;          // = credits + deficit，原版随后会精确扣成 0

            _txn = new PurchaseTxn(__instance, item, credits, deficit, stockBefore, cashBefore);

            _lastId = id;
            _lastAt = Time.unscaledTime;
            _lastFrame = Time.frameCount;

            MixedPayRuntime.Log("mixed pay: item=" + id
                + " price=" + price + " credits=" + credits + " deficit=" + deficit
                + " cash=" + cashBefore + "->" + store.GetCash());

            return true;                                // 交还原版：扣券 → 扣库存 → 发物品 → 音效
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            Settle("postfix");
        }

        [HarmonyFinalizer]
        private static void Finalizer(Exception __exception)
        {
            if (__exception != null)
            {
                MixedPayRuntime.Warn("BuyItem threw during mixed payment: "
                    + __exception.GetType().Name + ": " + __exception.Message);
            }
            Settle("finalizer");
        }

        /// <summary>
        /// 事务结算（可重入调用，幂等）。
        /// 判据不是 Harmony 的 __runOriginal，而是“库存有没有被原版扣过”：
        ///   - 库存变小 → 原版确实成交 → 钱货两清，不做任何回滚；
        ///   - 库存没变 → 原版被更高优先级的 prefix 拦下，或异常发生在扣减之前 → 原样退还。
        /// 这样既能兼容别的 mod 拦截 BuyItem，也不会在“原版已经扣完库存后抛异常”时刷出免费商品。
        /// </summary>
        private static void Settle(string phase)
        {
            PurchaseTxn txn = _txn;
            if (txn == null) return;
            _txn = null;                                // 先解锁：后续任何异常都不会把锁卡死

            try
            {
                // 双判据：原版成交必然同时表现为「库存 -1」和「券被扣成 0」。
                // 任一发生就视为成交、绝不回滚；两个都没发生才认定原版没跑。
                int price = txn.CreditsBefore + txn.Deficit;          // = 提交时写入 redeemedCredit 的值
                bool stockConsumed = txn.Item != null && txn.Item.StockCount < txn.StockBefore;
                bool creditsConsumed = txn.Data == null || txn.Data.redeemedCredit != price;
                if (stockConsumed || creditsConsumed) return;

                if (txn.Data != null) txn.Data.redeemedCredit = txn.CreditsBefore;
                PlayerStore store = PlayerStore.Instance;
                if (store != null) store.ModCash(txn.Deficit, false);

                MixedPayRuntime.Warn("purchase not consumed (" + phase + "), rolled back: deficit="
                    + txn.Deficit + ", credits restored to " + txn.CreditsBefore);
            }
            catch (Exception e)
            {
                MixedPayRuntime.Error("rollback failed (" + phase + "): " + e);
            }
        }

        private static bool Debounced(string id)
        {
            int windowMs = MixedPayRuntime.DebounceMs;
            if (windowMs <= 0) return false;
            if (!string.Equals(id, _lastId, StringComparison.Ordinal)) return false;
            if (Time.frameCount == _lastFrame) return true;                       // 同帧重复
            return (Time.unscaledTime - _lastAt) * 1000f < windowMs;              // 时间窗口
        }
    }
}
