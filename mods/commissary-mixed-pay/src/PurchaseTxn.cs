namespace CommissaryMixedPay
{
    /// <summary>
    /// 一次混合支付事务的快照。同时承担两个职责：
    ///   1) 重入锁：非 null 表示“钱已经预扣、原版还没结算完”，任何嵌套购买一律拒绝；
    ///   2) 回滚依据：原版没真正成交时，用这里的快照把现金和券原样退回去。
    /// 生命周期：BuyItem Prefix 提交 → 原版方法体 → Postfix / Finalizer 清空。
    /// </summary>
    internal sealed class PurchaseTxn
    {
        internal readonly CommissaryData Data;
        internal readonly CommissaryItemData Item;

        /// <summary>提交前玩家持有的配给站信用点（回滚目标值）。</summary>
        internal readonly int CreditsBefore;

        /// <summary>现金实际补足的差额 = price - credits。</summary>
        internal readonly int Deficit;

        /// <summary>提交前的库存，用来判断原版到底有没有执行到扣库存那一步。</summary>
        internal readonly int StockBefore;

        /// <summary>提交前的现金（仅用于日志核对）。</summary>
        internal readonly int CashBefore;

        internal PurchaseTxn(CommissaryData data, CommissaryItemData item,
                             int creditsBefore, int deficit, int stockBefore, int cashBefore)
        {
            Data = data;
            Item = item;
            CreditsBefore = creditsBefore;
            Deficit = deficit;
            StockBefore = stockBefore;
            CashBefore = cashBefore;
        }
    }
}
