import sys, struct, os
from minidump.minidumpfile import MinidumpFile

"""
读 Windows 崩溃 dump（minidump），输出定位崩溃原因最关键的几项：
  1. 异常码 / 故障地址 / 故障线程
  2. 故障指令反汇编（用本机同版本 DLL 的 PE 段表定位 RVA）
  3. 故障线程的寄存器与栈上「落在模块里」的返回地址
  4. **最后加载的 N 个模块**（判断崩溃前进程刚开始做什么，最有用的线索）

用法:
  python scripts/analyze_crash_dump.py "<dump 路径>" [--tail 20]

依赖: pip install minidump capstone
"""


def load_pe(path):
    data = open(path, "rb").read()
    e_lfanew = struct.unpack_from("<I", data, 0x3C)[0]
    coff = e_lfanew + 4
    nsec = struct.unpack_from("<H", data, coff + 2)[0]
    opt_size = struct.unpack_from("<H", data, coff + 16)[0]
    opt = coff + 20
    image_base = struct.unpack_from("<Q", data, opt + 24)[0]
    sections = []
    tbl = opt + opt_size
    for i in range(nsec):
        s = tbl + i * 40
        name = data[s:s + 8].rstrip(b"\0").decode("latin1")
        vsize, vaddr = struct.unpack_from("<II", data, s + 8)
        rawsize, rawptr = struct.unpack_from("<II", data, s + 16)
        sections.append((name, vaddr, max(vsize, rawsize), rawptr))
    return data, image_base, sections


def rva_to_off(sections, rva):
    for name, vaddr, size, rawptr in sections:
        if vaddr <= rva < vaddr + size:
            return rawptr + (rva - vaddr)
    return None


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2

    path = sys.argv[1]
    tail = 18
    if "--tail" in sys.argv:
        tail = int(sys.argv[sys.argv.index("--tail") + 1])

    mf = MinidumpFile.parse(path)
    si = mf.sysinfo
    print("== dump:", path)
    print("OS build:", si.MajorVersion, si.MinorVersion, si.BuildNumber,
          " modules:", len(mf.modules.modules))

    rec = mf.exception.exception_records[0]
    er = rec.ExceptionRecord
    print("== exception:", er.ExceptionCode, " faulting thread:", rec.ThreadId)
    print("   exception address:", hex(er.ExceptionAddress))
    info = [int(p) & 0xFFFFFFFFFFFFFFFF for p in er.ExceptionInformation[:2]]
    print("   access info:", [hex(x) for x in info])

    mods = [(m.baseaddress, m.baseaddress + (m.size or 1), m.name) for m in mf.modules.modules]

    def resolve(addr):
        for base, end, name in mods:
            if base <= addr < end:
                return f"{os.path.basename(name)}+0x{addr - base:x}"
        return None

    mod = resolve(er.ExceptionAddress)
    print("   faulting module:", mod)
    print("   (access info[0]=0 读 / 1 写；[1]=0xffffffffffffffff 表示系统没给出地址，常见于指令对齐/栈异常)")

    thr = next((t for t in mf.threads.threads if t.ThreadId == rec.ThreadId), None)
    if thr is not None:
        ctx = thr.ContextObject
        for reg in ("Rip", "Rsp", "Rbp", "Rax", "Rcx", "Rdx", "Rsi", "Rdi"):
            v = getattr(ctx, reg, None)
            if v is not None:
                extra = resolve(v)
                print(f"   {reg}={v:#x}" + (f"  ({extra})" if extra else ""))

        rsp = getattr(ctx, "Rsp", 0)
        reader = mf.get_reader()
        try:
            stack = reader.read(rsp, 0x2000)
        except Exception:
            stack = b""
        print("\n== 栈上落在模块里的值（rsp 递增）")
        n = 0
        for i in range(0, len(stack) - 8, 8):
            v = struct.unpack_from("<Q", stack, i)[0]
            r = resolve(v)
            if r:
                print(f"   rsp+0x{i:04x}  {r}")
                n += 1
                if n >= 40:
                    break

    print(f"\n== 最后加载的 {tail} 个模块（崩溃前进程正在做什么）")
    for i, m in enumerate(mf.modules.modules[-tail:], start=len(mf.modules.modules) - tail):
        print(f"   {i:3d} {os.path.basename(m.name)}")

    # 反汇编故障指令（同版本 DLL 才能对上）
    if mod and mod.lower().startswith("ntdll"):
        dll = r"C:\Windows\System32\ntdll.dll"
        try:
            import capstone
            rva = er.ExceptionAddress - next(b for b, e, n in mods if os.path.basename(n).lower() == "ntdll.dll")
            data, image_base, sections = load_pe(dll)
            off = rva_to_off(sections, rva)
            if off:
                print(f"\n== ntdll+{rva:#x} 附近反汇编（本机 {dll}）")
                md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
                start = max(0, off - 48)
                code = data[start:start + 128]
                base = image_base + rva - 48
                for ins in md.disasm(code, base):
                    mark = "   <<< 崩溃指令" if ins.address == image_base + rva else ""
                    print(f"   {ins.address - image_base:#08x}  {ins.bytes.hex():<20} {ins.mnemonic} {ins.op_str}{mark}")
        except Exception as e:
            print("   反汇编失败:", e)

    return 0


if __name__ == "__main__":
    sys.exit(main())
