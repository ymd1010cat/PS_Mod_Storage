using System;
using Newtonsoft.Json;

namespace StampForgery
{
    /// <summary>config.json</summary>
    internal sealed class ModConfig
    {
        [JsonProperty("enable")]
        public bool Enable = true;

        [JsonProperty("discovery_chance_percent")]
        public int DiscoveryChancePercent = 25;

        [JsonProperty("reputation_loss")]
        public int ReputationLoss = 10;

        [JsonProperty("fallback_faction")]
        public string FallbackFaction = "FACTION_LOWER_LEVEL";

        [JsonProperty("crime_id")]
        public string CrimeId = "FRAUD";

        public static ModConfig Load(ModLog log)
        {
            var cfg = new ModConfig();
            try
            {
                string text = ModHelper.ReadModFileText(ModInfo.Id, "config.json");
                if (string.IsNullOrEmpty(text)) return cfg;
                ModConfig parsed = JsonConvert.DeserializeObject<ModConfig>(text);
                if (parsed == null) return cfg;
                cfg.Enable = parsed.Enable;
                if (parsed.DiscoveryChancePercent >= 0 && parsed.DiscoveryChancePercent <= 100)
                    cfg.DiscoveryChancePercent = parsed.DiscoveryChancePercent;
                if (parsed.ReputationLoss > 0) cfg.ReputationLoss = parsed.ReputationLoss;
                if (!string.IsNullOrEmpty(parsed.FallbackFaction)) cfg.FallbackFaction = parsed.FallbackFaction;
                if (!string.IsNullOrEmpty(parsed.CrimeId)) cfg.CrimeId = parsed.CrimeId;
            }
            catch (Exception e)
            {
                log?.Warning(ModInfo.LogPrefix + "config load failed, using defaults: " + e.Message);
            }
            return cfg;
        }
    }
}
