using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WildeWaterTaps
{
    /// <summary>
    /// IMod 入口：
    ///   1) 等游戏加载完成后再读取 config.json 并注册升级（OnEnable 时 ModLoader 还没把本 Mod
    ///      注册进 ModHelper，直接调 ModHelper.* 会报 "Unknown mod 'wilde_water_taps'" / NullReference）；
    ///   2) 用 ModHelper.AddNetworkUpgrade 注册 基础水（常规 tab）与可选的 优质水/纯水（Advanced tab）；
    ///   3) Harmony Postfix 拦截 StoreStation.StartDay，按已解锁最高等级改写当天水质。
    /// </summary>
    public sealed class WildeWaterTapsMod : IMod
    {
        public static WildeWaterTapsMod Instance { get; private set; }

        public ModManifest Manifest { get; private set; }
        public ModLog Log { get; private set; }
        internal ModConfigFile Config { get; private set; }

        private Harmony _harmony;
        private bool _subscribed;
        private bool _configLoaded;
        private bool _registered;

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

            // ModHelper / ModHook 在 OnEnable 阶段才可用；注册与配置读取推迟到游戏加载完成。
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
        }

        /// <summary>
        /// 幂等注册：OnEnable 时 ModHelper 未就绪（Unknown mod / NullReference），
        /// 因此由 OnGameLoadedNormal、打开王尔德界面、每日 StartDay 三个时机兜底重试。
        /// </summary>
        internal void EnsureRegistered()
        {
            if (_registered) return;
            try
            {
                EnsureConfigLoaded();
                if (!_configLoaded) return;
                int ok = RegisterUpgrades();
                if (ok > 0)
                {
                    _registered = true;
                    Log.Log(ModInfo.LogPrefix + "upgrades registered (" + ok + " entries)");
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
                Log.Log(ModInfo.LogPrefix + "config loaded: premium=" + Config.EnablePremiumWater
                        + " costs(ghost/basic/high/pure)=" + Config.GhostCost + "/" + Config.BasicCost
                        + "/" + Config.HighCost + "/" + Config.PureCost);
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "config load failed: " + e.Message);
            }
        }

        private void InstallPatch()
        {
            try
            {
                _harmony = new Harmony("mod." + ModInfo.Id);
                _harmony.PatchAll(typeof(WildeWaterTapsMod).Assembly);
                Log.Log(ModInfo.LogPrefix + "harmony patch installed (StoreStation.StartDay)");
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "harmony patch failed: " + e.Message);
            }
        }

        private int RegisterUpgrades()
        {
            int ok = 0;
            // 幽灵水：恒注册，放在常规 tab，作为铁锈水 → 基础水 的过渡。
            if (Register(
                ModInfo.GhostId,
                Config.GhostCost,
                ModInfo.GhostTitleKey,
                ModInfo.GhostDescKey,
                new[] { ModInfo.VanillaRustWaterId },
                "")) ok++;

            // 基础水：恒注册，放在常规 tab，前置改为幽灵水。
            if (Register(
                ModInfo.BasicId,
                Config.BasicCost,
                ModInfo.BasicTitleKey,
                ModInfo.BasicDescKey,
                new[] { ModInfo.GhostId },
                "")) ok++;

            if (!Config.EnablePremiumWater) return ok;

            // 优质水 / 纯水：Advanced tab（购买店铺后才会出现），受 config.json 控制，默认关闭。
            if (Register(
                ModInfo.HighId,
                Config.HighCost,
                ModInfo.HighTitleKey,
                ModInfo.HighDescKey,
                new[] { ModInfo.BasicId },
                "Advanced")) ok++;

            if (Register(
                ModInfo.PureId,
                Config.PureCost,
                ModInfo.PureTitleKey,
                ModInfo.PureDescKey,
                new[] { ModInfo.HighId },
                "Advanced")) ok++;
            return ok;
        }

        private bool Register(string id, int cost, string titleKey, string descKey, string[] prerequisites, string tab)
        {
            try
            {
                ModHelper.AddNetworkUpgrade(
                    ModInfo.Id,
                    id,
                    cost,
                    "Water",                                   // subtitle：与原版水升级同卡片
                    () => Localized(titleKey, id),
                    () => Localized(descKey, ""),
                    () => OnUpgradeUnlocked(id),
                    tab,
                    null,                                      // iconKey：交给 ResolveIcon 多级回退
                    prerequisites,
                    0,                                         // cooldownDays
                    null,
                    null,
                    false);
                Log.Log(ModInfo.LogPrefix + "registered upgrade " + id
                        + " cost=" + cost + " tab=\"" + tab + "\"");
                return true;
            }
            catch (Exception e)
            {
                Log.Warning(ModInfo.LogPrefix + "register upgrade failed " + id + ": " + e.Message);
                return false;
            }
        }

        private void OnUpgradeUnlocked(string id)
        {
            Log.Log(ModInfo.LogPrefix + "upgrade unlocked: " + id);
            WaterQuality.ApplyForCurrentDay();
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
