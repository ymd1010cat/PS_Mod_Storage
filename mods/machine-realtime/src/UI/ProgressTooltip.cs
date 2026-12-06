using System;
using System.Collections.Generic;

namespace MachineRealtime
{
    /// <summary>
    /// tooltip 进度条 UI（M4）。
    /// 用原版 ModHook.OnCreateTooltipLate + RichTextBuilder.AddProgressBar 绘制，风格与原版机器 tooltip 一致。
    /// 防御性：整个渲染链路层层 try-catch；任何异常只降级为"未知状态"文字，绝不把异常抛进游戏 UI。
    /// </summary>
    internal sealed class ProgressTooltip
    {
        private readonly RuleSet _rules;
        private readonly ModLog _log;
        private readonly HashSet<string> _loggedIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _unknownLogged = new HashSet<string>(StringComparer.Ordinal);
        private int _errorCount;
        private bool _installed;

        public ProgressTooltip(RuleSet rules, ModLog log)
        {
            _rules = rules;
            _log = log;
        }

        public void Install()
        {
            if (_installed) return;
            ModHook.OnCreateTooltipLate += OnTooltipLate;
            _installed = true;
        }

        public void Uninstall()
        {
            if (!_installed) return;
            ModHook.OnCreateTooltipLate -= OnTooltipLate;
            _installed = false;
        }

        private void OnTooltipLate(RichTextBuilder builder, GameItem item)
        {
            try
            {
                Render(builder, item);
            }
            catch (Exception e)
            {
                // 最外层兜底：任何异常都只在 tooltip 里加一行"未知状态"，绝不冒泡到游戏 UI
                ReportError(e);
                try { AppendUnknown(builder); } catch (Exception) { }
            }
        }

        private void Render(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item == null) return;
            if (_rules == null) return;
            if (!_rules.EnsureLoaded()) return;
            if (!RuleSet.IsMachineLike(item)) return;

            MachineRule rule = _rules.ResolveFor(item);
            if (rule == null || !rule.enabled) return;
            if (!RuleSet.HasCycleHandler(item)) return;

            MachineStatus st = MachineState.Describe(item, rule, _rules);
            if (st.Unknown)
            {
                LogUnknownOnce(item);
                AppendUnknown(builder);
                return;
            }

            string id = item.identifier ?? "?";
            if (_loggedIds.Add(id))
            {
                _log?.Log(ModInfo.LogPrefix + "tooltip injected for machine '" + id + "' (rule=" + rule.id + ")");
            }

            RenderStateLine(builder, st, id);
            // 空闲（等待原料）只显示状态行，不画空进度条（避免"[        ]"这种空槽视觉噪音）
            if (st.Idle) return;

            RenderProgressBar(builder, st);
            builder.NextLine();       // 进度条单独一行
            RenderDetail(builder, st);
            // 收尾换行：否则原版 tooltip 的后续内容（产出说明等）会直接接在
            // "进度: 66% (21s)" 后面，变成"进度: 66% (21s)放入容器后即可产出水..."。
            builder.NextLine();
        }

        // ---------------- 渲染：状态行 ----------------

        private void RenderStateLine(RichTextBuilder builder, MachineStatus st, string id)
        {
            try
            {
                builder.NextLine();

                string tag = Loc("rt_ui_tag");                       // [实时]
                string state;
                RenderHandler.ColorPalette color;

                if (st.Paused)
                {
                    state = Loc("rt_ui_paused") + "：" + Loc(PauseReasonText.Key(st.Reason));
                    color = RenderHandler.ColorPalette.LightRed;
                }
                else if (st.OutputBlocked)
                {
                    state = Loc("rt_ui_output_blocked");
                    color = RenderHandler.ColorPalette.Orange;
                }
                else if (st.Idle)
                {
                    state = Loc("rt_ui_waiting");
                    color = RenderHandler.ColorPalette.Yellow;
                }
                else
                {
                    state = Loc("rt_ui_running");
                    color = RenderHandler.ColorPalette.LightGreen;
                }

                builder.Add(tag + " " + state,
                    color, "", true, false, false, false,
                    RenderHandler.ColorPalette.None,
                    RenderHandler.ColorPalette.None,
                    RenderHandler.ColorPalette.None);
                // 状态行单独一行，进度条另起一行（避免"[实时] 运行中[####----] 进度: ..."挤在一起）
                builder.NextLine();
            }
            catch (Exception e)
            {
                ReportError(e);
                SafeAddText(builder, Loc("rt_ui_unknown"), RenderHandler.ColorPalette.Gray);
            }
        }

        // ---------------- 渲染：进度条 ----------------

        private void RenderProgressBar(RichTextBuilder builder, MachineStatus st)
        {
            try
            {
                float ratio = Clamp01(st.Ratio);
                RenderHandler.ColorPalette fill;
                RenderHandler.ColorPalette background;

                if (st.Paused)
                {
                    fill = RenderHandler.ColorPalette.Red;
                    background = RenderHandler.ColorPalette.VeryDarkRed;
                }
                else if (st.OutputBlocked)
                {
                    fill = RenderHandler.ColorPalette.Orange;
                    background = RenderHandler.ColorPalette.VeryDarkGray;
                }
                else if (st.Idle)
                {
                    fill = RenderHandler.ColorPalette.Yellow;
                    background = RenderHandler.ColorPalette.VeryDarkGray;
                }
                else
                {
                    fill = RenderHandler.ColorPalette.LightGreen;
                    background = RenderHandler.ColorPalette.VeryDarkGreen;
                }

                // AddProgressBar(ratio, length, color, backgroundColor, style, end, addFullLength, bold)
                builder.AddProgressBar(ratio, 20, fill, background, null, " ", true, false);
            }
            catch (Exception e)
            {
                ReportError(e);
            }
        }

        // ---------------- 渲染：百分比 + 剩余秒 ----------------

        private void RenderDetail(RichTextBuilder builder, MachineStatus st)
        {
            try
            {
                string text;
                if (st.OutputBlocked)
                {
                    text = Loc("rt_ui_output_blocked_detail");
                }
                else if (st.Idle)
                {
                    return;   // "等待原料"状态下不显示无意义的 0% / 0s
                }
                if (st.ProgressType && st.ProgressTarget <= 0 && !st.Paused)
                {
                    text = Loc("rt_ui_detail_unknown");
                }
                else
                {
                    int pct = (int)Math.Round(Clamp01(st.Ratio) * 100f);
                    int seconds = (int)Math.Ceiling(Math.Max(0f, st.Remaining));
                    text = Loc("rt_ui_detail", pct, seconds);
                }
                RenderHandler.ColorPalette color = st.Paused
                    ? RenderHandler.ColorPalette.LightRed
                    : RenderHandler.ColorPalette.VeryLightGray;

                builder.Add(" " + text, color, "", false, false, false, false,
                    RenderHandler.ColorPalette.None,
                    RenderHandler.ColorPalette.None,
                    RenderHandler.ColorPalette.None);
            }
            catch (Exception e)
            {
                ReportError(e);
            }
        }

        // ---------------- 兜底 ----------------

        private void AppendUnknown(RichTextBuilder builder)
        {
            if (builder == null) return;
            try
            {
                builder.NextLine();
                SafeAddText(builder, Loc("rt_ui_tag") + " " + Loc("rt_ui_unknown"), RenderHandler.ColorPalette.Gray);
            }
            catch (Exception e)
            {
                ReportError(e);
            }
        }

        private static void SafeAddText(RichTextBuilder builder, string text, RenderHandler.ColorPalette color)
        {
            try
            {
                builder.Add(text, color, "", false, false, false, false,
                    RenderHandler.ColorPalette.None,
                    RenderHandler.ColorPalette.None,
                    RenderHandler.ColorPalette.None);
            }
            catch (Exception) { }
        }

        private void ReportError(Exception e)
        {
            try
            {
                _errorCount++;
                if (_errorCount <= 5 || _errorCount % 50 == 0)
                {
                    _log?.Warning(ModInfo.LogPrefix + "tooltip render error #" + _errorCount + ": " + e.GetType().Name + " " + e.Message);
                }
            }
            catch (Exception) { }
        }

        private static float Clamp01(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0f;
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static string Loc(string key, params object[] args)
        {
            try
            {
                string text = ModHelper.GetLocalized(ModInfo.Id, key, args);
                if (string.IsNullOrEmpty(text)) return key;
                if (args != null && args.Length > 0 && text.IndexOf('{') >= 0)
                {
                    try { return string.Format(text, args); }
                    catch (Exception) { return text; }
                }
                return text;
            }
            catch (Exception)
            {
                return key;
            }
        }

        /// <summary>调试用：某台机器状态异常时只记一次日志（避免刷屏）。</summary>
        internal void LogUnknownOnce(GameItem item)
        {
            try
            {
                string id = item != null ? item.identifier ?? "?" : "?";
                if (_unknownLogged.Add(id))
                {
                    _log?.Warning(ModInfo.LogPrefix + "unknown tooltip state for machine '" + id + "' (UI shows 未知状态)");
                }
            }
            catch (Exception) { }
        }
    }
}
