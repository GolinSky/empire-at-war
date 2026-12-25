"""W4 feature-folder mover: git mv + namespace rewrite + using fix-ups.

Usage: python Tools/Refactor/feature_move.py <spec.txt> [--dry-run]

Spec lines (paths relative to Assets/Scripts; '#' comments):
  skip <file.cs>                        keep this file where it is
  move <src folder|file> <dst folder> <namespace>
    <dst folder> may leave Assets/Scripts: ../Game/Content is Assets/Game/Content.
A folder move keeps sub-folders under <dst folder>. Later lines win for a file.
"""
import os
import posixpath
import re
import subprocess
import sys
from collections import defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCRIPTS = "Assets/Scripts"
GAME = "Assets/Game"
SCAN_ROOTS = ["Assets/Scripts", "Assets/Game", "Assets/Sandbox", "Tools"]
SKIP_DIRS = {"Tools/AloImport/.state", "Tools/Refactor"}
TEXT_EXT = (".cs", ".txt", ".md", ".py", ".ps1")
TYPE_KW = {"class", "struct", "interface", "enum", "record", "delegate"}
MODIFIERS = {"public", "internal", "private", "protected", "static", "sealed", "abstract", "partial",
             "readonly", "unsafe", "ref", "new", "file"}
IDENT = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")


def rel(p):
    return os.path.relpath(p, ROOT).replace("\\", "/")


def strip_code(text):
    """Blank comments, strings and chars (keep line structure)."""
    out = []
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        if text.startswith("//", i):
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i)); i = j
        elif text.startswith("/*", i):
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append(re.sub(r"[^\n]", " ", text[i:j])); i = j
        elif c == '"' or (c in "@$" and i + 1 < n and text[i + 1] in '"@$'):
            j = i
            verbatim = False
            while j < n and text[j] in "@$":
                verbatim = verbatim or text[j] == "@"; j += 1
            if j >= n or text[j] != '"':
                out.append(c); i += 1; continue
            if text.startswith('"""', j):
                k = text.find('"""', j + 3)
                k = n if k < 0 else k + 3
            else:
                k = j + 1
                while k < n:
                    if verbatim and text[k] == '"' and k + 1 < n and text[k + 1] == '"':
                        k += 2; continue
                    if not verbatim and text[k] == "\\":
                        k += 2; continue
                    if text[k] == '"' or (not verbatim and text[k] == "\n"):
                        k += 1; break
                    k += 1
            out.append('""' + re.sub(r"[^\n]", " ", text[i:k])[2:]); i = k
        elif c == "'":
            k = i + 1
            while k < n and text[k] != "'" and text[k] != "\n":
                k += 2 if text[k] == "\\" else 1
            out.append(" " * (k + 1 - i)); i = k + 1
        else:
            out.append(c); i += 1
    return "".join(out)


class SourceFile:
    def __init__(self, path):
        self.path = path
        with open(os.path.join(ROOT, path), "rb") as fh:
            raw = fh.read()
        self.bom = raw.startswith(b"\xef\xbb\xbf")
        self.text = raw.decode("utf-8-sig")
        self.code = strip_code(self.text)
        self.namespaces = []
        self.types = []            # top-level type names
        self.extension_methods = set()
        self.usings = set()
        self._scan()
        # strings kept: interpolation holes ($"{BattleClock.Now}") reference types too
        no_comments = re.sub(r"/\*.*?\*/", " ", self.text, flags=re.S)
        no_comments = re.sub(r"(?m)^\s*//.*$", " ", no_comments)
        self.ids = set(IDENT.findall(no_comments))
        self.ids |= {i + "Attribute" for i in self.ids}  # [Foo] refers to FooAttribute

    def _scan(self):
        for m in re.finditer(r"^\s*(?:global\s+)?using\s+(?!static\b)([A-Za-z_][\w.]*)\s*;", self.code, re.M):
            self.usings.add(m.group(1))
        tokens = re.findall(r"[A-Za-z_][\w.]*|[{};()<>=,\[\]]", self.code)
        stack = []  # 'ns' | 'type' | 'other'
        pending = None
        file_scoped_ns = False
        i = 0
        prev = None
        while i < len(tokens):
            t = tokens[i]
            if t == "namespace" and i + 1 < len(tokens):
                name = tokens[i + 1]
                outer = ".".join(s[1] for s in stack if s[0] == "ns")
                full = outer + "." + name if outer else name
                self.namespaces.append(full)
                if i + 2 < len(tokens) and tokens[i + 2] == ";":
                    file_scoped_ns = True
                    stack.append(("ns", name, True)); i += 3; continue
                pending = ("ns", name); i += 2; continue
            if t in TYPE_KW and prev not in (".", "where") and i + 1 < len(tokens):
                j = i + 1
                if t == "delegate":
                    # delegate <ret> Name(
                    while j + 1 < len(tokens) and tokens[j + 1] != "(":
                        j += 1
                    if pending is None and self._top_level(stack):
                        self.types.append(tokens[j].split(".")[-1])
                    i = j + 1; prev = None; continue
                if t == "record" and tokens[j] in ("class", "struct"):
                    j += 1
                name = tokens[j]
                if IDENT.fullmatch(name) and pending is None:
                    if self._top_level(stack):
                        self.types.append(name)
                    pending = ("type", name)
                i = j + 1; prev = None; continue
            if t == "{":
                stack.append(pending if pending else ("other", ""))
                pending = None
            elif t == "}":
                while stack and len(stack[-1]) == 3:  # file-scoped ns never pops
                    break
                if stack and len(stack[-1]) != 3:
                    stack.pop()
            elif t == ";" and pending and pending[0] == "type":
                pending = None  # record Foo(...);
            prev = t
            i += 1
        for m in re.finditer(r"static\s+[\w<>\[\],.? ]+?\s+(\w+)\s*(?:<[^>]*>)?\s*\(\s*this\s", self.code):
            self.extension_methods.add(m.group(1))

    @staticmethod
    def _top_level(stack):
        return all(s[0] == "ns" for s in stack)

    @property
    def namespace(self):
        return self.namespaces[0] if self.namespaces else ""


def ancestors(ns):
    parts = ns.split(".") if ns else []
    return {".".join(parts[:k]) for k in range(1, len(parts) + 1)}


def visible(ns, file_ns, usings):
    return ns == "" or ns in usings or ns in ancestors(file_ns)


def walk_sources():
    for root in SCAN_ROOTS:
        for dp, dns, fns in os.walk(os.path.join(ROOT, root)):
            r = rel(dp)
            if any(r == s or r.startswith(s + "/") for s in SKIP_DIRS):
                dns[:] = []
                continue
            for f in fns:
                if f.endswith(".cs"):
                    yield rel(os.path.join(dp, f))


def parse_spec(path):
    moves = {}  # src file -> (dst file, ns)
    skips = set()
    for raw in open(path, encoding="utf-8"):
        line = raw.split("#", 1)[0].strip()
        if not line:
            continue
        parts = line.split()
        if parts[0] == "skip":
            skips.add(f"{SCRIPTS}/{parts[1]}")
            continue
        _, src, dst, ns = parts
        src_abs = os.path.join(ROOT, SCRIPTS, src)
        if os.path.isdir(src_abs):
            for dp, _, fns in os.walk(src_abs):
                for f in fns:
                    if f.endswith(".meta"):
                        continue
                    s = rel(os.path.join(dp, f))
                    sub = os.path.relpath(os.path.join(dp, f), src_abs).replace("\\", "/")
                    moves[s] = (posixpath.normpath(f"{SCRIPTS}/{dst}/{sub}"), ns)
        elif os.path.isfile(src_abs):
            moves[f"{SCRIPTS}/{src}"] = (posixpath.normpath(f"{SCRIPTS}/{dst}/{os.path.basename(src)}"), ns)
        else:
            print(f"WARN spec source gone (already moved?): {src}")
    for s in skips:
        moves.pop(s, None)
    return moves


def insert_usings(text, new):
    eol = "\r" if "\r\n" in text else ""
    lines = text.split("\n")
    using_idx = [i for i, l in enumerate(lines) if re.match(r"\s*using\s+(?!static\b)[\w.]+\s*;", l)
                 and not l.startswith(" ")]
    for ns in sorted(new):
        stmt = f"using {ns};{eol}"
        if not using_idx:
            lines.insert(0, stmt)
            if len(lines) > 1 and lines[1].strip():
                lines.insert(1, eol)
            using_idx = [0]
            continue
        pos = None
        for i in using_idx:
            cur = re.match(r"\s*using\s+([\w.]+)", lines[i]).group(1)
            if not cur.startswith("System") and not cur.startswith("Unity") and cur > ns and ns.startswith("EmpireAtWar"):
                pos = i
                break
        if pos is None:
            ew = [i for i in using_idx if "EmpireAtWar" in lines[i]]
            pos = (ew[-1] if ew else using_idx[-1]) + 1
        lines.insert(pos, stmt)
        using_idx = [i + (1 if i >= pos else 0) for i in using_idx] + [pos]
        using_idx.sort()
    return "\n".join(lines)


def remove_usings(text, gone):
    for ns in gone:
        text = re.sub(r"^[ \t]*using\s+" + re.escape(ns) + r"\s*;[ \t]*\r?\n", "", text, flags=re.M)
    return text


def git_mv(src, dst):
    """Plain file move; `git add -A` at commit time records it as a rename."""
    os.replace(os.path.join(ROOT, src), os.path.join(ROOT, dst))


def main():
    spec, dry = sys.argv[1], "--dry-run" in sys.argv
    moves = parse_spec(spec)
    files = {p: SourceFile(p) for p in walk_sources()}
    decl_files = {p: f for p, f in files.items() if p.startswith((SCRIPTS + "/", GAME + "/", "Assets/Sandbox"))}

    ns_types_before = defaultdict(set)
    ns_ext_before = defaultdict(set)
    for f in decl_files.values():
        for t in f.types:
            ns_types_before[f.namespace].add(t)
        ns_ext_before[f.namespace] |= f.extension_methods

    moved_types = {}  # name -> (old, new)
    moved_ext = {}    # extension method name -> (old, new)
    moved_ext_files = set()
    new_ns_of = {}
    for src, (dst, ns) in moves.items():
        if not src.endswith(".cs"):
            continue
        f = files[src]
        if len(set(f.namespaces)) > 1:
            print(f"WARN multiple namespaces in {src}: {f.namespaces}")
        if not f.namespaces:
            print(f"WARN no namespace in {src} (left global)")
            continue
        if ns == "=":  # keep namespace (e.g. Mirror *Message types)
            ns = f.namespace
        new_ns_of[src] = ns
        for t in f.types:
            moved_types[t] = (f.namespace, ns)
        for m in f.extension_methods:
            moved_ext.setdefault(m, set()).add((f.namespace, ns))
        if f.extension_methods:
            moved_ext_files.add(src)

    ns_types_after = defaultdict(set)
    ns_ext_after = defaultdict(set)
    for p, f in decl_files.items():
        ns = new_ns_of.get(p, f.namespace)
        for t in f.types:
            ns_types_after[ns].add(t)
        ns_ext_after[ns] |= f.extension_methods
    all_ns_after = set(ns_types_after)
    for ns in list(all_ns_after):
        all_ns_after |= ancestors(ns)
    # namespaces declared by files outside the decl index (tests, sandbox) still count
    for p0, f in files.items():
        all_ns_after |= ancestors(new_ns_of.get(p0, f.namespace))

    dup = defaultdict(set)
    for ns, ts in ns_types_after.items():
        for t in ts:
            dup[t].add(ns)
    for t in sorted(moved_types):
        if len(dup[t]) > 1:
            print(f"WARN type name {t} exists in {sorted(dup[t])}")

    qualified = [(t, re.compile(r"\b" + re.escape(o) + r"\." + re.escape(t) + r"\b"), f"{n}.{t}")
                 for t, (o, n) in moved_types.items() if o != n]
    # partial qualification from inside EmpireAtWar.*: Entities.CaptureSites.SiteFacilityType
    for t, (o, n) in moved_types.items():
        parts = o.split(".")
        for k in range(1, len(parts)):
            suffix = ".".join(parts[k:])
            qualified.append((t, re.compile(r"(?<![\w.])" + re.escape(suffix) + r"\." + re.escape(t) + r"\b"),
                              f"{n}.{t}"))

    edits = {}
    for p, f in files.items():
        old_ns = f.namespace
        new_ns = new_ns_of.get(p, old_ns)
        need, drop = set(), set()
        for t, (o, n) in moved_types.items():
            if t in f.ids and t not in f.types and visible(o, old_ns, f.usings) and not visible(n, new_ns, f.usings):
                need.add(n)
        for m, pairs in moved_ext.items():
            for o, n in pairs:
                if m in f.ids and p not in moved_ext_files and visible(o, old_ns, f.usings) \
                        and not visible(n, new_ns, f.usings):
                    need.add(n)
        if p in new_ns_of and new_ns != old_ns:
            for ns, ts in ns_types_before.items():
                if not visible(ns, old_ns, f.usings) or visible(ns, new_ns, f.usings):
                    continue
                still = (ns_types_after.get(ns, set()) & f.ids) - set(f.types)
                ext = ns_ext_after.get(ns, set()) & f.ids
                if still or ext:
                    need.add(ns)
        for u in f.usings:
            if u.startswith("EmpireAtWar") and u not in all_ns_after:
                drop.add(u); continue
            if u not in {o for o, _ in moved_types.values()}:
                continue
            if not (ns_types_after.get(u, set()) & f.ids) and not (ns_ext_after.get(u, set()) & f.ids) \
                    and any(t in f.ids for t, (o, _) in moved_types.items() if o == u):
                drop.add(u)
        need -= {new_ns}
        need -= (f.usings - drop)
        text = f.text
        if p in new_ns_of and new_ns != old_ns:
            text = re.sub(r"(^\s*namespace\s+)" + re.escape(old_ns) + r"(?=\s*[;{\r\n])", r"\g<1>" + new_ns,
                          text, count=1, flags=re.M)
        for t, rx, repl in qualified:
            if t in text:
                text = rx.sub(repl, text)
        if drop:
            text = remove_usings(text, drop)
        if need:
            text = insert_usings(text, need)
        if text != f.text:
            edits[p] = text

    # non-.cs text files: qualified names only
    for root in ["Assets/Scripts", "Assets/Game", "Tools"]:
        for dp, dns, fns in os.walk(os.path.join(ROOT, root)):
            r = rel(dp)
            if any(r == s or r.startswith(s + "/") for s in SKIP_DIRS):
                dns[:] = []; continue
            for fn in fns:
                if fn.endswith(TEXT_EXT) and not fn.endswith(".cs"):
                    p = rel(os.path.join(dp, fn))
                    try:
                        t0 = open(os.path.join(ROOT, p), encoding="utf-8", newline="").read()
                    except (UnicodeDecodeError, OSError):
                        continue
                    t1 = t0
                    for t, rx, repl in qualified:
                        if t in t1:
                            t1 = rx.sub(repl, t1)
                    if t1 != t0:
                        edits[p] = t1

    print(f"moves: {len(moves)} files; moved types: {len(moved_types)}; edited files: {len(edits)}")
    if dry:
        for src, (dst, ns) in sorted(moves.items()):
            print(f"  {src} -> {dst} [{ns}]")
        for p in sorted(edits):
            print(f"  edit {p}")
        return

    for p, text in edits.items():
        bom = p in files and files[p].bom
        with open(os.path.join(ROOT, p), "wb") as fh:
            fh.write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))
    pairs = [(s0, d0) for s0, (d0, _) in sorted(moves.items()) if s0 != d0]
    os.makedirs(os.path.join(ROOT, "Temp"), exist_ok=True)
    with open(os.path.join(ROOT, "Temp", "w4_moves.txt"), "w", encoding="utf-8") as fh:
        fh.write("\n".join(f"{a}|{b}" for a, b in pairs))
    if pairs:
        r = subprocess.run(["unity", "command", "script", "eval", "--file", "Tools/Refactor/UnityBatchMove.cs",
                            "--timeout", "600", "--json"], cwd=ROOT, capture_output=True, text=True, shell=True)
        print(r.stdout.strip()[:2000] or r.stderr.strip()[:2000])
    # remove emptied source folders (+ their .meta)
    for src in sorted({os.path.dirname(s) for s in moves}, key=len, reverse=True):
        d = src
        while d.startswith(SCRIPTS + "/"):
            full = os.path.join(ROOT, d)
            if os.path.isdir(full) and not os.listdir(full):
                os.rmdir(full)
                meta = full + ".meta"
                if os.path.exists(meta):
                    os.remove(meta)
                d = os.path.dirname(d)
            else:
                break


if __name__ == "__main__":
    main()
