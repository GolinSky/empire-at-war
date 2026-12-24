"""Names the faulting function and a heuristic stack of a Windows crash dump (.dmp) of the player.

usage: python Tools/CrashDumps/dump_stack.py <dump> <module.dll>=<folder with its .pdb> [<module.dll>=<pdb folder> ...]

  <dump>        e.g. %LOCALAPPDATA%\\CrashDumps\\EmpireAtWar.exe.<pid>.dmp (Windows Error Reporting local dumps)
  UnityPlayer   <build>\\UnityPlayer.dll=<Unity>\\Editor\\Data\\PlaybackEngines\\windowsstandalonesupport\\Variations\\
                win64_player_development_il2cpp   (or win64_player_nondevelopment_il2cpp for a release player)
  GameAssembly  <build>\\GameAssembly.dll=<build>\\EmpireAtWar_BackUpThisFolder_ButDontShipItWithYourGame

The DLL must be the one of the crashed build. The stack is a scan of the faulting thread's stack memory for addresses
inside the given modules, so it can list stale frames; the first lines after FAULT are the call chain. Needs no
debugger: it uses dbghelp.dll of Windows. The faulting module and offset of a crash are also in the Windows event log
(Application, source "Application Error").
"""
import ctypes, struct, sys, os
from ctypes import wintypes as w

if len(sys.argv) < 3:
    print(__doc__)
    raise SystemExit(2)

dump = open(sys.argv[1], 'rb').read()
sig, ver, nstreams, dir_rva = struct.unpack_from('<IIII', dump, 0)
streams = {}
for i in range(nstreams):
    t, size, rva = struct.unpack_from('<III', dump, dir_rva + i * 12)
    streams[t] = (rva, size)

def ustr(rva):
    n, = struct.unpack_from('<I', dump, rva)
    return dump[rva + 4:rva + 4 + n].decode('utf-16le')

# ModuleListStream = 4
rva, _ = streams[4]
count, = struct.unpack_from('<I', dump, rva)
modules = []
for i in range(count):
    off = rva + 4 + i * 108
    base, size, checksum, ts, name_rva = struct.unpack_from('<QIIII', dump, off)
    modules.append((base, size, os.path.basename(ustr(name_rva))))

# ExceptionStream = 6
rva, _ = streams[6]
thread_id, _align = struct.unpack_from('<II', dump, rva)
code, flags, record, address, nparams, _a = struct.unpack_from('<IIQQII', dump, rva + 8)
params = struct.unpack_from('<15Q', dump, rva + 8 + 32)
ctx_size, ctx_rva = struct.unpack_from('<II', dump, rva + 8 + 152)
print(f"exception 0x{code:08x} at 0x{address:x} thread {thread_id} params {[hex(p) for p in params[:nparams]]}")
# CONTEXT x64: Rsp at 0x98, Rip at 0xF8
rsp, = struct.unpack_from('<Q', dump, ctx_rva + 0x98)
rip, = struct.unpack_from('<Q', dump, ctx_rva + 0xF8)
regs = struct.unpack_from('<16Q', dump, ctx_rva + 0x78)
print('rip', hex(rip), 'rsp', hex(rsp), 'rax..', [hex(r) for r in regs[:4]])

# ThreadListStream = 3 -> stack memory of the faulting thread
rva, _ = streams[3]
count, = struct.unpack_from('<I', dump, rva)
stack = None
for i in range(count):
    off = rva + 4 + i * 48
    tid, susp, pc, prio, teb, stack_start, stack_size, stack_rva = struct.unpack_from('<IIIIQQII', dump, off)
    if tid == thread_id:
        stack = (stack_start, dump[stack_rva:stack_rva + stack_size])
print('stack bytes', len(stack[1]) if stack else None)

def module_of(addr):
    for base, size, name in modules:
        if base <= addr < base + size: return base, name
    return None, None

dbghelp = ctypes.WinDLL('dbghelp.dll')
kernel32 = ctypes.WinDLL('kernel32.dll')
kernel32.GetCurrentProcess.restype = w.HANDLE
proc = kernel32.GetCurrentProcess()
dbghelp.SymSetOptions.argtypes = [w.DWORD]
dbghelp.SymSetOptions(0x2 | 0x4 | 0x10)  # UNDNAME | DEFERRED_LOADS | LOAD_LINES
dbghelp.SymInitializeW.argtypes = [w.HANDLE, w.LPCWSTR, w.BOOL]
dbghelp.SymLoadModuleExW.argtypes = [w.HANDLE, w.HANDLE, w.LPCWSTR, w.LPCWSTR, ctypes.c_uint64, w.DWORD, ctypes.c_void_p, w.DWORD]
dbghelp.SymLoadModuleExW.restype = ctypes.c_uint64

class SYMBOL_INFOW(ctypes.Structure):
    _fields_ = [('SizeOfStruct', w.ULONG), ('TypeIndex', w.ULONG), ('Reserved', ctypes.c_uint64 * 2), ('Index', w.ULONG),
                ('Size', w.ULONG), ('ModBase', ctypes.c_uint64), ('Flags', w.ULONG), ('Value', ctypes.c_uint64),
                ('Address', ctypes.c_uint64), ('Register', w.ULONG), ('Scope', w.ULONG), ('Tag', w.ULONG),
                ('NameLen', w.ULONG), ('MaxNameLen', w.ULONG), ('Name', ctypes.c_wchar * 1024)]
dbghelp.SymFromAddrW.argtypes = [w.HANDLE, ctypes.c_uint64, ctypes.POINTER(ctypes.c_uint64), ctypes.POINTER(SYMBOL_INFOW)]

wanted = {}
search = []
for arg in sys.argv[2:]:
    dll, folder = arg.split('=')
    wanted[os.path.basename(dll).lower()] = dll
    search.append(folder)
if not dbghelp.SymInitializeW(proc, ';'.join(search), False): raise SystemExit('SymInitialize failed')
loaded = {}
for base, size, name in modules:
    if name.lower() in wanted:
        r = dbghelp.SymLoadModuleExW(proc, None, wanted[name.lower()], None, base, size, None, 0)
        loaded[name.lower()] = base
        print('loaded', name, hex(base), 'ok' if r else f'failed {ctypes.get_last_error()}')

def name_of(addr):
    sym = SYMBOL_INFOW(); sym.SizeOfStruct = 88; sym.MaxNameLen = 1023
    disp = ctypes.c_uint64()
    if dbghelp.SymFromAddrW(proc, addr, ctypes.byref(disp), ctypes.byref(sym)): return f"{sym.Name}+0x{disp.value:x}"
    return None

base, name = module_of(rip)
print(f"FAULT {name}+0x{rip - base:x}  {name_of(rip)}" if base else f"FAULT {hex(rip)} (no module)")
if stack:
    start, mem = stack
    first = max(0, rsp - start)
    shown = 0
    for off in range(first - first % 8, len(mem) - 8, 8):
        value, = struct.unpack_from('<Q', mem, off)
        base, name = module_of(value)
        if base and name.lower() in loaded:
            n = name_of(value)
            if n:
                print(f"  rsp+0x{start + off - rsp:04x}  {name}+0x{value - base:x}  {n}")
                shown += 1
                if shown >= 45: break
