namespace WildeWaterTaps
{
    /// <summary>模组常量（ID、升级 id、日志前缀等）。</summary>
    internal static class ModInfo
    {
        public const string Id = "wilde_water_taps";
        public const string Version = "0.1.0";
        public const string DisplayName = "Wilde Water Taps | 王尔德水龙头升级树";
        public const string LogPrefix = "[WildeWaterTaps] ";

        // 我们的升级 id（带模组前缀，避免与其它 Mod 冲突）
        public const string GhostId = "WWT_WATER_GHOST";
        public const string BasicId = "WWT_WATER_BASIC";
        public const string HighId = "WWT_WATER_HIGH";
        public const string PureId = "WWT_WATER_PURE";

        // 原版升级 id（前置链）
        public const string VanillaRustWaterId = "RUSTWATER_TAP";

        // 本地化 key
        public const string GhostTitleKey = "wwt_ghost_title";
        public const string GhostDescKey = "wwt_ghost_desc";
        public const string BasicTitleKey = "wwt_basic_title";
        public const string BasicDescKey = "wwt_basic_desc";
        public const string HighTitleKey = "wwt_high_title";
        public const string HighDescKey = "wwt_high_desc";
        public const string PureTitleKey = "wwt_pure_title";
        public const string PureDescKey = "wwt_pure_desc";
    }
}
