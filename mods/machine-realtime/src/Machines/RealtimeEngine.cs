using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MachineRealtime
{
    /// <summary>
    /// 实时引擎：每帧累加时间，每 secondsPerCycle 秒重放一次原版"一夜一次"的生产回调。
    /// 双驱动：ModHelper 协程 + Harmony postfix(EmporiumEntry.Update)，同一帧只跑一次。
    /// 累积值在内存里按帧推进，**每 2 秒才落一次标签**（避免每帧写标签触发 UI 刷新/打断拖拽）；
    /// 每次周期结算与暂停状态变化时立即落盘。
    /// </summary>
    internal sealed class RealtimeEngine
    {
        private readonly ModLog _log;
        private readonly RuleSet _rules;
        private readonly NightCycleGuard _guard;
        private readonly List<GameItem> _machines = new List<GameItem>();
        private readonly Dictionary<GameItem, float> _acc = new Dictionary<GameItem, float>();
        private readonly Dictionary<GameItem, float> _lastKick = new Dictionary<GameItem, float>();
        // 自动接管的"进度型"第三方机器：用原版进度值判断有没有真的在推进（避免其标签噪声导致误判）
        private readonly Dictionary<GameItem, long> _autoProgSig = new Dictionary<GameItem, long>();
        private readonly Dictionary<GameItem, int> _autoProgMiss = new Dictionary<GameItem, int>();
        // 读档/新机器首次出现时的"快速空闲探针"：2 秒内签名不变就立刻显示等待原料，不用等满一个周期
        private readonly Dictionary<GameItem, float> _autoProbeTime = new Dictionary<GameItem, float>();
        private readonly Dictionary<GameItem, string> _autoProbeSig = new Dictionary<GameItem, string>();
        private readonly HashSet<GameItem> _autoProbed = new HashSet<GameItem>();
        // 每台机器的"暂停实时"状态（来自机器窗口按钮）
        private readonly HashSet<GameItem> _machinePaused = new HashSet<GameItem>();
        // 自动机器的"等待原料"显示状态（由探针/周期结果决定；与 WorkDetector 内部状态解耦，避免读档重置丢失）
        private readonly Dictionary<GameItem, bool> _autoIdle = new Dictionary<GameItem, bool>();
        private float _refreshTimer;
        private float _statusTimer;
        private float _heartbeatTimer;
        private float _persistTimer = 2f;
        private int _lastFrame = -1;

        public bool Enabled = true;
        public long CyclesInvoked;
        public long FramesTicked;

        /// <summary>玩家用快捷键（空格）手动暂停实时推进；全局生效，不写入存档。</summary>
        public static bool ManualPause;

        /// <summary>当前引擎实例（Tooltip 读取"实时累积值"用，避免 2 秒落盘造成的进度跳变）。</summary>
        public static RealtimeEngine Current;

        /// <summary>玩家设置引用（热键调速用）。</summary>
        public ModSettings Settings;

        public RealtimeEngine(RuleSet rules, NightCycleGuard guard, ModLog log)
        {
            _rules = rules;
            _guard = guard;
            _log = log;
            Current = this;
        }

        /// <summary>读"当前实时累积秒数"：优先内存值（帧级平滑），没有再退回标签。</summary>
        public float GetLiveAcc(GameItem item)
        {
            try
            {
                float value;
                if (_acc.TryGetValue(item, out value)) return value;
                return MachineState.ReadAcc(item);
            }
            catch (Exception) { return 0f; }
        }

        /// <summary>某台机器是否被玩家在机器窗口里单独暂停。</summary>
        public bool IsMachinePaused(GameItem item)
        {
            try { return item != null && _machinePaused.Contains(item); }
            catch (Exception) { return false; }
        }

        public void SetMachinePaused(GameItem item, bool paused)
        {
            if (item == null) return;
            if (paused) _machinePaused.Add(item);
            else _machinePaused.Remove(item);
            _log?.Log(ModInfo.LogPrefix + "machine pause = " + paused + " : " + SafeId(item));
        }

        public IEnumerator Run()
        {
            while (true)
            {
                try { TickFrame(Time.deltaTime); }
                catch (Exception e) { _log?.Warning(ModInfo.LogPrefix + "tick error: " + e.Message); }
                yield return null;
            }
        }

        /// <summary>每帧入口（协程与 Harmony postfix 都调用；同一帧只执行一次）。</summary>
        public void TickFrame(float dt)
        {
            if (Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;
            FramesTicked++;
            try { HandleHotkeys(); } catch (Exception) { }
            Tick(dt);
        }

        /// <summary>快捷键（键位可在 ModConfig 配置）：暂停/恢复 + 调整一圈秒数。打字或拖动物品时忽略。</summary>
        private void HandleHotkeys()
        {
            if (Settings == null || !Enabled) return;
            if (!Settings.GetHotkeysEnabled()) return;

            if (StoreUIManager.Instance != null && StoreUIManager.Instance.IsTyping()) return;
            if (UIDragHandler.isDraggingAnyUI) return;
            if (ItemMouseDragHandler.current != null && ItemMouseDragHandler.current.IsDraggingItem) return;

            KeyCode pauseKey = Settings.GetPauseKey();
            if (pauseKey != KeyCode.None && Input.GetKeyDown(pauseKey))
            {
                ManualPause = !ManualPause;
                _log?.Log(ModInfo.LogPrefix + "manual pause = " + ManualPause
                          + (ManualPause ? " (realtime processing paused)" : " (realtime processing resumed)"));
            }

            string scheme = Settings.GetSpeedKeys();
            if (scheme == "None") return;
            if (scheme == "Brackets")
            {
                if (Input.GetKeyDown(KeyCode.LeftBracket)) AdjustSeconds(-30);
                else if (Input.GetKeyDown(KeyCode.RightBracket)) AdjustSeconds(+30);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus))
            {
                AdjustSeconds(-30);
            }
            else if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus))
            {
                AdjustSeconds(+30);
            }
        }

        private void AdjustSeconds(int delta)
        {
            int current = Settings.GetSecondsPerCycle();
            int next = current + delta;
            if (next < 5) next = 5;
            if (next > 900) next = 900;
            if (next == current) return;
            Settings.SetSecondsPerCycle(next);
            _rules.SecondsOverride = next;
            _rules.DefaultSeconds = next;
            _log?.Log(ModInfo.LogPrefix + "seconds per cycle -> " + next + "s (hotkey)");
        }

        /// <summary>读档/换局时清空内存累积（标签里的值会重新读）。</summary>
        public void ResetCache()
        {
            _acc.Clear();
            _lastKick.Clear();
            _machines.Clear();
            _autoProgSig.Clear();
            _autoProgMiss.Clear();
            _autoProbeTime.Clear();
            _autoProbeSig.Clear();
            _autoProbed.Clear();
            _autoIdle.Clear();
            _machinePaused.Clear();
            _persistTimer = 2f;
            try { WorkDetector.ResetAll(); } catch (Exception) { }
        }

        private void Tick(float dt)
        {
            _heartbeatTimer -= dt;
            if (_heartbeatTimer <= 0f)
            {
                _heartbeatTimer = 30f;
                LogHeartbeat();
            }

            if (!Enabled) return;
            if (_rules == null) return;
            if (!_rules.EnsureLoaded()) return;
            if (!_rules.Enabled) return;

            PlayerStore store;
            try { store = PlayerStore.Instance; }
            catch (Exception) { return; }
            if (store == null) return;

            bool night;
            try { night = CurrentConverterHelper.isNightCycle; }
            catch (Exception) { night = false; }
            if (night)
            {
                if (_guard != null && _guard.IsMasked) _guard.RestoreAll("night-fallback");
                return;
            }

            _refreshTimer -= dt;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = 2f;
                Refresh();
            }

            _statusTimer -= dt;
            if (_statusTimer <= 0f)
            {
                _statusTimer = 30f;
                LogStatus();
            }

            _persistTimer -= dt;
            bool persist = _persistTimer <= 0f;
            if (persist)
            {
                _persistTimer = 2f;
            }

            for (int i = 0; i < _machines.Count; i++)
            {
                GameItem item = _machines[i];
                if (item == null) continue;
                try { Step(item, dt, persist); }
                catch (Exception e)
                {
                    _log?.Warning(ModInfo.LogPrefix + "step '" + SafeId(item) + "' failed: " + e.Message);
                }
            }
        }

        private void LogHeartbeat()
        {
            string store = "null";
            try { store = PlayerStore.Instance == null ? "null" : "ok"; } catch (Exception) { store = "err"; }
            string night = "?";
            try { night = CurrentConverterHelper.isNightCycle ? "true" : "false"; } catch (Exception) { }
            _log?.Log(ModInfo.LogPrefix + "heartbeat: frames=" + FramesTicked
                      + " engine=" + Enabled
                      + " rulesLoaded=" + (_rules != null && _rules.IsLoaded)
                      + " store=" + store + " night=" + night
                      + " matched=" + _machines.Count + " cycles=" + CyclesInvoked);
        }

        private void Refresh()
        {
            _machines.Clear();
            List<GameItem> found = MachineFinder.FindAll(_rules, _log);
            if (found != null && found.Count > 0) _machines.AddRange(found);

            // 长游玩防泄漏：机器被卖掉/移除后，所有以 GameItem 为 key 的缓存都要清掉，
            // 否则读档/换局/反复放置会不断累积旧实例（表现就是"越玩越卡"）。
            var alive = new HashSet<GameItem>(_machines);
            PruneDict(_acc, alive);
            PruneDict(_lastKick, alive);
            PruneDict(_autoProgSig, alive);
            PruneDict(_autoProgMiss, alive);
            PruneDict(_autoProbeTime, alive);
            PruneDict(_autoProbeSig, alive);
            PruneDict(_autoIdle, alive);
            _machinePaused.RemoveWhere(delegate(GameItem key) { return key == null || !alive.Contains(key); });
            if (_autoProbed.Count > alive.Count + 4)
            {
                var dead = new List<GameItem>();
                foreach (GameItem key in _autoProbed)
                {
                    if (!alive.Contains(key)) dead.Add(key);
                }
                for (int i = 0; i < dead.Count; i++) _autoProbed.Remove(dead[i]);
            }
            try { WorkDetector.Prune(alive); } catch (Exception) { }
        }

        /// <summary>把字典里"已经不在引擎匹配结果里"的机器条目清掉（数量不大时跳过，避免每 2 秒白跑）。</summary>
        private static void PruneDict<T>(Dictionary<GameItem, T> dict, HashSet<GameItem> alive)
        {
            if (dict == null || dict.Count <= alive.Count + 4) return;
            var dead = new List<GameItem>();
            foreach (GameItem key in dict.Keys)
            {
                if (key == null || !alive.Contains(key)) dead.Add(key);
            }
            for (int i = 0; i < dead.Count; i++) dict.Remove(dead[i]);
        }

        private float GetAcc(GameItem item)
        {
            float value;
            if (_acc.TryGetValue(item, out value)) return value;
            value = MachineState.ReadAcc(item);
            _acc[item] = value;
            return value;
        }

        private void Step(GameItem item, float dt, bool persist)
        {
            // ResolveFor：显式规则优先；没有显式规则时按批量兼容策略自动接管
            // （machinery 标签 + 至少一段夜间周期回调 + 不在 autoExclude 名单）。
            MachineRule rule = _rules.ResolveFor(item);
            if (rule == null || !rule.enabled) return;
            if (!RuleSet.HasCycleHandler(item)) return;

            if (ManualPause)
            {
                MachineState.SetPaused(item, PauseReason.Manual);
                return;
            }
            if (IsMachinePaused(item))
            {
                MachineState.SetPaused(item, PauseReason.Manual);
                return;
            }

            PauseReason reason = PowerGate.Check(item, _rules.BatteryCheck, rule.auto && _rules.AutoBatteryCheck);
            if (reason != PauseReason.None)
            {
                MachineState.SetPaused(item, reason);
                return;
            }
            MachineState.SetPaused(item, PauseReason.None);

            // 不能因为 STATE_READY 就跳过周期调用：原版很多机器是在周期回调里才启动工序的。
            float seconds = _rules.SecondsOf(rule);
            if (seconds <= 0.1f) return;
            // 按机器自身加工速度（效率类模组/升级会改变 CURRENT_PROCESSING_SPEED_TAG）换算实时周期
            seconds = MachineSpeed.EffectiveSeconds(item, seconds);
            float speed = _rules.SpeedOf(rule);
            bool progressType = item.IsTag(Tags.ProgressTypeMachine);
            // 进度型第三方机器：用"进度值是否变化"判断（它们的标签/子物品可能每秒被自带 Mod 刷新，
            // 用签名会把噪声当成"在干活"，导致无料时一直显示运行中）。
            bool autoProgress = rule.auto && progressType;
            bool useWorkDetector = !progressType;

            // 读档/机器新出现：做一次 2 秒"快速空闲探针"，只影响显示（不调用原版回调）。
            // 解决"读档后机器默认 WORKING、进度 0%，要等满一个周期才更新 UI"的体感问题。
            if (rule.auto && !_autoProbed.Contains(item))
            {
                float started;
                if (!_autoProbeTime.TryGetValue(item, out started))
                {
                    _autoProbeTime[item] = Time.unscaledTime;
                    _autoProbeSig[item] = WorkDetector.AutoSignature(item);
                }
                else if (Time.unscaledTime - started >= 2f)
                {
                    string nowSig = WorkDetector.AutoSignature(item);
                    string beforeSig;
                    _autoProbeSig.TryGetValue(item, out beforeSig);
                    _autoProbed.Add(item);
                    _autoProbeTime.Remove(item);
                    if (beforeSig != null && beforeSig == nowSig && !WorkDetector.IsIdle(item))
                    {
                        WorkDetector.SetIdle(item, true);
                        MachineState.SetIdle(item, true);
                        _autoIdle[item] = true;
                        _acc[item] = 0f;
                        MachineState.WriteAcc(item, 0f);
                        _log?.Log(ModInfo.LogPrefix + "auto probe idle: " + SafeId(item)
                                  + " (no state change 2s after load; UI shows waiting)");
                    }
                }
            }

            // 非进度型机器（熔炉等）：用"库存签名"判断有没有料在干活。
            //  - 玩家放料/取料（快速签名变化）→ 从 0 开始计时，等满一个周期才产出（不做即时结算，
            //    否则熔炉会"瞬间完成"；这是和进度型机器 kickstart 语义不同的地方）；
            //  - 连续几次周期回调都没有改变任何物品/标签 → 判定空闲，UI 显示"等待原料"，进度条不再假走。
            if (useWorkDetector && !rule.auto)
            {
                if (WorkDetector.QuickChanged(item))
                {
                    WorkDetector.Resync(item);
                    WorkDetector.SetIdle(item, false);
                    MachineState.SetIdle(item, false);
                    _acc[item] = 0f;
                    MachineState.WriteAcc(item, 0f);
                    _log?.Log(ModInfo.LogPrefix + "input changed: " + SafeId(item)
                              + " (start a fresh cycle, produce after " + seconds.ToString("0") + "s)");
                    return;
                }
                if (WorkDetector.IsIdle(item))
                {
                    MachineState.SetIdle(item, true);
                    return;
                }
            }
            else if (useWorkDetector)
            {
                // 自动接管的机器：空闲时**不 return**——仍按周期调用回调，
                // 这样放料后下一个周期能检测到状态变化并自动恢复；UI 用 MR_IDLE 显示"等待原料"。
                bool idle;
                if (!_autoIdle.TryGetValue(item, out idle)) idle = WorkDetector.IsIdle(item);
                if (WorkDetector.IsIdle(item)) idle = true;
                MachineState.SetIdle(item, idle);
            }

            // 自动接管的进度型机器：跟踪原版进度值变化；连续 2 个周期进度不变 → 视为等待原料。
            // 注意：此处**不 return**，仍按周期调用回调，这样放料后下一个周期就能检测到进度变化并恢复。
            if (autoProgress)
            {
                long sig = AutoProgressSignature(item);
                long prevSig;
                bool changed = !_autoProgSig.TryGetValue(item, out prevSig) || prevSig != sig;
                _autoProgSig[item] = sig;
                if (changed)
                {
                    _autoProgMiss[item] = 0;
                    if (WorkDetector.IsIdle(item) || MachineState.IsIdle(item))
                    {
                        WorkDetector.SetIdle(item, false);
                        MachineState.SetIdle(item, false);
                        _log?.Log(ModInfo.LogPrefix + "auto resume: " + SafeId(item) + " (progress advanced)");
                    }
                }
            }

            // 条件达成"即时启动"：进度型机器在 READY 且 chip/材料/CanStart 都满足时，
            // 不等下一个周期，立刻调用一次原版回调把工序启动起来（否则最多要等满一圈才反应）。
            // 用 10 秒冷却防止"条件看似满足但原版仍不启动"时每帧反复调用。
            bool kickstarted = false;
            // 自动接管的第三方机器不做 kickstart：它们的启动条件未知，强行调用可能反复空转。
            if (!rule.auto && item.IsTag(Tags.ProgressTypeMachine) && ProgressStartReady(item))
            {
                float now = Time.unscaledTime;
                float lastKick;
                bool allowed = !_lastKick.TryGetValue(item, out lastKick) || (now - lastKick) > 10f;
                if (allowed && MachineProgressHelper.GetMachineState(item) != Tags.StateWorking)
                {
                    _lastKick[item] = now;
                    string stateBefore = SafeProgress(item);
                    VanillaCycle.Invoke(item, _rules.SimulateNightContext, _rules.UpdateStolenOnCycle);
                    MachineState.BumpCycle(item);
                    MachineState.WriteLastDay(item);
                    CyclesInvoked++;
                    _acc[item] = 0f;
                    MachineState.WriteAcc(item, 0f);
                    kickstarted = true;
                    _log?.Log(ModInfo.LogPrefix + "kickstart: " + SafeId(item)
                              + " (READY + conditions met)  " + stateBefore + " -> " + SafeProgress(item));
                }
            }

            float acc = GetAcc(item) + dt * speed;
            if (kickstarted) acc = dt * speed;
            int guard = 0;
            while (acc >= seconds && guard++ < 8)
            {
                acc -= seconds;
                string before = SafeProgress(item);
                // 非进度型机器：先做赃物刷新（原版 EndNight 的前置步骤），再取签名；
                // 否则赃物标签的变化会被误判成"这台机器干活了"，空闲检测永远不触发。
                if (!progressType && _rules.UpdateStolenOnCycle) VanillaCycle.UpdateStolen(item);
                string sigBefore = useWorkDetector ? WorkDetector.FullSignature(item, rule.auto) : null;
                long progBefore = autoProgress ? AutoProgressSignature(item) : 0;
                VanillaCycle.Invoke(item, _rules.SimulateNightContext, useWorkDetector && _rules.UpdateStolenOnCycle);
                MachineState.BumpCycle(item);
                MachineState.WriteLastDay(item);
                CyclesInvoked++;
                string after = SafeProgress(item);
                _log?.Log(ModInfo.LogPrefix + "cycle fired: " + SafeId(item) + " (now " + CyclesInvoked + " total)"
                          + "  " + before + " -> " + after);
                MachineState.WriteAcc(item, acc);   // 周期结算立即落盘

                if (autoProgress)
                {
                    long progAfter = AutoProgressSignature(item);
                    int miss;
                    _autoProgMiss.TryGetValue(item, out miss);
                    if (progAfter == progBefore)
                    {
                        miss++;
                    }
                    else
                    {
                        miss = 0;
                        _autoProgSig[item] = progAfter;
                    }
                    _autoProgMiss[item] = miss;
                    if (miss >= 1 && !WorkDetector.IsIdle(item))
                    {
                        WorkDetector.SetIdle(item, true);
                        MachineState.SetIdle(item, true);
                        _autoIdle[item] = true;
                        _acc[item] = 0f;
                        MachineState.WriteAcc(item, 0f);
                        _log?.Log(ModInfo.LogPrefix + "auto idle: " + SafeId(item)
                                  + " (progress unchanged after a cycle; waiting for materials)");
                    }
                }

                if (useWorkDetector)
                {
                    bool changed = WorkDetector.OnCycle(item, sigBefore, rule.auto);
                    if (rule.auto)
                    {
                        // 自动机器：用引擎侧状态记录显示（不回 return，保证放料后下个周期能恢复）
                        _autoIdle[item] = WorkDetector.IsIdle(item);
                        MachineState.SetIdle(item, _autoIdle[item]);
                        if (changed)
                        {
                            _acc[item] = 0f;
                            MachineState.WriteAcc(item, 0f);
                        }
                    }
                    else if (WorkDetector.IsIdle(item))
                    {
                        _acc[item] = 0f;
                        MachineState.WriteAcc(item, 0f);
                        MachineState.SetIdle(item, true);
                        _log?.Log(ModInfo.LogPrefix + "idle: " + SafeId(item) + " (no material / no change)");
                        return;
                    }
                }
            }
            _acc[item] = acc;

            if (persist)
            {
                MachineState.WriteAcc(item, acc);
            }
        }

        public IReadOnlyList<GameItem> MatchedMachines
        {
            get { return _machines; }
        }

        /// <summary>每 30 秒打一次各机器的实时状态，便于实机诊断。</summary>
        private void LogStatus()
        {
            if (_machines.Count == 0) return;
            for (int i = 0; i < _machines.Count; i++)
            {
                GameItem item = _machines[i];
                if (item == null) continue;
                try
                {
                    string id = SafeId(item);
                    string state = "-";
                    string progress = "-";
                    if (item.IsTag(Tags.ProgressTypeMachine))
                    {
                        try { state = MachineProgressHelper.GetMachineState(item); } catch (Exception) { }
                        try
                        {
                            var p = MachineProgressHelper.GetProgress(item);
                            progress = p.Item1 + "/" + p.Item2;
                        }
                        catch (Exception) { }
                    }
                    MachineRule rule = _rules.ResolveFor(item);
                    string diag = item.IsTag(Tags.ProgressTypeMachine) ? ProgressDiag(item) : "";
                    string converter = PowerGate.DescribeConverter(item);
                    string canPower = "?";
                    string battery = "-";
                    try
                    {
                        GameSlotInventory slot = MachineHelper.GetBatterySlot(item);
                        canPower = MachineHelper.CanPower(item, slot) ? "true" : "false";
                        if (slot != null && slot.childItem != null) battery = slot.childItem.identifier;
                    }
                    catch (Exception) { }
                    _log?.Log(ModInfo.LogPrefix + "status " + id
                              + ": acc=" + GetAcc(item).ToString("0.0")
                              + "/" + MachineSpeed.EffectiveSeconds(item, _rules.SecondsOf(rule)).ToString("0") + "s"
                              + " state=" + state + " progress=" + progress
                              + " canPower=" + canPower + " battery=" + battery
                              + " batteryDriven=" + PowerGate.IsBatteryDriven(item)
                              + (string.IsNullOrEmpty(diag) ? "" : " diag[" + diag + "]")
                              + " " + converter
                              + " paused=" + MachineState.IsPaused(item)
                              + (MachineState.IsPaused(item) ? "(" + MachineState.ReadPauseReason(item) + ")" : "")
                              + " idle=" + MachineState.IsIdle(item)
                              + (rule != null && rule.auto ? " (auto)" : ""));
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 进度型机器"为什么没启动"的诊断：chip 是否存在、附加材料是否齐、CanStart 是否通过。
        /// 对应 MachinePrinter.&lt;Printer&gt;b__4 里 STATE_READY 分支的三个条件。
        /// </summary>
        private static string ProgressDiag(GameItem machine)
        {
            try
            {
                List<GameItem> children = machine.FindAllChildItems();
                GameItem chip = null;
                var ids = new List<string>();
                if (children != null)
                {
                    foreach (GameItem c in children)
                    {
                        if (c == null) continue;
                        try
                        {
                            if (chip == null && c.IsTag(MachineProgressHelper.PROGRESS_ITEM_TAG)) chip = c;
                            ids.Add(c.identifier + "x" + c.unitCount);
                        }
                        catch (Exception) { }
                    }
                }
                if (chip == null)
                {
                    return "chip=NONE items=" + string.Join(",", ids.ToArray());
                }
                bool hasAdd = false, canStart = false;
                try { hasAdd = MachineProgressHelper.HasRequiredAdditionalItems(chip, children); } catch (Exception) { }
                try { canStart = MachineProgressHelper.CanStart(chip, machine); } catch (Exception) { }
                string reqTags = "";
                try
                {
                    var tags = MachineProgressHelper.GetRequiredMachineTags(chip);
                    if (tags != null) reqTags = string.Join(",", tags.ToArray());
                }
                catch (Exception) { }
                return "chip=" + chip.identifier + " hasAdd=" + hasAdd + " canStart=" + canStart
                       + " reqTags=[" + reqTags + "] items=" + string.Join(",", ids.ToArray());
            }
            catch (Exception e)
            {
                return "diagError:" + e.Message;
            }
        }

        /// <summary>
        /// 进度型机器是否"已满足原版启动条件"（对应 MachinePrinter.&lt;Printer&gt;b__4 的 READY 分支）：
        /// chip 存在 + 附加材料齐 + CanStart。用于条件达成时立即启动，而不是干等一个周期。
        /// </summary>
        private static bool ProgressStartReady(GameItem machine)
        {
            try
            {
                List<GameItem> children = machine.FindAllChildItems();
                if (children == null) return false;
                GameItem chip = null;
                foreach (GameItem c in children)
                {
                    if (c == null) continue;
                    if (c.IsTag(MachineProgressHelper.PROGRESS_ITEM_TAG)) { chip = c; break; }
                }
                if (chip == null) return false;
                if (!MachineProgressHelper.HasRequiredAdditionalItems(chip, children)) return false;
                if (!MachineProgressHelper.CanStart(chip, machine)) return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string SafeId(GameItem item)
        {
            try { return item.identifier ?? "?"; } catch (Exception) { return "?"; }
        }

        /// <summary>自动接管的进度型机器：只取原版进度值做签名（不掺入其它标签，避免第三方 Mod 每秒刷新造成噪声）。</summary>
        private static long AutoProgressSignature(GameItem item)
        {
            try
            {
                var p = MachineProgressHelper.GetProgress(item);
                return ((long)p.Item1 << 32) ^ (uint)p.Item2;
            }
            catch (Exception) { return 0L; }
        }

        /// <summary>进度型机器的 "state current/target" 摘要，用于日志对比周期调用前后的变化。</summary>
        private static string SafeProgress(GameItem item)
        {
            try
            {
                if (!item.IsTag(Tags.ProgressTypeMachine)) return "n/a";
                string state = "?";
                try { state = MachineProgressHelper.GetMachineState(item); } catch (Exception) { }
                int cur = 0, tgt = 0;
                try
                {
                    var p = MachineProgressHelper.GetProgress(item);
                    cur = p.Item1; tgt = p.Item2;
                }
                catch (Exception) { }
                return state + " " + cur + "/" + tgt;
            }
            catch (Exception) { return "?"; }
        }
    }
}
