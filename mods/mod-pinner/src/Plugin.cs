using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace ModPinner
{
    /// <summary>
    /// 把指定的模组 ID「钉死」在已启用列表里：外部（模组菜单 / 加载器的自动禁用）都无法把它关掉。
    ///
    /// 0.46D 的机制（Assembly-CSharp 里）：
    ///   ModLoader.EnabledMods            static HashSet&lt;string&gt;（真正决定"启用"的集合）
    ///   ModLoader.IsModEnabled(id)       → EnabledMods.Contains(id)
    ///   ModLoader.SetModEnabled(id, on)  → 改集合 + 改 _modOrder + ES3.Save("modOrder") + 标记需重启
    ///   ModLoader.DisableSilently(id)    → 加载器自己在出问题时静默关掉某个模组（也会存盘）
    ///   ModLoader.CheckEnable(LoadedMod) → 返回 ModEnableCheck，Refusal 非空则模组菜单里"无法启用"
    ///
    /// 本插件挂 4 个位置：
    ///   1. IsModEnabled 后缀：钉住的 ID 一律返回 true（读的地方全生效，包括 UI 状态）
    ///   2. SetModEnabled 前缀：钉住的 ID 想关掉就整段跳过（不改进程内集合、不落盘、不提示重启）
    ///   3. DisableSilently 前缀：钉住的 ID 直接跳过（可选，配置 BlockSilentDisable）
    ///   4. CheckEnable 后缀：清掉 Refusal / NeedsPrompt，保证菜单里不会显示"无法启用"
    /// 另外在 ModLoader.Awake / LoadModOrder 之后把钉住的 ID 补进 EnabledMods 和 _modOrder
    /// （加载循环 ModFolders() 是直接读 EnabledMods 的，光靠 IsModEnabled 后缀不够）。
    /// </summary>
    [BepInPlugin(Guid, "ModPinner", Version)]
    public sealed class ModPinnerPlugin : BaseUnityPlugin
    {
        public const string Guid = "local.ps.modpinner";
        public const string Version = "1.0.0";
        public const string Tag = "[ModPinner] ";

        internal static ManualLogSource Log;
        private static readonly HashSet<string> Pinned = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<(string Id, string Name, string Author, string Version, string Desc)> FrameworkEntries = new List<(string, string, string, string, string)>();
        private static bool InjectEntries;
        private static string[] _onceIds = Array.Empty<string>();
        private static Action _clearOnce;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;

            var cfgEnabled = Config.Bind("1.General", "Enabled", true, "总开关。");
            var cfgIds = Config.Bind("1.General", "PinnedIds",
                "",
                "要钉死的模组 ID（manifest.xml 里的 <ID>），逗号分隔。");
            var cfgBlockSilent = Config.Bind("1.General", "BlockSilentDisable", true,
                "同时阻止加载器自己调用 DisableSilently 关掉这些模组（扫描失败/信任变化时它会这么做）。");
            var cfgVerbose = Config.Bind("2.Debug", "Verbose", false, "每次拦截都打日志。");
            var cfgOnceDisable = Config.Bind("1.General", "OnceDisableIds", "",
                "一次性把列出的模组 ID 关掉（用完自动清空）。用于撤销误开的模组。");
            var cfgInject = Config.Bind("1.General", "InjectFrameworkEntries", true,
                "在游戏内模组列表里注入「框架条目」（BepInEx / HarmonyX / ScanGuard 这类），不创建占位模组文件夹。");
            var cfgDesc = Config.Bind("1.General", "DefaultDescription",
                "框架条目（由 ModPinner 注入，不占模组文件夹）：实际实现是 BepInEx 插件。",
                "注入条目的默认简介；单个条目可以在 FrameworkEntries 里用第五段覆盖。");
            var cfgEntries = Config.Bind("1.General", "FrameworkEntries",
                "bepinex:BepInEx:BepInEx Team:5.4.23.6:A plugin / modding framework for Unity Mono, IL2CPP and .NET framework games (XNA, FNA, MonoGame, etc.);harmonyx:HarmonyX:pardeike / BepInEx Team:2.9.0.0:A library for patching, replacing and decorating .NET and Mono methods during runtime.;scanguard:ScanGuard:ymd1010cat:1.1.0:一个用于重新放行reflection-external、native、dynamic-code、threads能力的插件",
                "框架条目，格式 id:显示名:作者:版本:简介（作者/版本/简介可省略，简介里可以带冒号），分号分隔。注入后同样会被钉死、无法关闭。");

            if (!cfgEnabled.Value)
            {
                Log.LogInfo(Tag + "已禁用");
                return;
            }

            foreach (var id in (cfgIds.Value ?? string.Empty)
                     .Split(new[] { ',', ';', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                Pinned.Add(id.Trim());

            Verbose = cfgVerbose.Value;

            // 一次性修复延后执行：插件 Awake 时 ModLoader 还没初始化
            _onceIds = (cfgOnceDisable.Value ?? string.Empty)
                .Split(new[] { ',', ';', ' ', (char)10, (char)13 }, StringSplitOptions.RemoveEmptyEntries);
            _clearOnce = () => { cfgOnceDisable.Value = ""; Config.Save(); };

            InjectEntries = cfgInject.Value;
            foreach (var raw in (cfgEntries.Value ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = raw.Split(':');
                if (parts.Length < 2) continue;
                var id = parts[0].Trim();
                var name = parts[1].Trim();
                if (id.Length == 0) continue;
                var author = parts.Length > 2 && parts[2].Trim().Length > 0 ? parts[2].Trim() : "BepInEx / 本机";
                var ver = parts.Length > 3 && parts[3].Trim().Length > 0 ? parts[3].Trim() : "1.0.0";
                // 第五段起都是简介（允许简介里带冒号）
                var desc = parts.Length > 4 ? string.Join(":", parts, 4, parts.Length - 4).Trim() : null;
                if (string.IsNullOrEmpty(desc)) desc = cfgDesc.Value;
                FrameworkEntries.Add((id, name, author, ver, desc));
                Pinned.Add(id);   // 注入的条目也钉死
            }

            Log.LogInfo(Tag + "v" + Version + " 钉死: " + string.Join(", ", Pinned));
            foreach (var e in FrameworkEntries)
                Log.LogInfo(Tag + "  条目 " + e.Id + " → " + e.Name + "（作者 " + e.Author + "，版本 " + e.Version + "，简介 " + e.Desc.Length + " 字）");

            _harmony = new Harmony(Guid);
            var n = 0;
            n += Patch("IsModEnabled", new[] { typeof(string) }, postfix: nameof(IsModEnabled_Postfix));
            n += Patch("SetModEnabled", new[] { typeof(string), typeof(bool) }, prefix: nameof(SetModEnabled_Prefix));
            if (cfgBlockSilent.Value)
                n += Patch("DisableSilently", new[] { typeof(string) }, prefix: nameof(DisableSilently_Prefix));
            n += Patch("CheckEnable", new[] { typeof(LoadedMod) }, postfix: nameof(CheckEnable_Postfix));
            n += Patch("Awake", Type.EmptyTypes, postfix: nameof(InjectPinned));
            // LoadModOrder 会用 ES3 里存的顺序重建 EnabledMods/_modOrder，必须在它之后再补
            n += Patch("LoadModOrder", Type.EmptyTypes, postfix: nameof(InjectPinned));
            // 真正的保险：任何地方读 EnabledMods（加载循环 ModFolders() 就是直接读它）都先把钉住的塞进去
            n += Patch("get_EnabledMods", Type.EmptyTypes, postfix: nameof(EnabledMods_Postfix));
            // 加载器会重建 mods 列表（我们注入的会被清掉），所以每次读 get_Mods 都在出口补齐
            n += Patch("get_Mods", Type.EmptyTypes, postfix: nameof(GetMods_Postfix));
            n += Patch("LoadDiscoveredMods", Type.EmptyTypes, postfix: nameof(LoadDiscoveredMods_Postfix));
            // 放在 Start：Awake 里的扫描/信任/资源加载都已跑完，这里只往列表里补"展示条目"，不会进资源加载流程
            n += Patch("Start", Type.EmptyTypes, postfix: nameof(Start_Postfix));

            // 游戏自己的模组面板（ModUIManager）在构建列表前再补一次，确保条目进得去
            PatchOnType(typeof(ModUIManager), "EnsureBuilt", Type.EmptyTypes, prefix: nameof(BuildPrefix));
            PatchOnType(typeof(ModUIManager), "BuildListBlock", new[] { typeof(object), typeof(object) }, prefix: nameof(BuildPrefix));
            // PopulateLayoutList 才是逐行创建列表的方法：在它枚举 ModLoader.Mods 之前补进去
            PatchOnType(typeof(ModUIManager), "PopulateLayoutList", Type.EmptyTypes, prefix: nameof(BuildPrefix), postfix: nameof(PopulatePostfix));
            PatchOnType(typeof(ModUIManager), "CreateRow", new[] { typeof(LoadedMod), typeof(Transform) }, prefix: nameof(CreateRowPrefix));

            Log.LogInfo(Tag + "已挂 " + n + "/9 处补丁");

            // Pa's Mod Manager 是另一个程序集，等它加载后再给它打补丁
            if (AccessTools.TypeByName("InGameModManager.GameCatalog") != null)
                PatchPaCatalog(_harmony);
            else
                AppDomain.CurrentDomain.AssemblyLoad += (s2, a) =>
                {
                    if (a.LoadedAssembly == null) return;
                    if (!a.LoadedAssembly.GetName().Name.StartsWith("InGameModManager", StringComparison.Ordinal)) return;
                    PatchPaCatalog(_harmony);
                };
        }

        private static bool Verbose;

        private int Patch(string method, Type[] args, string prefix = null, string postfix = null)
        {
            try
            {
                var target = AccessTools.Method(typeof(ModLoader), method, args);
                if (target == null)
                {
                    Log.LogWarning(Tag + "找不到 ModLoader." + method + "(" + string.Join(",", args.Select(a => a.Name)) + ")");
                    return 0;
                }

                var hm = prefix == null ? null : new HarmonyMethod(Get(prefix));
                var hp = postfix == null ? null : new HarmonyMethod(Get(postfix));
                _harmony.Patch(target, prefix: hm, postfix: hp);
                return 1;
            }
            catch (Exception e)
            {
                Log.LogError(Tag + "patch " + method + " 失败: " + e.Message);
                return 0;
            }
        }

        /// <summary>给指定类型挂补丁（方法签名对不上就只是警告）。</summary>
        private void PatchOnType(Type type, string method, Type[] args, string prefix = null, string postfix = null)
        {
            try
            {
                var target = AccessTools.Method(type, method);
                if (target == null) { Log.LogWarning(Tag + "找不到 " + type.Name + "." + method); return; }
                var hm = prefix == null ? null : new HarmonyMethod(Get(prefix));
                var hp = postfix == null ? null : new HarmonyMethod(Get(postfix));
                _harmony.Patch(target, prefix: hm, postfix: hp);
                Log.LogInfo(Tag + "已挂 " + type.Name + "." + method);
            }
            catch (Exception e) { Log.LogWarning(Tag + "patch " + type.Name + "." + method + " 失败: " + e.Message); }
        }

        private static int _rowCount;

        /// <summary>每次有人读 ModLoader.Mods，都保证框架条目在里面（加载器重置列表后也能自愈）。</summary>
        private static void GetMods_Postfix(ref List<LoadedMod> __result)
        {
            if (!InjectEntries || __result == null) return;
            foreach (var e in FrameworkEntries)
            {
                var exists = false;
                for (var i = 0; i < __result.Count; i++)
                {
                    var m = __result[i];
                    if (m != null && m.Manifest != null && m.Manifest.ID == e.Id) { exists = true; break; }
                }
                if (exists) continue;
                __result.Add(CreateEntry(e.Id, e.Name, e.Author, e.Version, e.Desc));
                try { ModLoader.EnabledMods?.Add(e.Id); } catch { }
                if (Verbose) Log.LogInfo(Tag + "get_Mods 出口补回: " + e.Id);
            }
        }

        /// <summary>诊断：面板枚举前 Mods 里有几条、我们的 id 在不在。</summary>
        private static void PopulatePostfix()
        {
            try
            {
                var mods = ModLoader.Mods;
                var mine = mods == null ? 0 : mods.Count(m => m != null && m.Manifest != null && Pinned.Contains(m.Manifest.ID));
                Log.LogInfo(Tag + "[diag] PopulateLayoutList: Mods=" + (mods == null ? -1 : mods.Count) +
                            "，面板建行=" + _rowCount + "，其中我们的=" + mine);
                _rowCount = 0;
            }
            catch (Exception e) { Log.LogWarning(Tag + "[diag] " + e.Message); }
        }

        /// <summary>诊断：面板给哪些 mod 建了行。</summary>
        private static void CreateRowPrefix(LoadedMod __0)
        {
            _rowCount++;
            var id = __0 == null || __0.Manifest == null ? "<null>" : __0.Manifest.ID;
            if (Verbose && (Pinned.Contains(id) || _rowCount <= 3))
                Log.LogInfo(Tag + "[diag] CreateRow(" + id + ")");
        }

        /// <summary>面板构建列表前，保证框架条目已在 ModLoader.Mods 里。</summary>
        private static void BuildPrefix() => InjectFrameworkEntries();

        private static MethodInfo Get(string name) =>
            typeof(ModPinnerPlugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);

        // ---------------------------------------------------------------- 补丁

        /// <summary>任何地方问"这个模组启用了吗"，钉住的一律 yes。</summary>
        private static void IsModEnabled_Postfix(string __0, ref bool __result)
        {
            if (__result || __0 == null || !Pinned.Contains(__0)) return;
            __result = true;
            if (Verbose) Log.LogInfo(Tag + "IsModEnabled(" + __0 + ") 强制 true");
        }

        /// <summary>想关掉钉住的模组：整段跳过（不改集合、不存盘、不提示重启）。</summary>
        private static bool SetModEnabled_Prefix(string __0, bool __1)
        {
            if (__1 || __0 == null || !Pinned.Contains(__0)) return true;

            Log.LogWarning(Tag + "拦下对 '" + __0 + "' 的禁用请求（已钉死）");
            return false;
        }

        /// <summary>加载器自己想静默关掉它：也拦。</summary>
        private static bool DisableSilently_Prefix(string __0)
        {
            if (__0 == null || !Pinned.Contains(__0)) return true;

            Log.LogWarning(Tag + "拦下 DisableSilently('" + __0 + "')（已钉死）");
            return false;
        }

        /// <summary>模组菜单里别给"无法启用"的理由。</summary>
        private static void CheckEnable_Postfix(LoadedMod __0, ref ModEnableCheck __result)
        {
            if (__result == null || __0 == null) return;

            var id = __0.Manifest?.ID;
            if (id == null || !Pinned.Contains(id)) return;

            if (!string.IsNullOrEmpty(__result.Refusal))
            {
                if (Verbose) Log.LogInfo(Tag + "清掉 '" + id + "' 的启用拦截: " + __result.Refusal);
                __result.Refusal = null;
            }

            __result.NeedsPrompt = false;
            try
            {
                __result.Undeclared?.Clear();
#pragma warning disable 618 // NeedsVerification 已被作者标记过时，但清掉它无害
                __result.NeedsVerification?.Clear();
#pragma warning restore 618
            }
            catch { }
        }

        /// <summary>
        /// 直接把"框架条目"塞进 ModLoader.Mods（不建占位模组文件夹）。
        /// 放在 Start 之后，避开 Awake 里的扫描/信任/资源加载；UI 打开模组列表时读的就是这个 List。
        /// </summary>
        private static void Start_Postfix()
        {
            RunOnceDisable();
            InjectFrameworkEntries();
            RefreshPanel();
        }

        /// <summary>注入后让面板重建一次列表（它可能在注入之前就把行建好了）。</summary>
        private static void RefreshPanel()
        {
            try
            {
                var inst = ModUIManager.Instance;
                if (inst == null) return;
                var m = AccessTools.Method(typeof(ModUIManager), "PopulateLayoutList");
                if (m == null) return;
                m.Invoke(inst, null);
                Log.LogInfo(Tag + "已请求面板重建列表");
            }
            catch (Exception e) { Log.LogWarning(Tag + "刷新面板失败: " + e.Message); }
        }

        /// <summary>把 OnceDisableIds 里列出的模组关掉（用完自动清空），用于撤销误开。</summary>
        private static void RunOnceDisable()
        {
            if (_onceIds == null || _onceIds.Length == 0) return;
            if (ModLoader.EnabledMods == null) return;   // 还没初始化，下次再说

            foreach (var id in _onceIds)
            {
                try
                {
                    if (ModLoader.IsModEnabled(id))
                    {
                        ModLoader.SetModEnabled(id, false);
                        Log.LogInfo(Tag + "已恢复为关闭: " + id);
                    }
                }
                catch (Exception e) { Log.LogWarning(Tag + "关闭 " + id + " 失败: " + e.Message); }
            }

            _onceIds = Array.Empty<string>();
            try { _clearOnce?.Invoke(); } catch { }
            Log.LogInfo(Tag + "OnceDisableIds 已清空");
        }

        /// <summary>注入条目用的空 IMod 实现（只是让 LoadedMod.Instance 非 null）。</summary>
        private sealed class FrameworkEntryMod : IMod
        {
            public void Init(ModManifest manifest) { }
            public void OnEnable() { }
            public void OnDisable() { }
        }

        private static LoadedMod CreateEntry(string id, string name, string author, string modVersion, string desc)
        {
            return new LoadedMod
            {
                Manifest = new ModManifest
                {
                    ID = id,
                    Name = name,
                    Author = author,
                    ModVersion = modVersion,
                    Description = desc,
                    GameVersions = new List<string> { "0.46D" },
                    Prerequisites = new List<string>(),
                    Assemblies = new List<string>(),
                    Capabilities = new List<string>(),
                },
                IsEnabled = true,
                Source = ModSource.Local,
                DllPath = null,
                FolderPath = ModLoader.ModsPath,
                Instance = new FrameworkEntryMod(),
                TrustState = ModTrustState.Match,
                ListVerdict = ModListVerdict.None,
                Fingerprint = new ModFingerprint
                {
                    ManifestHash = "-",
                    FolderHash = "-",
                    Combined = "-",
                    Files = new List<(string, string)>(),
                },
                LastScan = new ModScanResult(),
                TrustRecord = new ModTrustRecord(),
            };
        }

        /// <summary>
        /// 把框架条目补进 Pa's Mod Manager 的目录字典（它是在模组 Init 期间给自己快照的，
        /// 早于我们往 ModLoader.Mods 注入的时机，所以直接补它的数据源）。
        /// </summary>
        private static void PatchPaCatalog(HarmonyLib.Harmony harmony)
        {
            var t = AccessTools.TypeByName("InGameModManager.GameCatalog");
            if (t == null) { Log.LogWarning(Tag + "找不到 InGameModManager.GameCatalog，跳过得物面板补丁"); return; }

            var getter = AccessTools.PropertyGetter(t, "Mods");
            if (getter == null) { Log.LogWarning(Tag + "GameCatalog 上没有 Mods 属性"); return; }

            harmony.Patch(getter, postfix: new HarmonyMethod(typeof(ModPinnerPlugin)
                .GetMethod(nameof(GameCatalogMods_Postfix), BindingFlags.Static | BindingFlags.NonPublic)));
            Log.LogInfo(Tag + "已挂 InGameModManager.GameCatalog.Mods 后缀（面板目录补丁）");
        }

        private static void GameCatalogMods_Postfix(ref Dictionary<string, LoadedMod> __result)
        {
            if (!InjectEntries || __result == null) return;
            var added = 0;
            foreach (var e in FrameworkEntries)
            {
                if (__result.ContainsKey(e.Id)) continue;
                __result[e.Id] = CreateEntry(e.Id, e.Name, e.Author, e.Version, e.Desc);
                added++;
            }
            if (added > 0) Log.LogInfo(Tag + "已补进面板目录: " + added + " 条");
        }

        private static void InjectFrameworkEntries()
        {
            if (!InjectEntries || FrameworkEntries.Count == 0) return;

            try
            {
                var mods = ModLoader.Mods;
                if (mods == null) { Log.LogWarning(Tag + "Mods 为 null，跳过注入"); return; }

                var injected = new List<string>();
                foreach (var e in FrameworkEntries)
                {
                    if (mods.Any(m => m != null && m.Manifest != null && m.Manifest.ID == e.Id)) continue;

                    mods.Add(CreateEntry(e.Id, e.Name, e.Author, e.Version, e.Desc));
                    try { ModLoader.EnabledMods?.Add(e.Id); } catch { }
                    injected.Add(e.Id);
                }

                if (injected.Count > 0)
                    Log.LogInfo(Tag + "已注入框架条目: " + string.Join(", ", injected) +
                                "（Mods=" + mods.Count + "，EnabledMods=" + (ModLoader.EnabledMods == null ? -1 : ModLoader.EnabledMods.Count) + "）");
                else if (Verbose)
                    Log.LogInfo(Tag + "框架条目已存在，无需注入");
            }
            catch (Exception ex)
            {
                Log.LogError(Tag + "注入框架条目失败: " + ex);
            }
        }

        private static void LoadDiscoveredMods_Postfix()
        {
            // 先注入框架条目：Pa's Mod Manager 之类会在自己的 Init 里快照 ModLoader.Mods，
            // 晚于这里就进不了它们的列表了
            InjectFrameworkEntries();

            try
            {
                var mods = ModLoader.Mods;
                if (mods == null) { Log.LogInfo(Tag + "[diag] Mods=null"); return; }
                foreach (var m in mods)
                {
                    var id = m?.Manifest?.ID;
                    if (id == null || !Pinned.Contains(id)) continue;
                    if (!m.IsEnabled)
                    {
                        m.IsEnabled = true;   // 注册期按 _modOrder 判的，这里直接把状态掰回启用
                        Log.LogWarning(Tag + "把 '" + id + "' 从 disabled 掰成 enabled（钉死）");
                    }
                    Log.LogInfo(Tag + "[diag] " + id + " IsEnabled=" + m.IsEnabled);
                }
            }
            catch (Exception e) { Log.LogWarning(Tag + "[diag] 失败: " + e.Message); }
        }

        /// <summary>每次读 EnabledMods 都先把钉住的补进去（加载循环直接读它，不经过 IsModEnabled）。</summary>
        private static void EnabledMods_Postfix(ref HashSet<string> __result)
        {
            if (__result == null) return;
            foreach (var id in Pinned)
                __result.Add(id);
        }

        /// <summary>加载器初始化完，把钉住的 ID 补进启用集合与顺序表，让本轮就加载。</summary>
        private static void InjectPinned()
        {
            try
            {
                // 用加载器自己的 API 打开：它会同时改 EnabledMods、_modOrder 并 ES3.Save("modOrder")，
                // 这样后续 LoadDiscoveredMods() 注册时看到的就是"已启用"（光改集合不够，注册阶段是按 _modOrder 判的）
                var added = new List<string>();
                foreach (var id in Pinned)
                {
                    try
                    {
                        if (ModLoader.IsModEnabled(id)) continue;
                        ModLoader.SetModEnabled(id, true);
                        added.Add(id);
                    }
                    catch (Exception e)
                    {
                        Log.LogWarning(Tag + "启用 '" + id + "' 失败: " + e.Message);
                    }
                }

                if (added.Count > 0)
                    Log.LogInfo(Tag + "已通过 SetModEnabled 启用: " + string.Join(", ", added));
                else if (Verbose)
                    Log.LogInfo(Tag + "钉住的模组本来就在启用列表里");
            }
            catch (Exception e)
            {
                Log.LogError(Tag + "补齐启用列表失败: " + e.Message);
            }
        }

    }
}
