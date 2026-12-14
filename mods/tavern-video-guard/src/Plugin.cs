using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace TavernVideoGuard
{
    /// <summary>
    /// 挡掉指定「模组内文件」的存在性判断，让用到它的模组自己走「文件不存在」的分支。
    ///
    /// 针对 0.46D 实测到的崩溃：`深空小满：可能很迷醉？`（sansm.xiaoman.visitor）在酒馆场景
    /// 用 VideoPlayer 循环播 `Scenes/Tavern/ambient.mp4`，崩溃 dump 显示进程在拉起 Media Foundation
    /// 视频栈（mfmp4srcsnk / msmpeg2vdec / COLORCNV …）时死在 ntdll（0xC0000005，movaps 栈错位）。
    ///
    /// 该模组自己的 OnEnable 长这样（IL 反编译）：
    ///     RestoreStill();                                   // 先摆静态图
    ///     if (!ModHelper.ModFileExists(ID, "Scenes/Tavern/ambient.mp4")) return;  // ← 文件不在就直接跳过视频
    ///     player = gameObject.AddComponent&lt;VideoPlayer&gt;();  ... player.Prepare();
    ///
    /// 所以只要让这一次 ModFileExists 返回 false：VideoPlayer 根本不会被创建，Media Foundation
    /// 也就不会被拉起，画面保持静态图 —— 用的是模组作者自己写的分支，不是硬改行为。
    ///
    /// 不修改任何模组/游戏文件；配置里删掉那一行就恢复原状。
    /// </summary>
    [BepInPlugin(Guid, "TavernVideoGuard", Version)]
    public sealed class TavernVideoGuardPlugin : BaseUnityPlugin
    {
        public const string Guid = "local.ps.tavernvideoguard";
        public const string Version = "1.0.0";
        public const string Tag = "[TavernVideoGuard] ";

        internal static ManualLogSource Log;
        internal static bool Verbose;

        private static readonly HashSet<string> Blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;

            var cfgEnabled = Config.Bind("1.General", "Enabled", true,
                "总开关。关掉后本插件不挂任何补丁。");
            var cfgBlocked = Config.Bind("1.General", "BlockedFiles",
                "sansm.xiaoman.visitor:Scenes/Tavern/ambient.mp4",
                "要挡掉的「模组 ID:相对路径」，一行一个（逗号或换行分隔）。\n" +
                "命中后 ModFileExists 对该条目返回 false，模组会走自己的「文件不存在」分支。");
            Verbose = Config.Bind("2.Debug", "Verbose", false,
                "每次命中都打日志（默认只在第一次打一条）。").Value;

            if (!cfgEnabled.Value)
            {
                Log.LogInfo(Tag + "已禁用，未挂补丁");
                return;
            }

            foreach (var entry in (cfgBlocked.Value ?? "")
                     .Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var e = Normalize(entry);
                if (e.Length > 0) Blocked.Add(e);
            }

            if (Blocked.Count == 0)
            {
                Log.LogWarning(Tag + "BlockedFiles 为空，什么都不做");
                return;
            }

            Log.LogInfo(Tag + "v" + Version + " 阻挡清单: " + string.Join(", ", Blocked));

            _harmony = new Harmony(Guid);
            try
            {
                var target = AccessTools.Method(typeof(ModHelper), nameof(ModHelper.ModFileExists),
                    new[] { typeof(string), typeof(string) });
                if (target == null)
                {
                    Log.LogError(Tag + "找不到 ModHelper.ModFileExists(string,string)（游戏版本变了？）");
                    return;
                }

                _harmony.Patch(target,
                    postfix: new HarmonyMethod(typeof(TavernVideoGuardPlugin)
                        .GetMethod(nameof(ModFileExistsPostfix),
                            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));

                Log.LogInfo(Tag + "已挂 ModHelper.ModFileExists 后缀");
            }
            catch (Exception e)
            {
                Log.LogError(Tag + "挂补丁失败: " + e);
            }
        }

        private void OnDestroy()
        {
            try { _harmony?.UnpatchSelf(); } catch { }
        }

        /// <summary>
        /// Harmony 后缀：命中清单就把结果改成 false（=文件不存在）。
        /// </summary>
        private static void ModFileExistsPostfix(object[] __args, ref bool __result)
        {
            if (!__result || __args == null || __args.Length < 2) return;

            var modId = __args[0] as string;
            var path = __args[1] as string;
            if (string.IsNullOrEmpty(modId) || string.IsNullOrEmpty(path)) return;

            var key = Normalize(modId + ":" + path);
            if (!Blocked.Contains(key)) return;

            __result = false;

            if (Verbose)
                Log.LogInfo(Tag + "挡住 " + key + "（模组将走「文件不存在」分支）");
            else if (Warned.Add(key))
                Log.LogInfo(Tag + "挡住 " + key + "（仅提示一次）");
        }

        private static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var v = s.Trim().Replace('\\', '/');
            while (v.StartsWith("./", StringComparison.Ordinal)) v = v.Substring(2);
            while (v.Contains("//")) v = v.Replace("//", "/");
            var idx = v.IndexOf(':');
            if (idx > 0)
            {
                var id = v.Substring(0, idx).Trim();
                var path = v.Substring(idx + 1).Trim();
                while (path.StartsWith("/", StringComparison.Ordinal)) path = path.Substring(1);
                return id + ":" + path;
            }
            return v;
        }
    }
}
