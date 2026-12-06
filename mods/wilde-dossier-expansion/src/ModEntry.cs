using System;
using HarmonyLib;

namespace WildeDossierExpansion
{
    /// <summary>
    /// IMod 入口：
    ///   1) Harmony 补丁：拦截原版档案箱缩容、读档后按最高档位放大；
    ///   2) 游戏加载完成后（ModHelper 就绪）读取 config.json 并注册三档扩容升级。
    /// </summary>
    public sealed class WildeDossierExpansionMod : IMod
    {
        public static WildeDossierExpansionMod Instance { get; private set; }

        public ModManifest Manifest { get; private set; }
        public ModLog Log { get; private set; }
        internal ModConfigFile Config { get; private set; }

        private Harmony _harmony;
        private bool _subscribed;
        private bool _configLoaded;
        private bool _registered;
        private bool _debugInstalled;

        public void Init(ModManifest manifest)
        {
            Instance = this;
            Manifest = manifest;
            Log = new ModLog(manifest);
            Config = new ModConfigFile();
            Log.Log(ModInfo.LogPrefix + "Init, version " + ModInfo.Version + ", ID=" + manifest.ID);
        }

        public void OnEnable()
        {
            Log.Log(ModInfo.LogPrefix + "OnEnable");
            if (!_subscribed)
            {
                try
                {
                    ModHook.OnGameLoadedNormal += OnGameLoaded;
                    _subscribed = true;
                }
                catch (Exception e)
                {
                    Log.Warning(ModInfo.LogPrefix + "subscribe OnGameLoadedNormal failed: " + e.Message);
                }
            }
            InstallPatch();
        }

        public void OnDisable()
        {
            Log.Log(ModInfo.LogPrefix + "OnDisable");
            try { if (_subscribed) ModHook.OnGameLoadedNormal -= OnGameLoaded; } catch (Exception) { }
            _subscribed = false;
            try { _harmony?.UnpatchAll(ModInfo.Id); } catch (Exception) { }
            _harmony = null;
        }

        private void OnGameLoaded()
        {
            Log.Log(ModInfo.LogPrefix + "OnGameLoadedNormal -> register upgrades");
            EnsureRegistered();
            // 读档后 LoadFixtureUpgrades 已由 Postfix 处理；这里再兜底应用一次（幂等）。
            DossierExpansion.ApplyToCurrent("game-loaded");
        }

        /// <summary>幂等注册：OnEnable 时 ModHelper 未就绪，由 OnGameLoadedNormal / 王尔德界面打开 / 读档补丁兜底重试。</summary>
        internal void EnsureRegistered()
        {
            if (_registered) return;
            try
            {
                EnsureConfigLoaded();
                if (!_configLoaded) return;

                if (!Config.EnableExtraDossierUpgrades)
                {
                    _registered = true;
                    Log.Log(ModInfo.LogPrefix + "extra dossier upgrades disabled by config.json");
                    return;
                }

                int ok = 0;
                for (int i = 1; i < DossierExpansion.Tiers.Length; i++)
                {
                    if (Register(DossierExpansion.Tiers[i])) ok++;
                }
                if (ok > 0)
                {
                    _registered = true;
                    Log.Log(ModInfo.LogPrefix + "registered " + ok + " dossier expansion upgrades");
                    InstallDebugCommands();
                }
                else
                {
                    Log.Warning(ModInfo.LogPrefix + "registration deferred: ModHelper not ready yet");
                }
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "EnsureRegistered failed: " + e.Message);
            }
        }

        private void EnsureConfigLoaded()
        {
            if (_configLoaded) return;
            try
            {
                Config = ModConfigFile.Load(Log);
                _configLoaded = true;
                Log.Log(ModInfo.LogPrefix + "config loaded: enable_extra_dossier_upgrades="
                        + Config.EnableExtraDossierUpgrades);
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "config load failed: " + e.Message);
            }
        }

        private bool Register(DossierExpansion.TierDef def)
        {
            try
            {
                ModHelper.AddNetworkUpgrade(
                    ModInfo.Id,
                    def.Id,
                    def.Cost,
                    "Store",                                   // 与原版 DOSSIER_UPGRADE 同卡片
                    () => Localized(def.TitleKey, def.Id),
                    () => Localized(def.DescKey, ""),
                    () => OnUpgradeUnlocked(def),
                    def.Tab,
                    null,                                      // iconKey：交给 ResolveIcon 多级回退
                    def.Prerequisites,
                    0,                                         // cooldownDays
                    null,
                    null,
                    false);
                Log.Log(ModInfo.LogPrefix + "registered upgrade " + def.Id
                        + " cost=" + def.Cost + " shape=" + def.Width + "x" + def.Height
                        + " tab=\"" + def.Tab + "\"");
                return true;
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "register upgrade failed " + def.Id + ": " + e.Message);
                return false;
            }
        }

        private void OnUpgradeUnlocked(DossierExpansion.TierDef def)
        {
            Log.Log(ModInfo.LogPrefix + "upgrade unlocked: " + def.Id);
            DossierExpansion.ApplyToCurrent("unlock-" + def.Id);
        }

        private void InstallPatch()
        {
            try
            {
                _harmony = new Harmony("mod." + ModInfo.Id);
                _harmony.PatchAll(typeof(WildeDossierExpansionMod).Assembly);
                Log.Log(ModInfo.LogPrefix + "harmony patches installed (UpgradeFixtureGrid / LoadFixtureUpgrades / WildNetworkUI.Open)");
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "harmony patch failed: " + e.Message);
            }
        }

        private void InstallDebugCommands()
        {
            if (_debugInstalled) return;
            _debugInstalled = true;
            try
            {
                ModHelper.AddDebugFunction(ModInfo.Id, ModHelper.DEBUG_CATEGORY_MODDING,
                    "wilde-dossier-expansion: status", DumpStatus, false);
                ModHelper.AddDebugFunction(ModInfo.Id, ModHelper.DEBUG_CATEGORY_MODDING,
                    "wilde-dossier-expansion: apply highest tier", () => DossierExpansion.ApplyToCurrent("debug"), false);
            }
            catch (Exception) { }
        }

        internal void DumpStatus()
        {
            try
            {
                GameGridInventory grid = DossierExpansion.GetDossierGrid(EmporiumEntry.Instance);
                if (grid == null) { Log.Log(ModInfo.LogPrefix + "status: dossier grid not available"); return; }
                Log.Log(ModInfo.LogPrefix + "status: grid=" + grid.inventoryShape.width + "x" + grid.inventoryShape.height
                        + " highestTier=" + DossierExpansion.HighestTier()
                        + " configEnabled=" + DossierExpansion.ConfigEnabled);
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "status failed: " + e.Message);
            }
        }

        private static string Localized(string key, string fallback)
        {
            try
            {
                string text = ModHelper.GetLocalized(ModInfo.Id, key, new object[0]);
                return string.IsNullOrEmpty(text) ? fallback : text;
            }
            catch (Exception) { return fallback; }
        }
    }
}
