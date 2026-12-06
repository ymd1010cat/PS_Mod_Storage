using System;
using System.Collections.Generic;

namespace MachineRealtime
{
    /// <summary>枚举当前存档里"属于我们管的机器"。</summary>
    internal static class MachineFinder
    {
        public static List<GameItem> FindAll(RuleSet rules, ModLog log)
        {
            var result = new List<GameItem>();
            if (rules == null) return result;

            List<GameItem> candidates = null;
            try
            {
                PlayerStore store = PlayerStore.Instance;
                if (store != null) candidates = store.FindAllItem(true);
            }
            catch (Exception e)
            {
                log?.Warning(ModInfo.LogPrefix + "FindAllItem failed: " + e.Message);
                return result;
            }
            if (candidates == null) return result;

            foreach (GameItem item in candidates)
            {
                if (item == null) continue;
                try
                {
                    if (!RuleSet.IsMachineLike(item)) continue;
                    // 关键：ResolveFor 会在"无显式规则"时按批量兼容策略自动生成规则
                    // （带 machinery 标签 + 至少一段夜间周期回调，且不在排除名单）。
                    MachineRule rule = rules.ResolveFor(item);
                    if (rule == null || !rule.enabled) continue;
                    if (!RuleSet.HasCycleHandler(item)) continue;
                    result.Add(item);
                }
                catch (Exception) { }
            }
            return result;
        }

        /// <summary>列出"是机器、有夜间回调、但没有被接管（无显式规则且未自动接管）"的机器（调试用）。</summary>
        public static List<string> FindUnmatched(RuleSet rules, ModLog log)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            List<GameItem> all;
            try
            {
                PlayerStore store = PlayerStore.Instance;
                if (store == null) return names;
                all = store.FindAllItem(true);
            }
            catch (Exception e)
            {
                log?.Warning(ModInfo.LogPrefix + "FindAllItem(raw) failed: " + e.Message);
                return names;
            }
            if (all == null) return names;

            foreach (GameItem item in all)
            {
                if (item == null) continue;
                try
                {
                    if (!RuleSet.IsMachineLike(item)) continue;
                    if (!RuleSet.HasCycleHandler(item)) continue;
                    string id = item.identifier ?? "?";
                    if (rules != null && rules.ResolveFor(item) != null) continue;
                    if (seen.Add(id)) names.Add(id);
                }
                catch (Exception) { }
            }
            names.Sort(StringComparer.Ordinal);
            return names;
        }
    }
}
