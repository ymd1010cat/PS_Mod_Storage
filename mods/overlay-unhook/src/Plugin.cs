using System;
using System.IO;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace OverlayUnhook
{
    /// <summary>
    /// 把 Steam 覆盖层对 `kernelbase!LoadLibraryExW` 的 hook 摘掉（把原始机器码写回去）。
    ///
    /// 依据：2026-12-12 两次崩溃的 dump 手工展开后，调用栈是
    ///   mono → gameoverlayrenderer64 (4 帧) → KERNELBASE!LoadLibraryExW → ntdll 加载器
    ///   在 ntdll!RtlDosApplyFileIsolationRedirection_Ustr+0x192 因 movaps 栈错位而崩。
    /// 也就是覆盖层的跳板挡在加载器前面，破坏了 x64 的 16 字节栈对齐约定。
    ///
    /// 做法：不装自己的 detour（之前试过 NativeDetour，会在插件加载期和 Mono 抢着装 patch 把游戏搞死），
    /// 而是**周期性比对内存里 kernelbase!LoadLibraryExW 的开头字节和磁盘上 kernelbase.dll 的原始字节**，
    /// 一旦发现被改了（=覆盖层已挂钩）就写回原码。覆盖层若再挂，就再摘。
    ///
    /// 副作用：Steam 覆盖层在游戏内不可用（本来也已经关了），其它 Steam 功能（创意工坊、成就）不受影响。
    /// </summary>
    [BepInPlugin(Guid, "OverlayUnhook", Version)]
    public sealed class OverlayUnhookPlugin : BaseUnityPlugin
    {
        public const string Guid = "local.ps.overlayunhook";
        public const string Version = "1.0.0";
        public const string Tag = "[OverlayUnhook] ";

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandleW(string name);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetModuleFileNameW(IntPtr hModule, System.Text.StringBuilder path, uint size);

        [DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true, BestFitMapping = false)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr addr, UIntPtr size, uint newProtect, out uint oldProtect);

        internal static ManualLogSource Log;

        private IntPtr _addr;          // 内存中的 kernelbase!LoadLibraryExW
        private byte[] _original;      // 磁盘上的原始字节
        private int _probe;            // 比对长度
        private float _nextCheck;
        private int _restores;
        private bool _armed;
        private ConfigEntry<bool> _verbose;

        private void Awake()
        {
            Log = Logger;
            var enabled = Config.Bind("1.General", "Enabled", true, "总开关。");
            _verbose = Config.Bind("2.Debug", "Verbose", false, "每次检查都打日志。");

            if (!enabled.Value)
            {
                Log.LogInfo(Tag + "已禁用");
                return;
            }

            try
            {
                var kb = GetModuleHandleW("kernelbase.dll");
                if (kb == IntPtr.Zero) { Log.LogError(Tag + "找不到 kernelbase.dll"); return; }

                _addr = GetProcAddress(kb, "LoadLibraryExW");
                if (_addr == IntPtr.Zero) { Log.LogError(Tag + "找不到 LoadLibraryExW"); return; }

                var rva = (int)(_addr.ToInt64() - kb.ToInt64());

                var sb = new System.Text.StringBuilder(1024);
                GetModuleFileNameW(kb, sb, (uint)sb.Capacity);
                var file = sb.ToString();
                if (!File.Exists(file))
                {
                    Log.LogError(Tag + "找不到 kernelbase 文件: " + file);
                    return;
                }

                _original = ReadOriginal(new FileInfo(file).Length > 0 ? file : null, rva, 32);
                if (_original == null) { Log.LogError(Tag + "读不到原始字节"); return; }

                _probe = Math.Min(16, _original.Length);
                _armed = true;
                _nextCheck = 0f;
                Log.LogInfo(Tag + "v" + Version + " 已就绪: kernelbase+0x" + rva.ToString("x") +
                            "（覆盖层挂钩后会自动摘除）");
            }
            catch (Exception e)
            {
                Log.LogError(Tag + "初始化失败: " + e);
            }
        }

        private void Update()
        {
            if (!_armed) return;
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 2f;

            try { Check(); }
            catch (Exception e) { Log.LogWarning(Tag + "检查异常: " + e.Message); }
        }

        private unsafe void Check()
        {
            var cur = new byte[_probe];
            fixed (byte* p = cur)
                Buffer.MemoryCopy((void*)_addr, p, cur.Length, cur.Length);

            var differs = false;
            for (var i = 0; i < _probe; i++)
                if (cur[i] != _original[i]) { differs = true; break; }

            if (!differs)
            {
                if (_verbose.Value) Log.LogInfo(Tag + "LoadLibraryExW 仍是原始代码");
                return;
            }

            uint old;
            if (!VirtualProtect(_addr, (UIntPtr)_probe, 0x40 /*RWX*/, out old))
            {
                Log.LogWarning(Tag + "VirtualProtect 失败: " + Marshal.GetLastWin32Error());
                return;
            }

            try
            {
                Marshal.Copy(_original, 0, _addr, _probe);
                _restores++;
                Log.LogInfo(Tag + "覆盖层 hook 已摘除（第 " + _restores + " 次）");
            }
            finally
            {
                uint ignored;
                VirtualProtect(_addr, (UIntPtr)_probe, old, out ignored);
            }
        }

        /// <summary>从磁盘上的 PE 里取 rva 处的原始字节。</summary>
        private static byte[] ReadOriginal(string path, int rva, int count)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var data = File.ReadAllBytes(path);

            var peOff = BitConverter.ToInt32(data, 0x3C);
            var coff = peOff + 4;
            var nsec = BitConverter.ToUInt16(data, coff + 2);
            var optSize = BitConverter.ToUInt16(data, coff + 16);
            var opt = coff + 20;
            var secTable = opt + optSize;

            for (var i = 0; i < nsec; i++)
            {
                var s = secTable + i * 40;
                var vsize = BitConverter.ToInt32(data, s + 8);
                var vaddr = BitConverter.ToInt32(data, s + 12);
                var rawSize = BitConverter.ToInt32(data, s + 16);
                var rawPtr = BitConverter.ToInt32(data, s + 20);

                if (rva < vaddr || rva >= vaddr + Math.Max(vsize, rawSize)) continue;

                var off = rawPtr + (rva - vaddr);
                if (off < 0 || off + count > data.Length) return null;

                var result = new byte[count];
                Array.Copy(data, off, result, 0, count);
                return result;
            }

            return null;
        }
    }
}
