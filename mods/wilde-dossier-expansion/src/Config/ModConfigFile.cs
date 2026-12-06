using System;
using Newtonsoft.Json;

namespace WildeDossierExpansion
{
    /// <summary>模组配置（config.json）。</summary>
    internal sealed class ModConfigFile
    {
        [JsonProperty("enable_extra_dossier_upgrades")]
        public bool EnableExtraDossierUpgrades = true;

        public static ModConfigFile Load(ModLog log)
        {
            var cfg = new ModConfigFile();
            try
            {
                string text = ModHelper.ReadModFileText(ModInfo.Id, "config.json");
                if (string.IsNullOrEmpty(text)) return cfg;

                ModConfigFile parsed = JsonConvert.DeserializeObject<ModConfigFile>(text);
                if (parsed != null) cfg.EnableExtraDossierUpgrades = parsed.EnableExtraDossierUpgrades;
            }
            catch (Exception e)
            {
                log?.Warning(ModInfo.LogPrefix + "config.json load failed, using defaults: " + e.Message);
            }
            return cfg;
        }
    }
}
