using System;

namespace MachineRealtime
{
    internal struct MachineStatus
    {
        public float Ratio;
        public float Acc;
        public float Seconds;
        public float Remaining;
        public bool Paused;
        public bool Idle;              // 进度型机器：没有在加工
        public bool OutputBlocked;     // 进度型机器：进度已满但原版拒绝完成（通常是输出槽被占）
        public bool Unknown;           // 状态不符合预期（UI 只显示"未知状态"，绝不抛异常）
        public PauseReason Reason;
        public bool ProgressType;
        public int ProgressCurrent;
        public int ProgressTarget;
    }

    /// <summary>
    /// 机器实时状态的读写（全部落在 GameItem 的 TagSystem 上，自动进存档）。
    /// 所有写标签都走 skipValidate=true：避免每帧写入触发 GameItem.Validate()
    /// 引起的 UI/物品刷新（实测会让拖拽被打断）。
    /// 所有读操作都做了防御：任何异常都退化为默认值，绝不把异常抛给调用方（尤其是 UI）。
    /// </summary>
    internal static class MachineState
    {
        public static float ReadAcc(GameItem item)
        {
            try
            {
                if (item.IsTag(Tags.Acc)) return item.GetTagReadonly(Tags.Acc).GetFloat();
            }
            catch (Exception) { }
            return 0f;
        }

        public static void WriteAcc(GameItem item, float value)
        {
            try
            {
                if (value < 0.0005f)
                {
                    // 避免把 0 写进标签：空标签在存档序列化时会被丢弃，读回默认 0 即可。
                    if (item.IsTag(Tags.Acc)) item.ModifyTag(Tags.Acc, t => t.SetFloat(0f), true);
                    return;
                }
                item.ModifyTag(Tags.Acc, t => { t.Enable(); t.SetFloat(value); }, true);
            }
            catch (Exception) { }
        }

        /// <summary>玩家是否在机器窗口里手动暂停了这台机器（标签随存档保存，跟机器走）。</summary>
        public static bool IsManualPaused(GameItem item)
        {
            try
            {
                return item != null && item.IsTag(Tags.ManualPaused) && item.GetTagReadonly(Tags.ManualPaused).GetBool();
            }
            catch (Exception) { return false; }
        }

        public static void SetManualPaused(GameItem item, bool paused)
        {
            try
            {
                if (item == null) return;
                item.ModifyTag(Tags.ManualPaused, t => { t.Enable(); t.SetBool(paused); }, true);
            }
            catch (Exception) { }
        }

        public static void SetPaused(GameItem item, PauseReason reason)
        {
            try
            {
                bool wasPaused = IsPaused(item);
                bool nowPaused = reason != PauseReason.None;
                if (wasPaused != nowPaused)
                {
                    // 必须 Enable：只 SetBool 不 Enable 的话 IsTag() 读不到，tooltip 会一直显示"运行中"
                    item.ModifyTag(Tags.Paused, t => { t.Enable(); t.SetBool(nowPaused); }, true);
                }
                if (nowPaused)
                {
                    string key = PauseReasonText.Key(reason);
                    string current = item.IsTag(Tags.PauseReason) ? item.GetTagReadonly(Tags.PauseReason).GetString() : "";
                    if (current != key)
                    {
                        item.ModifyTag(Tags.PauseReason, t => { t.Enable(); t.SetString(key); }, true);
                    }
                }
            }
            catch (Exception) { }
        }

        public static bool IsPaused(GameItem item)
        {
            try { return item.IsTag(Tags.Paused) && item.GetTagReadonly(Tags.Paused).GetBool(); }
            catch (Exception) { return false; }
        }

        /// <summary>非进度型机器"没有料在干活"的标记（由 WorkDetector 判定），UI 显示"等待原料"。</summary>
        public static void SetIdle(GameItem item, bool idle)
        {
            try { item.ModifyTag(Tags.Idle, t => { t.Enable(); t.SetBool(idle); }, true); }
            catch (Exception) { }
        }

        public static bool IsIdle(GameItem item)
        {
            try { return item.IsTag(Tags.Idle) && item.GetTagReadonly(Tags.Idle).GetBool(); }
            catch (Exception) { return false; }
        }

        public static PauseReason ReadPauseReason(GameItem item)
        {
            try
            {
                if (!item.IsTag(Tags.PauseReason)) return PauseReason.None;
                string key = item.GetTagReadonly(Tags.PauseReason).GetString();
                switch (key)
                {
                    case "rt_paused_store_power": return PauseReason.StorePowerOff;
                    case "rt_paused_machine_off": return PauseReason.MachinePoweredOff;
                    case "rt_paused_battery": return PauseReason.NoBatteryPower;
                    case "rt_paused_no_handler": return PauseReason.NoHandler;
                    case "rt_paused_cannot_power": return PauseReason.CannotPower;
                    case "rt_paused_converter_off": return PauseReason.ConverterOff;
                    case "rt_paused_blackout": return PauseReason.Blackout;
                    case "rt_paused_converter_service": return PauseReason.ConverterServiceInactive;
                    case "rt_paused_power_service": return PauseReason.PowerServiceInactive;
                    default: return PauseReason.None;
                }
            }
            catch (Exception) { return PauseReason.None; }
        }

        public static void BumpCycle(GameItem item)
        {
            try
            {
                int n = item.IsTag(Tags.CycleCount) ? item.GetTagReadonly(Tags.CycleCount).GetInt() : 0;
                item.ModifyTag(Tags.CycleCount, t => { t.Enable(); t.SetInt(n + 1); }, true);
            }
            catch (Exception) { }
        }

        public static void WriteLastDay(GameItem item)
        {
            try
            {
                int day = 0;
                try { day = StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0; } catch (Exception) { }
                item.ModifyTag(Tags.LastDay, t => { t.Enable(); t.SetInt(day); }, true);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 进度型机器是否处于"工作中"。不同机器的状态标签不同：
        ///   - 打印机等：MACHINE_STATE_TAG == STATE_WORKING
        ///   - 解序器：DESEQUENCER_STATE_TAG == STATE_DESEQUENCING
        /// 任何读取异常都当作"非工作中"（交给 UI 显示等待/未知），不影响游戏。
        /// </summary>
        public static bool IsWorking(GameItem item)
        {
            try
            {
                if (!item.IsTag(Tags.ProgressTypeMachine)) return false;
                string state = MachineProgressHelper.GetMachineState(item);
                if (state == Tags.StateWorking) return true;
                // 解序器有自己的状态机
                if (item.IsTag(Tags.DesequencerState))
                {
                    string ds = item.GetTagReadonly(Tags.DesequencerState).GetString();
                    if (ds == Tags.Desequencing) return true;
                }
                return false;
            }
            catch (Exception) { return false; }
        }

        public static MachineStatus Describe(GameItem item, MachineRule rule, RuleSet rules)
        {
            var st = new MachineStatus();
            try
            {
                if (item == null || rules == null) { st.Unknown = true; return st; }

                st.Seconds = MachineSpeed.EffectiveSeconds(item, rules.SecondsOf(rule));
                if (st.Seconds <= 0.1f) st.Seconds = 60f;
                // 优先读引擎内存里的实时累积值（帧级更新），避免每 2 秒落盘导致的进度条跳变
                st.Acc = RealtimeEngine.Current != null
                    ? RealtimeEngine.Current.GetLiveAcc(item)
                    : ReadAcc(item);
                st.Paused = IsPaused(item);
                st.Reason = st.Paused ? ReadPauseReason(item) : PauseReason.None;

                // 兜底：标签可能因异常/旧存档未写入，tooltip 以"实时门控结果"再核对一次，
                // 避免出现"进度停住但 UI 显示运行中"的不一致。
                if (!st.Paused)
                {
                    try
                    {
                        PauseReason live = PowerGate.Check(item, rules.BatteryCheck, rule != null && rule.auto && rules.AutoBatteryCheck);
                        if (live != PauseReason.None)
                        {
                            st.Paused = true;
                            st.Reason = live;
                        }
                    }
                    catch (Exception) { }
                }
                st.ProgressType = item.IsTag(Tags.ProgressTypeMachine);
                // 进度型：STATE_READY/非工作 = 空闲；非进度型或自动接管的第三方机器：由 WorkDetector 的 MR_IDLE 判定
                st.Idle = IsIdle(item) || (st.ProgressType && !IsWorking(item));

                if (st.ProgressType)
                {
                    try
                    {
                        var p = MachineProgressHelper.GetProgress(item);
                        st.ProgressCurrent = p.Item1;
                        st.ProgressTarget = p.Item2;
                    }
                    catch (Exception) { }

                    if (st.Idle)
                    {
                        st.Ratio = 0f;
                        st.Remaining = 0f;
                    }
                    else if (st.ProgressTarget > 0)
                    {
                        // 进度已到/超过目标但原版仍不完成：多数情况是输出槽被占用
                        // （如 MachineDesequencer 的 handler 在 outputSlot.childItem != null 时直接 return）
                        if (st.ProgressCurrent >= st.ProgressTarget)
                        {
                            st.OutputBlocked = true;
                            st.Ratio = 1f;
                            st.Remaining = 0f;
                            return st;
                        }
                        int speed = 1;
                        try { speed = item.IsTag(Tags.CurrentSpeed) ? item.GetTagReadonly(Tags.CurrentSpeed).GetInt() : 1; }
                        catch (Exception) { }
                        if (speed < 1) speed = 1;
                        float withinStep = st.Acc / st.Seconds;
                        float progress = (st.ProgressCurrent + withinStep * speed) / (float)st.ProgressTarget;
                        st.Ratio = Clamp01(progress);
                        st.Remaining = Math.Max(0f, (1f - st.Ratio) * st.Seconds);
                    }
                    else
                    {
                        // 进度型但拿不到 target（例如解序器状态机不同）→ 以本周期时间估算
                        st.Ratio = Clamp01(st.Acc / st.Seconds);
                        st.Remaining = Math.Max(0f, st.Seconds - st.Acc);
                    }
                }
                else
                {
                    st.Ratio = Clamp01(st.Acc / st.Seconds);
                    st.Remaining = Math.Max(0f, st.Seconds - st.Acc);
                }
            }
            catch (Exception)
            {
                st.Unknown = true;
            }
            return st;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}
