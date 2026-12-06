using System;
using System.Collections.Generic;
using System.Text;

namespace MachineRealtime
{
    /// <summary>
    /// "有没有料在干活"的通用检测（用于非进度型机器，例如熔炉）。
    /// 原理：
    ///   - 周期回调执行前后各取一次机器（含子物品）的完整状态签名；
    ///   - 签名变化 = 这次回调真的消耗/产出了东西 → 判定为"在干活"；
    ///   - 连续 N 次没变化 → 判定为"等待原料/空闲"，UI 不再假走进度条；
    ///   - 同时监听"快速签名"（子物品 id+数量）：一旦玩家放料/取料就立刻 kickstart 一次，
    ///     不用等下一个周期。
    /// 全部包在 try/catch 里，异常时退化为"视为有料"，绝不影响游戏。
    /// </summary>
    internal static class WorkDetector
    {
        private const int IdleAfterMisses = 2;

        private sealed class State
        {
            public string Quick;
            public string Full;
            public int Misses;
            public bool Idle;
        }

        private static readonly Dictionary<GameItem, State> States = new Dictionary<GameItem, State>();

        public static void ResetAll()
        {
            try { States.Clear(); } catch (Exception) { }
        }

        public static void Prune(ICollection<GameItem> alive)
        {
            try
            {
                var aliveSet = alive as HashSet<GameItem>;
                if (DiffLogged.Count > (aliveSet != null ? aliveSet.Count : alive.Count) + 4)
                {
                    var deadDiff = new List<GameItem>();
                    foreach (GameItem key in DiffLogged.Keys)
                    {
                        if (key == null || !alive.Contains(key)) deadDiff.Add(key);
                    }
                    for (int i = 0; i < deadDiff.Count; i++) DiffLogged.Remove(deadDiff[i]);
                }

                if (States.Count <= alive.Count + 4) return;
                var dead = new List<GameItem>();
                foreach (GameItem key in States.Keys)
                {
                    if (!alive.Contains(key)) dead.Add(key);
                }
                for (int i = 0; i < dead.Count; i++) States.Remove(dead[i]);
            }
            catch (Exception) { }
        }

        private static State Get(GameItem item)
        {
            State s;
            if (!States.TryGetValue(item, out s))
            {
                s = new State();
                States[item] = s;
            }
            return s;
        }

        public static bool IsIdle(GameItem item)
        {
            try
            {
                State s;
                return States.TryGetValue(item, out s) && s.Idle;
            }
            catch (Exception) { return false; }
        }

        public static void SetIdle(GameItem item, bool idle)
        {
            try
            {
                State s = Get(item);
                s.Idle = idle;
                if (idle) s.Misses = IdleAfterMisses;
            }
            catch (Exception) { }
        }

        /// <summary>子物品 id + 数量的快速签名；变化通常意味着玩家放料/取料，需要立即 kickstart。
        /// autoMode=true 时返回 AutoSignature（只比机器自身标签/过滤后子物品），避免代理电池噪声。</summary>
        public static string QuickSignature(GameItem item, bool autoMode = false)
        {
            if (autoMode) return AutoSignature(item);
            return ChildSignature(item, false);
        }

        /// <summary>完整签名：快速签名 + 机器与子物品的标签值（检测液体等"不改变物品数量"的变化）。
        /// autoMode=true 时只比较"过滤后的子物品 id+数量"，不掺标签——第三方 Mod 常每秒刷自己的标签，
        /// 掺进来会导致空闲检测永远不触发（表现为"无料也显示运行中"）。</summary>
        public static string FullSignature(GameItem item, bool autoMode = false)
        {
            if (autoMode) return AutoSignature(item);
            try
            {
                List<GameItem> children = item.FindAllChildItems();
                if (children == null) return "";
                children.Sort((a, b) => string.Compare(a.identifier, b.identifier, StringComparison.Ordinal));
                var sb = new StringBuilder();
                if (!autoMode) AppendTags(sb, item);
                foreach (GameItem c in children)
                {
                    if (c == null) continue;
                    if (autoMode && IsVolatileChild(item, c)) continue;
                    sb.Append(c.identifier).Append('#').Append(c.unitCount).Append('|');
                    if (!autoMode) AppendTags(sb, c);
                }
                return sb.ToString();
            }
            catch (Exception) { return ""; }
        }

        /// <summary>自动接管机器的专用签名：
        /// 优先比对"机器自身的标签"（排除每秒刷新的供电/赃物类标签）——第三方机器一般把自己的进度/状态记在
        /// 自己的标签里（例如 multi_desequencer 的 PROG_TAG），这样不会被"自动补料/代理电池"造成的子物品变化干扰；
        /// 若机器没有任何可用标签，则退回"过滤后的子物品 id+数量"。</summary>
        public static string AutoSignature(GameItem item)
        {
            try
            {
                var sb = new StringBuilder();
                TagSystem state = item.state;
                if (state != null && state.dict != null)
                {
                    var keys = new List<string>(state.dict.Keys);
                    keys.Sort(StringComparer.Ordinal);
                    foreach (string key in keys)
                    {
                        if (IsVolatileTag(key)) continue;
                        TagState t;
                        if (!state.dict.TryGetValue(key, out t) || t == null) continue;
                        sb.Append(key).Append('=')
                          .Append(t.valueEnabled ? 1 : 0).Append(',')
                          .Append(t.valueInt).Append(',')
                          .Append(t.valueFloat.ToString("0.###")).Append(',')
                          .Append(t.valueBool ? 1 : 0).Append(',')
                          .Append(t.valueString ?? "").Append(';');
                    }
                }
                if (sb.Length > 0) return sb.ToString();

                // 没有可用标签 → 退回子物品（已过滤易变项）
                return ChildSignature(item, true);
            }
            catch (Exception) { return ""; }
        }

        private static string ChildSignature(GameItem item, bool autoMode)
        {
            try
            {
                List<GameItem> children = item.FindAllChildItems();
                if (children == null) return "";
                children.Sort((a, b) => string.Compare(a.identifier, b.identifier, StringComparison.Ordinal));
                var sb = new StringBuilder();
                foreach (GameItem c in children)
                {
                    if (c == null) continue;
                    if (autoMode && IsVolatileChild(item, c)) continue;
                    sb.Append(c.identifier).Append('#').Append(c.unitCount).Append(';');
                }
                return sb.ToString();
            }
            catch (Exception) { return ""; }
        }

        private static bool IsVolatileTag(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            if (key.StartsWith("MR_", StringComparison.Ordinal)) return true;
            string k = key.ToUpperInvariant();
            if (k.Contains("POWER")) return true;
            if (k.Contains("RECEIV")) return true;
            if (k.Contains("STOLEN")) return true;
            if (k.Contains("HEAT")) return true;
            if (k.Contains("BLACKOUT")) return true;
            if (k.Contains("SIPHON")) return true;
            if (k.Contains("PROXY")) return true;
            if (k.Contains("CONVERTER")) return true;
            // 第三方/增强 Mod 会持续刷新的属性类标签（速度加成、性能/质量百分比、性价比等）。
            // 这些不是"机器在干活"的信号，混进签名会导致空闲检测永远不触发。
            if (k.Contains("SPEED")) return true;
            if (k.Contains("PERCENT")) return true;
            if (k.Contains("BONUS")) return true;
            if (k.Contains("PERFORMANCE")) return true;
            if (k.Contains("QUALITY")) return true;
            if (k.Contains("RATIO")) return true;
            if (k.Contains("ATTRACTIVENESS")) return true;
            if (k.Contains("DRAWN")) return true;
            return false;
        }

        /// <summary>该子物品是否属于"每秒/每帧都会变化"的供电/代理类物品（自动接管时从签名里排除）。</summary>
        private static bool IsVolatileChild(GameItem machine, GameItem child)
        {
            try
            {
                if (child == null) return true;
                string id = child.identifier;
                if (string.IsNullOrEmpty(id)) return true;

                GameSlotInventory batterySlot = MachineHelper.GetBatterySlot(machine);
                if (batterySlot != null && batterySlot.childItem == child) return true;

                if (id == "current_converter") return true;
                if (id.IndexOf("siphon", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (id.IndexOf("proxy", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (id.IndexOf("battery", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (id.StartsWith("energy_cell", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
            catch (Exception) { return false; }
        }

        /// <summary>机器里"非易变"子物品数量（电池/转换器/代理等不算原料）。用于空料判定。</summary>
        public static int MaterialChildCount(GameItem item)
        {
            try
            {
                List<GameItem> children = item.FindAllChildItems();
                if (children == null) return 0;
                int count = 0;
                for (int i = 0; i < children.Count; i++)
                {
                    GameItem c = children[i];
                    if (c == null) continue;
                    if (IsVolatileChild(item, c)) continue;
                    count++;
                }
                return count;
            }
            catch (Exception) { return 0; }
        }

        private static void AppendTags(StringBuilder sb, GameItem item)
        {
            try
            {
                TagSystem state = item.state;
                if (state == null || state.dict == null) return;
                var keys = new List<string>(state.dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                foreach (string key in keys)
                {
                    // 排除本 Mod 自己的状态标签：我们自己每次都会写 MR_CYCLE / MR_LAST_DAY / MR_ACC 等，
                    // 若计入签名，会导致"每次周期签名都变化"→ 永远无法判定空闲（假进度条就是这么来的）。
                    if (key.StartsWith("MR_", StringComparison.Ordinal)) continue;
                    TagState t;
                    if (!state.dict.TryGetValue(key, out t) || t == null) continue;
                    sb.Append(key).Append('=')
                      .Append(t.valueEnabled ? 1 : 0).Append(',')
                      .Append(t.valueInt).Append(',')
                      .Append(t.valueFloat.ToString("0.###")).Append(',')
                      .Append(t.valueBool ? 1 : 0).Append(',')
                      .Append(t.valueString ?? "").Append(';');
                }
            }
            catch (Exception) { }
        }

        /// <summary>快速签名变化 → 返回 true（表示玩家放了料/取了料，应当立即 kickstart）。</summary>
        public static bool QuickChanged(GameItem item, bool autoMode = false)
        {
            try
            {
                string quick = QuickSignature(item, autoMode);
                State s = Get(item);
                bool changed = s.Quick != null && s.Quick != quick;
                s.Quick = quick;
                if (changed)
                {
                    s.Idle = false;
                    s.Misses = 0;
                    s.Full = FullSignature(item, autoMode);
                }
                return changed;
            }
            catch (Exception) { return false; }
        }

        private static readonly Dictionary<GameItem, int> DiffLogged = new Dictionary<GameItem, int>();

        /// <summary>周期回调执行后调用：对比完整签名判断这次是否真的干活。同步更新快速签名，避免
        /// "自己的产出改变了子物品列表 → 下一帧又被当成玩家放料" 的连锁误判。
        /// beforeSignature 由调用方在 invoke 之前取（避免把我们自己的 MR_* 标签写入算作"有变化"）。</summary>
        public static bool OnCycle(GameItem item, string beforeSignature, bool autoMode = false)
        {
            try
            {
                State s = Get(item);
                string before = beforeSignature ?? s.Full;
                string after = FullSignature(item, autoMode);
                s.Full = after;
                s.Quick = QuickSignature(item, autoMode);
                if (before != null && before == after)
                {
                    s.Misses++;
                    if (s.Misses >= IdleAfterMisses)
                    {
                        s.Idle = true;
                    }
                    return false;
                }
                else
                {
                    s.Misses = 0;
                    s.Idle = false;
                    LogSignatureDiff(item, before, after);
                    return true;
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>诊断：签名"有变化"时打印差异片段，便于定位是哪个标签在制造假变化。</summary>
        private static void LogSignatureDiff(GameItem item, string before, string after)
        {
            try
            {
                int count;
                DiffLogged.TryGetValue(item, out count);
                count++;
                DiffLogged[item] = count;
                if (count > 6 && count % 100 != 0) return;

                string snippet = "";
                if (before != null && after != null)
                {
                    int i = 0;
                    int max = Math.Min(before.Length, after.Length);
                    while (i < max && before[i] == after[i]) i++;
                    int start = Math.Max(0, i - 40);
                    string b = before.Substring(start, Math.Min(120, before.Length - start));
                    string a = after.Substring(start, Math.Min(120, after.Length - start));
                    snippet = " @ " + i + " before[" + b + "] after[" + a + "]";
                }
                MachineRealtimeMod mod = MachineRealtimeMod.Instance;
                string id = "?";
                try { id = item.identifier; } catch (Exception) { }
                mod?.Log?.Log(ModInfo.LogPrefix + "sigdiff " + id + " #" + count + snippet);
            }
            catch (Exception) { }
        }

        /// <summary>外部（kickstart 等）改变机器状态后，把签名重新对齐，避免把自身改动误判成"玩家操作"。</summary>
        public static void Resync(GameItem item, bool autoMode = false)
        {
            try
            {
                State s = Get(item);
                s.Quick = QuickSignature(item, autoMode);
                s.Full = FullSignature(item, autoMode);
                s.Misses = 0;
            }
            catch (Exception) { }
        }
    }
}
