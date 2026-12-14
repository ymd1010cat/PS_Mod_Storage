using System;
using System.Collections;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace PSDevTools
{
    /// <summary>
    /// 自用开发调试 Mod（0.2.0，修复版）：
    ///   - 文件桥：ModData/ps_devtools/commands.txt（直接 System.IO，不依赖 ModHelper 注册时机）；
    ///   - 热键：F7 = 强制返回店铺；
    ///   - F9 调试面板按钮（注册推迟到 OnGameLoadedNormal，ModHelper 就绪后）。
    /// 轮询靠 Harmony postfix EmporiumEntry.Update（不再依赖 ModHelper.StartCoroutine）。
    /// 仅供开发测试，不对外发布。
    /// </summary>
    public sealed class DevToolsMod : IMod
    {
        public const string Id = "ps_devtools";
        public const string Version = "0.2.0";
        public const string LogPrefix = "[PSDevTools] ";
        private const string CommandFileName = "commands.txt";

        public static DevToolsMod Instance { get; private set; }
        public ModManifest Manifest { get; private set; }
        public ModLog Log { get; private set; }

        private static int _lastFrame = -1;
        private static float _pollTimer;
        private static string _dataDir;
        private static string _commandPath;
        private static bool _debugInstalled;
        private static bool _subscribed;

        public void Init(ModManifest manifest)
        {
            Instance = this;
            Manifest = manifest;
            Log = new ModLog(manifest);
            Log.Log(LogPrefix + "Init, version " + Version + ", manifest ID=" + manifest.ID);
        }

        public void OnEnable()
        {
            Log.Log(LogPrefix + "OnEnable");
            ResolvePaths();

            // 不依赖 ModHelper：Harmony 直接给游戏 Update 挂 postfix
            try
            {
                var harmony = new Harmony("mod." + Id);
                harmony.PatchAll(typeof(DevToolsMod).Assembly);
                Log.Log(LogPrefix + "harmony patch installed (EmporiumEntry.Update)");
            }
            catch (Exception e)
            {
                Log.Warning(LogPrefix + "harmony patch failed: " + e.Message);
            }

            if (!_subscribed)
            {
                try
                {
                    ModHook.OnGameLoadedNormal += OnGameLoaded;
                    _subscribed = true;
                }
                catch (Exception) { }
            }
        }

        public void OnDisable()
        {
            Log.Log(LogPrefix + "OnDisable");
            try { if (_subscribed) ModHook.OnGameLoadedNormal -= OnGameLoaded; } catch (Exception) { }
            _subscribed = false;
        }

        private void OnGameLoaded()
        {
            try
            {
                InstallDebugButtons();
                WriteReadmeIfMissing();
            }
            catch (Exception) { }
        }

        private static void ResolvePaths()
        {
            try
            {
                _dataDir = Path.Combine(Application.persistentDataPath, "ModData", Id);
                System.IO.Directory.CreateDirectory(_dataDir);
                _commandPath = Path.Combine(_dataDir, CommandFileName);
            }
            catch (Exception) { }
        }

        /// <summary>Harmony postfix 每帧调用。</summary>
        internal static void Tick()
        {
            try
            {
                if (Time.frameCount == _lastFrame) return;
                _lastFrame = Time.frameCount;

                if (Input.GetKeyDown(KeyCode.F7) && !IsTyping())
                {
                    ReturnToStore("hotkey F7");
                }

                _pollTimer += Time.deltaTime;
                if (_pollTimer >= 0.5f)
                {
                    _pollTimer = 0f;
                    PollCommandFile();
                }
            }
            catch (Exception) { }
        }

        private static void PollCommandFile()
        {
            if (string.IsNullOrEmpty(_commandPath)) return;
            string text;
            try
            {
                if (!System.IO.File.Exists(_commandPath)) return;
                text = System.IO.File.ReadAllText(_commandPath);
            }
            catch (Exception) { return; }
            if (string.IsNullOrEmpty(text)) return;

            try { System.IO.File.WriteAllText(_commandPath, ""); } catch (Exception) { }

            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                Execute(line);
            }
        }

        private static void Execute(string command)
        {
            Instance?.Log?.Log(LogPrefix + "command: " + command);
            string cmd = command.ToLowerInvariant();
            if (cmd.StartsWith("return_to_store")) ReturnToStore("command-file");
            else if (cmd.StartsWith("skip_night")) SkipNight();
            else if (cmd.StartsWith("status")) LogStatus("command-file");
            else if (cmd.StartsWith("help")) LogHelp();
            else Instance?.Log?.Warning(LogPrefix + "unknown command: " + command + " (try 'help')");
        }

        private static void LogHelp()
        {
            Instance?.Log?.Log(LogPrefix + "commands: return_to_store | skip_night | status | help");
        }

        private static bool IsTyping()
        {
            try { return StoreUIManager.Instance != null && StoreUIManager.Instance.IsTyping(); }
            catch (Exception) { return false; }
        }

        private static void ReturnToStore(string source)
        {
            try
            {
                ModHelper.ReturnFromAfterhour(false);
                Instance?.Log?.Log(LogPrefix + "return_to_store executed (" + source + ")");
            }
            catch (Exception e)
            {
                Instance?.Log?.Warning(LogPrefix + "return_to_store failed (" + source + "): " + e.GetType().Name + " " + e.Message);
            }
        }

        private static void SkipNight()
        {
            try
            {
                PlayerStore store = PlayerStore.Instance;
                if (store == null) { Instance?.Log?.Warning(LogPrefix + "skip_night failed: no PlayerStore"); return; }
                store.EndNight();
                Instance?.Log?.Log(LogPrefix + "skip_night executed");
            }
            catch (Exception e)
            {
                Instance?.Log?.Warning(LogPrefix + "skip_night failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private static void LogStatus(string source)
        {
            try
            {
                string day = "?";
                try { day = StoreStation.Instance != null ? StoreStation.Instance.dayCounter.ToString() : "null"; } catch (Exception) { }
                string outside = "?";
                try { outside = MapUIManager.Instance != null ? MapUIManager.Instance.isOutside.ToString() : "null"; } catch (Exception) { }
                string night = "?";
                try { night = CurrentConverterHelper.isNightCycle.ToString(); } catch (Exception) { }
                string store = "?";
                try { store = PlayerStore.Instance != null ? "ok" : "null"; } catch (Exception) { }
                Instance?.Log?.Log(LogPrefix + "status (" + source + "): day=" + day + " isOutside=" + outside
                        + " isNightCycle=" + night + " store=" + store);
            }
            catch (Exception) { }
        }

        private void InstallDebugButtons()
        {
            if (_debugInstalled) return;
            _debugInstalled = true;
            try
            {
                ModHelper.AddDebugFunction(Id, ModHelper.DEBUG_CATEGORY_MODDING,
                    "ps-devtools: return to store", () => ReturnToStore("f9-button"), false);
                ModHelper.AddDebugFunction(Id, ModHelper.DEBUG_CATEGORY_MODDING,
                    "ps-devtools: skip night", () => SkipNight(), false);
                ModHelper.AddDebugFunction(Id, ModHelper.DEBUG_CATEGORY_MODDING,
                    "ps-devtools: status", () => LogStatus("f9-button"), false);
            }
            catch (Exception) { }
        }

        private void WriteReadmeIfMissing()
        {
            try
            {
                string readme = Path.Combine(_dataDir, "README.txt");
                if (System.IO.File.Exists(readme)) return;
                System.IO.Directory.CreateDirectory(_dataDir);
                System.IO.File.WriteAllText(readme,
                    "写命令到 " + CommandFileName + "，每行一条，执行后自动清空。\r\n" +
                    "可用命令：\r\n" +
                    "  return_to_store   强制立即返回店铺（等价于地图返回）\r\n" +
                    "  skip_night        立即触发一次过夜结算\r\n" +
                    "  status            把当前状态写入日志\r\n" +
                    "  help              显示命令列表\r\n" +
                    "热键：F7 = 强制返回店铺\r\n");
            }
            catch (Exception) { }
        }
    }

    /// <summary>每帧驱动（Harmony postfix，游戏 Update 在跑就会调用）。</summary>
    [HarmonyPatch(typeof(EmporiumEntry), "Update")]
    internal static class EmporiumUpdatePatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            try { DevToolsMod.Tick(); } catch (Exception) { }
        }
    }
}
