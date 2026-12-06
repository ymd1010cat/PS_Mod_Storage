using System;
using System.Collections;
using UnityEngine;

namespace PSDevTools
{
    /// <summary>
    /// 自用开发调试 Mod：把内部命令暴露给外部（文件命令桥 + 热键 + F9 调试按钮）。
    ///   - 文件桥：ModData/ps_devtools/commands.txt，每 0.5 秒读一次，执行后清空；
    ///   - 热键：F7 = 强制返回店铺（立即）；
    ///   - F9 调试面板：return to store / skip night / status。
    /// 仅供开发测试，不对外发布。
    /// </summary>
    public sealed class DevToolsMod : IMod
    {
        public const string Id = "ps_devtools";
        public const string Version = "0.1.0";
        public const string LogPrefix = "[PSDevTools] ";
        private const string CommandFile = "commands.txt";

        public static DevToolsMod Instance { get; private set; }
        public ModManifest Manifest { get; private set; }
        public ModLog Log { get; private set; }

        private bool _loopStarted;
        private Coroutine _loop;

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
            try { ModHook.OnGameLoadedNormal += TryStart; } catch (Exception) { }
            TryStart();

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

            // 首次运行时写入一份说明文件，方便外部知道命令格式
            try
            {
                if (!ModHelper.ModDataFileExists(Id, "README.txt"))
                {
                    ModHelper.WriteModDataFileText(Id, "README.txt",
                        "写命令到 " + CommandFile + "，每行一条，执行后自动清空。\r\n" +
                        "可用命令：\r\n" +
                        "  return_to_store   强制立即返回店铺（等价于地图返回）\r\n" +
                        "  skip_night        立即触发一次过夜结算\r\n" +
                        "  status            把当前状态写入日志\r\n" +
                        "  help              显示命令列表\r\n" +
                        "热键：F7 = 强制返回店铺\r\n");
                }
            }
            catch (Exception) { }
        }

        public void OnDisable()
        {
            Log.Log(LogPrefix + "OnDisable");
            try { ModHook.OnGameLoadedNormal -= TryStart; } catch (Exception) { }
        }

        private void TryStart()
        {
            if (_loopStarted) return;
            try
            {
                _loop = ModHelper.StartCoroutine("ps_devtools_loop", Loop());
                if (_loop != null)
                {
                    _loopStarted = true;
                    Log.Log(LogPrefix + "command loop started");
                }
            }
            catch (Exception) { }
        }

        private IEnumerator Loop()
        {
            float pollTimer = 0f;
            while (true)
            {
                try
                {
                    if (Input.GetKeyDown(KeyCode.F7) && !IsTyping())
                    {
                        ReturnToStore("hotkey F7");
                    }

                    pollTimer += Time.deltaTime;
                    if (pollTimer >= 0.5f)
                    {
                        pollTimer = 0f;
                        PollCommandFile();
                    }
                }
                catch (Exception) { }
                yield return null;
            }
        }

        private void PollCommandFile()
        {
            string text = null;
            try { text = ModHelper.ReadModDataFileText(Id, CommandFile); }
            catch (Exception) { return; }
            if (string.IsNullOrEmpty(text)) return;

            // 先清空，避免同一条命令被执行两次
            try { ModHelper.WriteModDataFileText(Id, CommandFile, ""); } catch (Exception) { }

            string[] lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                Execute(line);
            }
        }

        private void Execute(string command)
        {
            Log.Log(LogPrefix + "command: " + command);
            string cmd = command.ToLowerInvariant();
            if (cmd.StartsWith("return_to_store")) ReturnToStore("command-file");
            else if (cmd.StartsWith("skip_night")) SkipNight();
            else if (cmd.StartsWith("status")) LogStatus("command-file");
            else if (cmd.StartsWith("help")) LogHelp();
            else Log.Warning(LogPrefix + "unknown command: " + command + " (try 'help')");
        }

        private void LogHelp()
        {
            Log.Log(LogPrefix + "commands: return_to_store | skip_night | status | help");
        }

        private bool IsTyping()
        {
            try { return StoreUIManager.Instance != null && StoreUIManager.Instance.IsTyping(); }
            catch (Exception) { return false; }
        }

        private void ReturnToStore(string source)
        {
            try
            {
                ModHelper.ReturnFromAfterhour(false);   // false = ReturnNow，立即返回
                Log.Log(LogPrefix + "return_to_store executed (" + source + ")");
            }
            catch (Exception e)
            {
                Log.Warning(LogPrefix + "return_to_store failed (" + source + "): " + e.GetType().Name + " " + e.Message);
            }
        }

        private void SkipNight()
        {
            try
            {
                PlayerStore store = PlayerStore.Instance;
                if (store == null) { Log.Warning(LogPrefix + "skip_night failed: no PlayerStore"); return; }
                store.EndNight();
                Log.Log(LogPrefix + "skip_night executed");
            }
            catch (Exception e)
            {
                Log.Warning(LogPrefix + "skip_night failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private void LogStatus(string source)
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
                Log.Log(LogPrefix + "status (" + source + "): day=" + day + " isOutside=" + outside
                        + " isNightCycle=" + night + " store=" + store);
            }
            catch (Exception) { }
        }
    }
}
