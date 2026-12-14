using System;

namespace ReflectionUnlock
{
    /// <summary>
    /// IMod 入口。只做两件事：
    ///   1. 启动时跑一次能力探针（UnlockProbe），把结果写进 ModData/reflection_unlock/probe.txt；
    ///   2. 给其它本地模组提供 ReflectionBridge（可直接拷贝 src/ReflectionBridge.cs 复用）。
    ///
    /// 注意：本模组**不**去 patch 加载器。0.46D 的扫描器把 ModLoader/ModScanner/ModCapability
    /// 等类型列进了 GuardTypes，任何模组只要引用这些名字就直接被 HardFlags（loader-target）拒载——
    /// 所以「用模组绕过扫描」在架构上不成立，越权的那一步必须落在游戏程序集上（见 tools/ReflectionUnlock.Patcher）。
    /// </summary>
    public sealed class ReflectionUnlockMod : IMod
    {
        public const string Id = "reflection_unlock";
        public const string Version = "0.1.0";
        public const string LogPrefix = "[ReflectionUnlock] ";

        private ModLog _log;

        public void Init(ModManifest manifest)
        {
            _log = new ModLog(manifest);
            _log.Log(LogPrefix + "Init v" + Version + " (manifest " + manifest.ID + ")");

            try
            {
                UnlockProbe.Run(Id, _log);
            }
            catch (Exception e)
            {
                _log.Warning(LogPrefix + "probe crashed: " + e);
            }
        }

        public void OnEnable()
        {
            _log?.Log(LogPrefix + "OnEnable");
        }

        public void OnDisable()
        {
            _log?.Log(LogPrefix + "OnDisable");
        }
    }
}
