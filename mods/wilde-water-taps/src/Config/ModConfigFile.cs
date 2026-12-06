using System;
using Newtonsoft.Json;

namespace WildeWaterTaps
{
    /// <summary>模组配置（Content 目录下的 config.json）。</summary>
    internal sealed class ModConfigFile
    {
        [JsonProperty("enable_premium_water")]
        public bool EnablePremiumWater = false;

        [JsonProperty("ghost_cost")]
        public int GhostCost = 400;

        [JsonProperty("basic_cost")]
        public int BasicCost = 600;

        [JsonProperty("high_cost")]
        public int HighCost = 1500;

        [JsonProperty("pure_cost")]
        public int PureCost = 4000;

        public static ModConfigFile Load(ModLog log)
        {
            var cfg = new ModConfigFile();
            try
            {
                string text = ModHelper.ReadModFileText(ModInfo.Id, "config.json");
                if (string.IsNullOrEmpty(text)) return cfg;

                ModConfigFile parsed = JsonConvert.DeserializeObject<ModConfigFile>(text);
                if (parsed == null) return cfg;

                cfg.EnablePremiumWater = parsed.EnablePremiumWater;
                if (parsed.GhostCost > 0) cfg.GhostCost = parsed.GhostCost;
                if (parsed.BasicCost > 0) cfg.BasicCost = parsed.BasicCost;
                if (parsed.HighCost > 0) cfg.HighCost = parsed.HighCost;
                if (parsed.PureCost > 0) cfg.PureCost = parsed.PureCost;
            }
            catch (Exception e)
            {
                log?.Warning(ModInfo.LogPrefix + "config.json load failed, using defaults: " + e.Message);
            }
            return cfg;
        }
    }
}
