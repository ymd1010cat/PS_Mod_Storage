using System;

namespace MachineRealtime
{
    /// <summary>
    /// 难度影响：周期时间随游戏难度增高（前两个难度不变）。
    /// 游戏难度（Difficulty.order）：0 = 漫天要价（cozy）、1 = 加价销售（normal）、2 = hard、3 = challenge。
    /// 配置文件可关闭该缩放（difficulty_scaling = false）。
    /// </summary>
    internal static class DifficultyScale
    {
        /// <summary>周期时间倍率：cozy ×0.75（更快）、normal ×1（不变）、hard ×1.25、challenge ×1.5。</summary>
        public static float Multiplier()
        {
            try
            {
                MachineRealtimeMod mod = MachineRealtimeMod.Instance;
                if (mod != null && mod.Settings != null && !mod.Settings.GetDifficultyScaling()) return 1f;

                Difficulty current = Difficulty.Current;
                if (current == null) return 1f;

                int order = current.order;
                if (order <= 0) return 0.75f;        // 漫天要价（cozy）：周期更短，更休闲
                if (order == 1) return 1f;          // 加价销售（normal）：保持不变
                if (order == 2) return 1.25f;       // hard
                return 1.5f;                        // challenge 及更高（含模组难度）
            }
            catch (Exception) { return 1f; }
        }

        public static string Describe()
        {
            try
            {
                Difficulty current = Difficulty.Current;
                if (current == null) return "unknown";
                return current.id + "(order=" + current.order + ") x" + Multiplier().ToString("0.##");
            }
            catch (Exception) { return "unknown"; }
        }
    }
}
