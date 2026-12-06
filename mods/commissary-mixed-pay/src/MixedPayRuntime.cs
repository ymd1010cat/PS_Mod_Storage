using UnityEngine;

namespace CommissaryMixedPay
{
    /// <summary>
    /// 补丁侧访问运行时配置/日志的静态入口。
    /// 加载器可能先 PatchAll 再调用 IMod.Init，所以这里全部做 null 兜底：
    /// 没有配置时按出厂默认（启用 + 100ms 防抖）工作，行为与安装后默认一致。
    /// </summary>
    internal static class MixedPayRuntime
    {
        private static ModSettings _settings;
        private static ModLog _log;

        internal static void Attach(ModSettings settings, ModLog log)
        {
            _settings = settings;
            _log = log;
        }

        internal static bool Enabled
        {
            get
            {
                ModSettings s = _settings;
                return s == null || s.Enabled;
            }
        }

        internal static int DebounceMs
        {
            get
            {
                ModSettings s = _settings;
                return s == null ? ModSettings.DefaultDebounceMs : s.DebounceMs;
            }
        }

        internal static void Log(string message)
        {
            try
            {
                if (_log != null) _log.Log(message);
                else Debug.Log(ModInfo.LogPrefix + message);
            }
            catch (System.Exception) { }
        }

        internal static void Warn(string message)
        {
            try
            {
                if (_log != null) _log.Warning(message);
                else Debug.LogWarning(ModInfo.LogPrefix + message);
            }
            catch (System.Exception) { }
        }

        internal static void Error(string message)
        {
            try
            {
                if (_log != null) _log.Error(message);
                else Debug.LogError(ModInfo.LogPrefix + message);
            }
            catch (System.Exception) { }
        }
    }
}
