using System;

namespace WildeDossierExpansion
{
    /// <summary>
    /// 档案箱（原版 dossier）容量扩展逻辑。
    ///
    /// 原版：初始 10×10（100 格）；DOSSIER_UPGRADE 解锁后 EmporiumEntry.UpgradeFixtureGrid 会 SetShape(17,10)（170 格）。
    /// 本模组：在 17×10 之上继续 SetShape 到 20×12（240）/ 24×14（336）/ 28×16（448），
    /// 只扩大、不缩小，已有物品节点保持不变（无需转移物品）。
    /// </summary>
    internal static class DossierExpansion
    {
        public const int VanillaWidth = 17;
        public const int VanillaHeight = 10;
        public const int VanillaArea = VanillaWidth * VanillaHeight; // 170

        public struct TierDef
        {
            public int Tier;
            public string Id;
            public string TitleKey;
            public string DescKey;
            public int Cost;
            public int Width;
            public int Height;
            public string Tab;
            public string[] Prerequisites;

            public int Area { get { return Width * Height; } }
        }

        /// <summary>档位定义（index 1..3）。</summary>
        public static readonly TierDef[] Tiers =
        {
            default(TierDef),
            new TierDef
            {
                Tier = 1, Id = ModInfo.Tier1Id, TitleKey = ModInfo.Tier1TitleKey, DescKey = ModInfo.Tier1DescKey,
                Cost = 800, Width = 20, Height = 12, Tab = "",
                Prerequisites = new[] { ModInfo.VanillaDossierUpgradeId }
            },
            new TierDef
            {
                Tier = 2, Id = ModInfo.Tier2Id, TitleKey = ModInfo.Tier2TitleKey, DescKey = ModInfo.Tier2DescKey,
                Cost = 2000, Width = 24, Height = 14, Tab = "Advanced",
                Prerequisites = new[] { ModInfo.Tier1Id }
            },
            new TierDef
            {
                Tier = 3, Id = ModInfo.Tier3Id, TitleKey = ModInfo.Tier3TitleKey, DescKey = ModInfo.Tier3DescKey,
                Cost = 5000, Width = 28, Height = 16, Tab = "Advanced",
                Prerequisites = new[] { ModInfo.Tier2Id }
            },
        };

        public static bool ConfigEnabled
        {
            get
            {
                try { return WildeDossierExpansionMod.Instance != null && WildeDossierExpansionMod.Instance.Config.EnableExtraDossierUpgrades; }
                catch (Exception) { return false; }
            }
        }

        private static bool IsUnlocked(string id)
        {
            try { return ModHelper.IsNetworkUpgradeUnlocked(id); }
            catch (Exception) { return false; }
        }

        /// <summary>当前已解锁的最高扩容档位：0=无（保持原版），1/2/3 = 我们的档位。</summary>
        public static int HighestTier()
        {
            if (!ConfigEnabled) return 0;
            if (IsUnlocked(ModInfo.Tier3Id)) return 3;
            if (IsUnlocked(ModInfo.Tier2Id)) return 2;
            if (IsUnlocked(ModInfo.Tier1Id)) return 1;
            return 0;
        }

        /// <summary>取得档案箱的格子容器；拿不到返回 null（安全退出）。</summary>
        public static GameGridInventory GetDossierGrid(EmporiumEntry entry)
        {
            try
            {
                if (entry == null) return null;
                GameItem dossier = entry.dossier;
                if (dossier == null) return null;
                PixelWindow window = dossier.contentWindow;
                if (window == null) return null;
                return window.child as GameGridInventory;
            }
            catch (Exception) { return null; }
        }

        /// <summary>把档案箱设置为“已解锁的最高档位”尺寸（只扩大，不缩小）。</summary>
        public static void ApplyHighestTier(EmporiumEntry entry, string reason)
        {
            try
            {
                int tier = HighestTier();
                if (tier <= 0) return;                 // 没买任何扩容：保持原版行为

                GameGridInventory grid = GetDossierGrid(entry);
                if (grid == null) return;              // contentWindow.child 不是 GameGridInventory → 安全退出

                TierDef def = Tiers[tier];
                int curW = grid.inventoryShape.width;
                int curH = grid.inventoryShape.height;
                int curArea = curW * curH;
                if (curArea >= def.Area) return;       // 已经够大（或更大）：不缩小

                grid.SetShape(def.Width, def.Height);
                GridShape newShape = grid.inventoryShape;
                if (newShape.width != def.Width || newShape.height != def.Height)
                {
                    // SetShape 失败（理论上不会）：记录后退出，避免继续 Validate 出异常
                    WildeDossierExpansionMod.Instance?.Log?.Warning(ModInfo.LogPrefix
                        + "SetShape failed: wanted " + def.Width + "x" + def.Height
                        + " got " + newShape.width + "x" + newShape.height);
                    return;
                }
                try { dossierValidate(grid, entry); } catch (Exception) { }

                WildeDossierExpansionMod.Instance?.Log?.Log(ModInfo.LogPrefix + "dossier expanded tier=" + tier
                    + " (" + curW + "x" + curH + " -> " + def.Width + "x" + def.Height + ") reason=" + reason);
            }
            catch (Exception e)
            {
                WildeDossierExpansionMod.Instance?.Log?.Warning(ModInfo.LogPrefix + "ApplyHighestTier failed: " + e.Message);
            }
        }

        private static void dossierValidate(GameGridInventory grid, EmporiumEntry entry)
        {
            try { grid.Validate(); } catch (Exception) { }
            try
            {
                GameItem dossier = entry.dossier;
                PixelWindow window = dossier != null ? dossier.contentWindow : null;
                window?.Validate();
            }
            catch (Exception) { }
        }

        /// <summary>原版 UpgradeFixtureGrid 的前置判断：当前箱子已是我们扩展后的尺寸时，跳过原版“重置为 17×10”。</summary>
        public static bool ShouldSkipVanillaReset(GameItem item)
        {
            try
            {
                if (!ConfigEnabled) return false;
                if (HighestTier() <= 0) return false;
                if (item == null) return false;

                PixelWindow window = item.contentWindow;
                if (window == null) return false;
                GameGridInventory grid = window.child as GameGridInventory;
                if (grid == null) return false;

                int area = grid.inventoryShape.width * grid.inventoryShape.height;
                return area > VanillaArea;   // 原版只会认 (17,10)；更大的箱子是我们的，别让它重置
            }
            catch (Exception) { return false; }
        }

        /// <summary>购买升级 / 读档恢复后立即应用（当前 EmporiumEntry 实例）。</summary>
        public static void ApplyToCurrent(string reason)
        {
            try
            {
                if (EmporiumEntry.Instance == null) return;
                ApplyHighestTier(EmporiumEntry.Instance, reason);
            }
            catch (Exception) { }
        }
    }
}
