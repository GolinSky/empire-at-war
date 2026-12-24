"""Names the functions behind the managed allocations of a profiler capture of the IL2CPP player.

usage: python Tools/LoadingAudit/Profiling/allocation_report.py <stacks.tsv> <build folder> [samples]

  <stacks.tsv>     written by DumpAllocStacks.cs: count, bytes, call stack addresses per line
  <build folder>   the build the capture came from, e.g. Builds/LoadingAudit/<stamp>-<commit>
  [samples]        samples of the marker in the capture (DumpAllocStacks prints it); the report divides by it

The capture holds raw addresses. The load address of GameAssembly.dll is not in it, so this tries every 64 KiB
base and keeps the one where the addresses are return addresses (they follow a call instruction). Names come from
GameAssembly.pdb through dbghelp.dll of Windows.
"""
import ctypes, struct, sys, os, re, collections
from ctypes import wintypes as w

tsv, build = sys.argv[1:3]
N = int(sys.argv[3]) if len(sys.argv) > 3 else 1
dll = os.path.join(build, 'GameAssembly.dll')
pdb_folder = os.path.join(build, 'EmpireAtWar_BackUpThisFolder_ButDontShipItWithYourGame')
rows = []
for line in open(tsv, encoding='utf-8'):
    c, b, s = line.rstrip('\n').split('\t')
    rows.append((int(c), int(b), [int(a, 16) for a in s.split()]))
addresses = sorted({a for _, _, st in rows for a in st})
print('stacks', len(rows), 'unique addresses', len(addresses))

data = open(dll, 'rb').read()
pe, = struct.unpack_from('<I', data, 0x3c)
nsec, = struct.unpack_from('<H', data, pe + 6)
optsize, = struct.unpack_from('<H', data, pe + 20)
image_size, = struct.unpack_from('<I', data, pe + 24 + 56)
sections = []
for i in range(nsec):
    off = pe + 24 + optsize + i * 40
    name = data[off:off + 8].rstrip(b'\0').decode()
    vsize, vaddr, rsize, raw = struct.unpack_from('<IIII', data, off + 8)
    flags, = struct.unpack_from('<I', data, off + 36)
    sections.append((name, vaddr, vsize, raw, rsize, flags))
code = [s for s in sections if s[5] & 0x20000000]
print('image size', hex(image_size), 'code sections', [(s[0], hex(s[1]), hex(s[2])) for s in code])

def is_return_address(rva):
    for _, vaddr, vsize, raw, rsize, _f in code:
        if vaddr + 8 <= rva < vaddr + min(vsize, rsize): break
    else:
        return False
    o = raw + rva - vaddr
    if data[o - 5] == 0xE8: return True
    for back in (2, 3, 6, 7):
        if data[o - back] == 0xFF and (data[o - back + 1] & 0x38) == 0x10: return True
    return False

# The module is the cluster of addresses below UnityPlayer's; try every 64 KiB base that keeps them inside the image.
cluster = [a for a in addresses if 0x7ff8f0000000 <= a < 0x7ff900000000]
lo, hi = min(cluster), max(cluster)
print('cluster', hex(lo), hex(hi), len(cluster))
best = (0, None)
sample = cluster[::max(1, len(cluster) // 400)]
base = (lo & ~0xFFFF)
while base > hi - image_size - 0x10000:
    if hi - base < image_size:
        score = sum(1 for a in sample if is_return_address(a - base))
        if score > best[0]: best = (score, base)
    base -= 0x10000
print('best base', hex(best[1]), 'score', best[0], 'of', len(sample))
if best[0] < 0.9 * len(sample):
    raise SystemExit('The build does not match the capture: no base makes the addresses return addresses. '
                     'Use the build the capture was recorded from.')
base = best[1]

dbghelp = ctypes.WinDLL('dbghelp.dll'); kernel32 = ctypes.WinDLL('kernel32.dll')
kernel32.GetCurrentProcess.restype = w.HANDLE
proc = kernel32.GetCurrentProcess()
dbghelp.SymSetOptions.argtypes = [w.DWORD]; dbghelp.SymSetOptions(0x2 | 0x4)
dbghelp.SymInitializeW.argtypes = [w.HANDLE, w.LPCWSTR, w.BOOL]
dbghelp.SymLoadModuleExW.argtypes = [w.HANDLE, w.HANDLE, w.LPCWSTR, w.LPCWSTR, ctypes.c_uint64, w.DWORD, ctypes.c_void_p, w.DWORD]
dbghelp.SymLoadModuleExW.restype = ctypes.c_uint64
class SYMBOL_INFOW(ctypes.Structure):
    _fields_ = [('SizeOfStruct', w.ULONG), ('TypeIndex', w.ULONG), ('Reserved', ctypes.c_uint64 * 2), ('Index', w.ULONG),
                ('Size', w.ULONG), ('ModBase', ctypes.c_uint64), ('Flags', w.ULONG), ('Value', ctypes.c_uint64),
                ('Address', ctypes.c_uint64), ('Register', w.ULONG), ('Scope', w.ULONG), ('Tag', w.ULONG),
                ('NameLen', w.ULONG), ('MaxNameLen', w.ULONG), ('Name', ctypes.c_wchar * 1024)]
dbghelp.SymFromAddrW.argtypes = [w.HANDLE, ctypes.c_uint64, ctypes.POINTER(ctypes.c_uint64), ctypes.POINTER(SYMBOL_INFOW)]
if not dbghelp.SymInitializeW(proc, pdb_folder, False): raise SystemExit('SymInitialize failed')
if not dbghelp.SymLoadModuleExW(proc, None, dll, None, base, image_size, None, 0): raise SystemExit('load failed')
names = {}
for a in cluster:
    sym = SYMBOL_INFOW(); sym.SizeOfStruct = 88; sym.MaxNameLen = 1023
    disp = ctypes.c_uint64()
    names[a] = sym.Name if dbghelp.SymFromAddrW(proc, a, ctypes.byref(disp), ctypes.byref(sym)) else None
print('resolved', sum(1 for v in names.values() if v), 'of', len(names))
named = [(c, b, [names.get(a) or ('?' if 0x7ff8f0000000 <= a < 0x7ff900000000 else 'engine') for a in st]) for c, b, st in rows]

tot_c = sum(r[0] for r in rows); tot_b = sum(r[1] for r in rows)
print(f"per sample: {tot_c/N:.0f} allocations, {tot_b/N/1024:.0f} KB")
RUNTIME=re.compile(r'^(il2cpp::|il2cpp_|GC_|engine$|\?$|Object::New|SZArrayNew|GenericArrayNew|Array::New|String::New|RuntimeObject|baselib|std::|operator |`|__|_guard|Box$|il2cpp_codegen|GarbageCollector|mono_|Marshal)')
def short(n): return re.sub(r'_m[0-9A-F]{40}.*$','',n)
leaf=collections.Counter(); leafb=collections.Counter(); inc=collections.Counter(); incb=collections.Counter()
for c,b,st in named:
    names=[short(x) for x in st]
    managed=[x for x in names if not RUNTIME.match(x)]
    if managed:
        leaf[managed[0]]+=c; leafb[managed[0]]+=b
    for x in set(managed): inc[x]+=c; incb[x]+=b
print("\n== leaf (function that allocates), by count")
for k,v in leaf.most_common(28): print(f"{v/N:7.0f} allocs {leafb[k]/N/1024:6.1f} KB  {k[:110]}")
print("\n== inclusive, by count (per sample)")
for k,v in inc.most_common(60): print(f"{v/N:7.0f} allocs {incb[k]/N/1024:6.1f} KB  {k[:110]}")
