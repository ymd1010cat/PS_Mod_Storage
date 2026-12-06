using System;
using UnityEngine;

namespace CommissaryMixedPay
{
    /// <summary>Mod 常量。所有游戏内标识符集中在这里，方便版本升级时排查。</summary>
    internal static class ModInfo
    {
        internal const string Id = "commissary_mixed_pay";
        internal const string DisplayName = "配给站混合支付 | Commissary Mixed Pay";
        internal const string Version = "1.1.0";
        internal const string LogPrefix = "[CommissaryMixedPay] ";
    }

    /// <summary>
    /// IMod 入口。本 mod 只做一件事：
    ///   购买配给站商品时，若配给站信用点不足，则用现金按 1:1 补足差额，然后把购买交还原版 <see cref="CommissaryData.BuyItem"/> 执行；
    ///   券 + 现金仍不足时拦截。
    ///
    /// 红线（刻意的不作为）：
    ///   - 不碰库存上限与补货：RestockTypes / HandleTypeRestock / HandleEventRestock / OnNewDay / maxStock / restockPerDay 全部零引用；
    ///   - 不碰价格：价目表仍由原版 CommissaryData..ctor 定义；
    ///   - 不碰库存数量：StockCount 的 -1 始终由原版 BuyItem 自己完成；
    ///   - 不碰存档结构：只改原版已有的 redeemedCredit / playerCash 两个字段。
    /// </summary>
    public sealed class CommissaryMixedPayMod : IMod
    {
        internal static CommissaryMixedPayMod Instance { get; private set; }

        internal ModManifest Manifest { get; private set; }
        internal ModLog Log { get; private set; }
        internal ModSettings Settings { get; private set; }

        public void Init(ModManifest manifest)
        {
            Instance = this;
            Manifest = manifest;
            Log = manifest != null ? new ModLog(manifest) : null;
            Settings = ModSettings.Create(manifest);
            MixedPayRuntime.Attach(Settings, Log);

            MixedPayRuntime.Log("Init v" + ModInfo.Version
                    + ", id=" + (manifest != null ? manifest.ID : ModInfo.Id)
                    + ", enabled=" + MixedPayRuntime.Enabled
                    + ", debounce=" + MixedPayRuntime.DebounceMs + "ms");
            MixedPayRuntime.Log("patch targets: CommissaryData.BuyItem (prefix/postfix/finalizer), "
                    + "CommissaryUIManager.CanBuy (prefix) — 不打任何库存/补货相关的补丁。");
        }

        public void OnEnable()
        {
            // 补丁由加载器统一 new Harmony("mod." + ID) + PatchAll 应用，这里不需要手动 Patch。
            Log.Log(ModInfo.LogPrefix + "OnEnable");
        }

        public void OnDisable()
        {
            // 不需要 UnpatchAll：加载器按 mod id 管理 Harmony 实例。
            Log.Log(ModInfo.LogPrefix + "OnDisable");
        }
    }
}
