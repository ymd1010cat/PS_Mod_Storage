using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MachineRealtime
{
    /// <summary>
    /// 在机器窗口的**标题栏**注入「暂停/恢复实时」按钮（1.2.1 修复版）。
    /// 之前用 CustomUI BuildInto 会盖住原窗口控件；现在改用原版 PixelWindow.AddHeaderButton(MachineryButton)，
    /// 由游戏自己的标题栏布局管理，不遮挡关闭按钮等控件。
    /// 全程 try/catch：注入失败只会少一个按钮。
    /// </summary>
    internal static class MachineWindowPausePatch
    {
        private sealed class State
        {
            public GameItem Machine;
            public MachineryButton Button;
        }

        private static readonly Dictionary<int, State> Injected = new Dictionary<int, State>();
        private static bool _installed;
        private static readonly System.Reflection.FieldInfo MachineryHeaderField =
            AccessTools.Field(typeof(PixelWindow), "machineryHeader");

        public static void Install(Harmony harmony)
        {
            if (_installed || harmony == null) return;
            _installed = true;
            try
            {
                var showNoArgs = AccessTools.Method(typeof(PixelWindow), "Show", Type.EmptyTypes);
                if (showNoArgs != null)
                    harmony.Patch(showNoArgs, null, new HarmonyMethod(typeof(MachineWindowPausePatch), nameof(Postfix)));
                var show1 = AccessTools.Method(typeof(PixelWindow), "Show", new[] { typeof(Vector2), typeof(bool) });
                if (show1 != null)
                    harmony.Patch(show1, null, new HarmonyMethod(typeof(MachineWindowPausePatch), nameof(Postfix)));
                var show3 = AccessTools.Method(typeof(PixelWindow), "Show", new[] { typeof(Vector2), typeof(Vector2), typeof(bool) });
                if (show3 != null)
                    harmony.Patch(show3, null, new HarmonyMethod(typeof(MachineWindowPausePatch), nameof(Postfix)));
            }
            catch (Exception) { }
        }

        private static void Postfix(PixelWindow __instance)
        {
            try { Inject(__instance); } catch (Exception) { }
        }

        private static void Inject(PixelWindow window)
        {
            if (window == null) return;
            if (MachineryHeaderField == null) return;
            try
            {
                if (MachineryHeaderField.GetValue(window) == null) return;   // 不是机器窗口
            }
            catch (Exception) { return; }

            GameItem machine = null;
            try
            {
                var parents = window.parentItems;
                if (parents != null)
                {
                    for (int i = 0; i < parents.Count; i++)
                    {
                        GameItem it = parents[i];
                        if (it != null && RuleSet.IsMachineLike(it)) { machine = it; break; }
                    }
                }
            }
            catch (Exception) { }
            if (machine == null) return;

            MachineRealtimeMod mod = MachineRealtimeMod.Instance;
            if (mod == null || mod.Engine == null) return;
            if (mod.Settings != null && !mod.Settings.GetMachinePauseButton()) return;

            int id = 0;
            try { id = window.rectTransform != null ? window.rectTransform.GetInstanceID() : window.GetHashCode(); } catch (Exception) { }
            if (id == 0 || Injected.ContainsKey(id)) return;

            try
            {
                bool paused = mod.Engine.IsMachinePaused(machine);
                string label = paused
                    ? ModHelper.GetLocalized(ModInfo.Id, "rt_btn_resume_short", new object[0])
                    : ModHelper.GetLocalized(ModInfo.Id, "rt_btn_pause_short", new object[0]);
                string tip = ModHelper.GetLocalized(ModInfo.Id, "rt_btn_pause_tip", new object[0]);

                MachineryButton button = new MachineryButton(label, null, 64, 22);
                button.SetDescription(tip);
                button.SetCallback(() =>
                {
                    try
                    {
                        bool nowPaused = !mod.Engine.IsMachinePaused(machine);
                        mod.Engine.SetMachinePaused(machine, nowPaused);
                        button.SetText(nowPaused
                            ? ModHelper.GetLocalized(ModInfo.Id, "rt_btn_resume_short", new object[0])
                            : ModHelper.GetLocalized(ModInfo.Id, "rt_btn_pause_short", new object[0]));
                        mod.Log?.Log(ModInfo.LogPrefix + "machine pause " + (nowPaused ? "ON" : "OFF")
                                     + " via header button: " + (machine.identifier ?? "?"));
                    }
                    catch (Exception) { }
                });

                window.AddHeaderButton(button);
                Injected[id] = new State { Machine = machine, Button = button };
            }
            catch (Exception) { }
        }
    }
}
