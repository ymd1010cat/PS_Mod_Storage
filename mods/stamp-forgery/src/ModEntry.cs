using System;
using HarmonyLib;

namespace StampForgery
{
    /// <summary>
    /// 假食品券改标（标签打印机版）。
    ///
    /// 玩家用【标签打印机 labeler】对假食品券使用 → 拦截 LabelerHelper.OnTargetItem，
    /// 把假券重写成“看起来是真券”的状态：
    ///   - InsStampHelper.SetGenuine 重写标签/面值/价格（按真券价结算）；
    ///   - 假券特征替换成 StampFakeAuthenticity（fakeGenuine：看起来真、实际假，可被识破）；
    ///   - 打上 SF_RELABELED_STAMP 标记（只可卖，不可兑换）。
    ///
    /// 卖出已改标假券：必定 CommitCrime(FRAUD, 售价)；按概率被顾客识破 → 降低其势力声望。
    /// </summary>
    public sealed class StampForgeryMod : IMod
    {
        public static StampForgeryMod Instance { get; private set; }
        internal static ModConfig Config = new ModConfig();

        public ModManifest Manifest { get; private set; }
        public ModLog Log { get; private set; }

        private static bool _subscribed;

        public void Init(ModManifest manifest)
        {
            Instance = this;
            Manifest = manifest;
            Log = new ModLog(manifest);
            Log.Log(ModInfo.LogPrefix + "Init, version " + ModInfo.Version + ", ID=" + manifest.ID);
        }

        public void OnEnable()
        {
            Log.Log(ModInfo.LogPrefix + "OnEnable");
            try
            {
                var harmony = new Harmony("mod." + ModInfo.Id);
                harmony.PatchAll(typeof(StampForgeryMod).Assembly);
                Log.Log(ModInfo.LogPrefix + "harmony patches installed (labeler + sale + redeem guard)");
            }
            catch (Exception e) { Log.Warning(ModInfo.LogPrefix + "harmony patch failed: " + e.Message); }

            if (!_subscribed)
            {
                try { ModHook.OnGameLoadedNormal += OnGameLoaded; _subscribed = true; } catch (Exception) { }
            }
        }

        public void OnDisable()
        {
            try { if (_subscribed) ModHook.OnGameLoadedNormal -= OnGameLoaded; } catch (Exception) { }
            _subscribed = false;
        }

        private void OnGameLoaded()
        {
            try
            {
                Config = ModConfig.Load(Log);
                Log.Log(ModInfo.LogPrefix + "config loaded: enable=" + Config.Enable
                        + " discovery=" + Config.DiscoveryChancePercent + "%"
                        + " repLoss=" + Config.ReputationLoss + " crime=" + Config.CrimeId);
            }
            catch (Exception) { }
        }

        /// <summary>玩家用标签打印机(targetItem)时触发。</summary>
        internal static void OnLabelerUsed(GameItem targetItem)
        {
            try
            {
                if (!Config.Enable) return;
                if (targetItem == null) return;
                if (targetItem.identifier != ModInfo.StampIdentifier) return;
                if (targetItem.IsTag(ModInfo.RelabeledTag)) return;
                if (!IsCounterfeit(targetItem)) return;
                Relabel(targetItem);
            }
            catch (Exception e)
            {
                Instance?.Log?.Warning(ModInfo.LogPrefix + "labeler relabel failed: " + e.Message);
            }
        }

        private static bool IsCounterfeit(GameItem stamp)
        {
            try
            {
                var features = stamp.itemFeatures;
                if (features != null)
                {
                    for (int i = 0; i < features.Count; i++)
                    {
                        ItemFeature f = features[i];
                        if (f == null) continue;
                        if (f.category == ModInfo.StampFeatureCategory)
                        {
                            if (f.identifier != ModInfo.StampGenuineFeature) return true;
                            return false;
                        }
                    }
                }
                // fallback: counterfeit stamps carry issue tags
                return stamp.IsTag("STAMP_LOGO_ISSUE") || stamp.IsTag("STAMP_CHIP_ISSUE")
                    || stamp.IsTag("STAMP_LETTERING_ISSUE") || stamp.IsTag("STAMP_SEAL_ISSUE");
            }
            catch (Exception) { return false; }
        }

        private static void Relabel(GameItem stamp)
        {
            try
            {
                int amount = 40;
                try
                {
                    if (stamp.IsTag(InsStampHelper.STAMP_AMOUNT))
                        amount = stamp.GetTagReadonly(InsStampHelper.STAMP_AMOUNT).GetInt();
                }
                catch (Exception) { }
                if (amount <= 0) amount = 40;

                // 重写为“真券”的标签/面值/价格
                InsStampHelper.SetGenuine(stamp, amount);

                // 去掉旧的“假券”特征，换成“看起来是真的假券”特征（可被识破）
                var features = stamp.itemFeatures;
                if (features != null)
                {
                    var copy = new System.Collections.Generic.List<ItemFeature>(features);
                    for (int i = 0; i < copy.Count; i++)
                    {
                        ItemFeature f = copy[i];
                        if (f != null && f.category == ModInfo.StampFeatureCategory)
                            stamp.RemoveItemFeature(f);
                    }
                }
                stamp.AddItemFeature(ItemFeatureList.StampFakeAuthenticity());
                stamp.ModifyTag(ModInfo.RelabeledTag, t => { t.Enable(); t.SetBool(true); }, true);

                Instance?.Log?.Log(ModInfo.LogPrefix + "relabeled counterfeit stamp via labeler (amount="
                                   + amount + ", " + SafeId(stamp) + ")");
            }
            catch (Exception e)
            {
                Instance?.Log?.Warning(ModInfo.LogPrefix + "relabel failed: " + e.Message);
            }
        }

        /// <summary>顾客买走物品时触发（StoreClient.OnItemBought）。</summary>
        internal static void OnSoldToClient(StoreClient client, GameItem item, int cost)
        {
            try
            {
                if (!Config.Enable) return;
                if (item == null || item.identifier != ModInfo.StampIdentifier) return;
                if (!item.IsTag(ModInfo.RelabeledTag)) return;

                int value = Math.Max(1, cost);
                PlayerStore store = PlayerStore.Instance;
                if (store != null)
                {
                    try { store.secData.CommitCrime(Config.CrimeId, value); }
                    catch (Exception e) { Instance?.Log?.Warning(ModInfo.LogPrefix + "CommitCrime failed: " + e.Message); }
                }

                if (Config.DiscoveryChancePercent > 0 && RNG.Roll(Config.DiscoveryChancePercent))
                {
                    string faction = null;
                    try { faction = client != null ? client.clientFaction : null; } catch (Exception) { }
                    if (string.IsNullOrEmpty(faction) || !StoreReputation.IsFactionValid(faction))
                        faction = Config.FallbackFaction;
                    if (!string.IsNullOrEmpty(faction) && StoreReputation.IsFactionValid(faction))
                    {
                        StoreReputation.ModReputation(faction, -Config.ReputationLoss, true);
                        Instance?.Log?.Log(ModInfo.LogPrefix + "customer discovered fake stamp: value=" + value
                                           + " faction=" + faction + " rep-" + Config.ReputationLoss);
                    }
                    else
                    {
                        Instance?.Log?.Warning(ModInfo.LogPrefix + "discovered but no valid faction ("
                                               + faction + ")");
                    }
                }
                else
                {
                    Instance?.Log?.Log(ModInfo.LogPrefix + "fake stamp sold undetected: value=" + value);
                }
            }
            catch (Exception e)
            {
                Instance?.Log?.Warning(ModInfo.LogPrefix + "sale handling failed: " + e.Message);
            }
        }

        private static string SafeId(GameItem item)
        {
            try { return item.identifier + "#" + item.uniqueId; } catch (Exception) { return "?"; }
        }
    }

    /// <summary>标签打印机作用到物品时的入口。</summary>
    [HarmonyPatch(typeof(LabelerHelper), "OnTargetItem")]
    internal static class LabelerOnTargetItemPatch
    {
        [HarmonyPrefix]
        private static void Prefix(GameItem __0)
        {
            try { StampForgeryMod.OnLabelerUsed(__0); } catch (Exception) { }
        }
    }

    [HarmonyPatch(typeof(StoreClient), "OnItemBought")]
    internal static class StoreClientOnItemBoughtPatch
    {
        [HarmonyPrefix]
        private static void Prefix(StoreClient __instance, GameItem __0, int __1)
        {
            try { StampForgeryMod.OnSoldToClient(__instance, __0, __1); } catch (Exception) { }
        }
    }

    /// <summary>
    /// 防呆：改标后的假券不能被当作真券兑换（CommissaryData.RedeemAllStampInInventory
    /// 只检查 FOOD_STAMP_TAG 就调用 ActivateSlotItem）。拦掉改标券的激活/兑换。
    /// </summary>
    [HarmonyPatch(typeof(GameItem), nameof(GameItem.ActivateSlotItem))]
    internal static class RelabeledStampActivationPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem __instance)
        {
            try
            {
                if (__instance != null
                    && __instance.identifier == ModInfo.StampIdentifier
                    && __instance.IsTag(ModInfo.RelabeledTag))
                {
                    StampForgeryMod.Instance?.Log?.Log(ModInfo.LogPrefix
                        + "blocked redemption activation of relabeled fake stamp ("
                        + SafeId(__instance) + ")");
                    return false;
                }
            }
            catch (Exception) { }
            return true;
        }

        private static string SafeId(GameItem item)
        {
            try { return item.identifier + "#" + item.uniqueId; } catch (Exception) { return "?"; }
        }
    }
}
