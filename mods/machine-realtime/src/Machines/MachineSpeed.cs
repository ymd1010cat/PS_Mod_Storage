using System;

namespace MachineRealtime
{
    /// <summary>
    /// 按机器自身"加工速度"换算实时周期：
    /// 原版机器用 CURRENT_PROCESSING_SPEED_TAG（基准 100）表示当前加工速度，
    /// 安装效率类模组/升级后会变高 → 实时周期相应缩短（速度 = tag/100）。
    /// 找不到该标签的机器按 1x 处理。
    /// </summary>
    internal static class MachineSpeed
    {
        public const string CurrentSpeedTag = "CURRENT_PROCESSING_SPEED_TAG";
        public const string BaseSpeedTag = "BASE_PROCESSING_SPEED_TAG";

        public static float Multiplier(GameItem item)
        {
            if (item == null) return 1f;
            try
            {
                int speed = 0;
                if (item.IsTag(CurrentSpeedTag)) speed = item.GetTagReadonly(CurrentSpeedTag).GetInt();
                if (speed <= 0 && item.IsTag(BaseSpeedTag)) speed = item.GetTagReadonly(BaseSpeedTag).GetInt();
                if (speed <= 0) return 1f;
                float mult = speed / 100f;
                if (mult < 0.1f) mult = 0.1f;
                if (mult > 10f) mult = 10f;
                return mult;
            }
            catch (Exception) { return 1f; }
        }

        /// <summary>把"基准一圈秒数"换算成该机器实际一圈秒数（效率越高越短；难度越高越长）。</summary>
        public static float EffectiveSeconds(GameItem item, float baseSeconds)
        {
            if (baseSeconds <= 0.1f) baseSeconds = 60f;
            float mult = Multiplier(item);
            if (mult <= 0.01f) mult = 1f;
            float seconds = baseSeconds * DifficultyScale.Multiplier() / mult;
            if (seconds < 1f) seconds = 1f;
            if (seconds > 3600f) seconds = 3600f;
            return seconds;
        }
    }
}
