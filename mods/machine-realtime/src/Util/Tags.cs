using System;

namespace MachineRealtime
{
    /// <summary>标签名常量。游戏侧常量直接引用（编译期会内联成字符串），自定义标签集中在这里。</summary>
    internal static class Tags
    {
        // ---- 原版 ----
        public const string Machinery = MachineryHelper.MACHINERY_TAG;                          // "machinery"
        public const string IsMachineryPowered = MachineryHelper.IS_MACHINERY_POWERED;          // "is_machinery_powered"
        public const string ReceivedPower = MachineryHelper.IS_MACHINERY_RECEIVED_POWER;        // "machinery_received_power"
        public const string ProgressTypeMachine = MachineProgressHelper.PROGRESS_TYPE_MACHINE_TAG;
        public const string MachineState = MachineProgressHelper.MACHINE_STATE_TAG;
        public const string ProgressCurrent = MachineProgressHelper.MACHINE_PROGRESS_CURRENT_TAG;
        public const string ProgressTarget = MachineProgressHelper.MACHINE_PROGRESS_TARGET_TAG;
        public const string CurrentSpeed = MachineProgressHelper.CURRENT_PROCESSING_SPEED_TAG;
        public const string ProgressTypeDefaultTooltip = MachineProgressHelper.PROGRESS_TYPE_DEFAULT_TOOLTIP;
        public const string StateWorking = MachineProgressHelper.STATE_WORKING;   // "STATE_WORKING"
        public const string StateReady = MachineProgressHelper.STATE_READY;       // "STATE_READY"

        // 解序器（MachineDesequencer）自己的状态机（IL 常量值）
        public const string DesequencerState = "DESEQUENCER_STATE_TAG";
        public const string Desequencing = "STATE_DESEQUENCING";

        // ---- 本 Mod（新标签，自动进存档，原版不认识但不影响） ----
        public const string Acc = "MR_ACC";                    // float：本周期已累积秒
        public const string CycleCount = "MR_CYCLE";           // int：累计完成的实时周期数
        public const string Paused = "MR_PAUSED";              // bool：当前是否因断电/缺电暂停
        public const string Idle = "MR_IDLE";                  // bool：非进度型机器"没有料在干活"（等待原料）
        public const string PauseReason = "MR_PAUSE_REASON";   // string：暂停原因
        public const string ManualPaused = "MR_MANUAL_PAUSED"; // bool：玩家在机器窗口里手动暂停（随存档保存）
        public const string LastDay = "MR_LAST_DAY";           // int：最近一次成功的游戏日（去重）
    }

    internal enum PauseReason
    {
        None = 0,
        NoRun = 1,
        StorePowerOff = 2,
        MachinePoweredOff = 3,
        NoBatteryPower = 4,
        NoHandler = 5,
        CannotPower = 6,   // 原版 MachineHelper.CanPower 判定为 false（进度型机器启动前的原生供电门）
        ConverterOff = 7,  // 能源转换器（CurrentConverter）本身没开
        Blackout = 8,      // 停电事件生效中
        ConverterServiceInactive = 9, // 能源转换服务未订阅/未生效（昨晚结算结果）
        PowerServiceInactive = 10,    // 店铺电力服务未订阅（POWER_SERVICE.isUsing=false）
        Manual = 11,                  // 玩家用快捷键手动暂停（空格）
    }

    internal static class PauseReasonText
    {
        public static string Key(PauseReason reason)
        {
            switch (reason)
            {
                case PauseReason.StorePowerOff: return "rt_paused_store_power";
                case PauseReason.MachinePoweredOff: return "rt_paused_machine_off";
                case PauseReason.NoBatteryPower: return "rt_paused_battery";
                case PauseReason.NoHandler: return "rt_paused_no_handler";
                case PauseReason.CannotPower: return "rt_paused_cannot_power";
                case PauseReason.ConverterOff: return "rt_paused_converter_off";
                case PauseReason.Blackout: return "rt_paused_blackout";
                case PauseReason.ConverterServiceInactive: return "rt_paused_converter_service";
                case PauseReason.PowerServiceInactive: return "rt_paused_power_service";
                case PauseReason.Manual: return "rt_paused_manual";
                default: return "rt_paused_unknown";
            }
        }
    }
}
