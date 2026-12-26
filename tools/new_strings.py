"""После обновления игры: ищет в её файлах строки, которых нет ни в одном словаре.

python tools/new_strings.py "<папка игры>" <out.json>
  code   — литералы из Assembly-CSharp.dll (куча #US)
  assets — похожие на предложения строки из level* и *.assets
Результат — кандидаты: среди них есть и служебные строки, перевод отбирается вручную.
"""
import json
import pathlib
import re
import struct
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
data = pathlib.Path(sys.argv[1]) / "People Playground_Data"

known = set()
for f in (ROOT / "translations").glob("*.json"):
    for k in json.loads(f.read_text(encoding="utf-8-sig")):
        for part in [k, *k.split("\n")]:
            known.add(part.strip().lower())


def is_new(s: str) -> bool:
    s = re.sub(r"\{(\d):[^}]*\}", r"{\1}", s).strip()
    return s.lower() not in known and any(p.strip() and p.strip().lower() not in known for p in s.split("\n"))


def user_strings(path: pathlib.Path) -> list[str]:
    b = path.read_bytes()
    root = b.index(b"BSJB")
    vlen = struct.unpack_from("<I", b, root + 12)[0]
    p = root + 16 + vlen
    count = struct.unpack_from("<H", b, p + 2)[0]
    p += 4
    for _ in range(count):
        off, size = struct.unpack_from("<II", b, p)
        end = b.index(b"\0", p + 8)
        name = b[p + 8:end]
        p = p + 8 + ((len(name) + 4) & ~3)
        if name == b"#US":
            break
    else:
        raise SystemExit("нет кучи #US")
    i, stop, out = root + off + 1, root + off + size, []
    while i < stop:
        c = b[i]
        if c < 0x80:
            n, i = c, i + 1
        elif c < 0xC0:
            n, i = (c & 0x3F) << 8 | b[i + 1], i + 2
        else:
            n, i = (c & 0x1F) << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3], i + 4
        if n:
            out.append(b[i:i + n - 1].decode("utf-16-le", "replace"))
        i += n
    return out


def asset_strings(path: pathlib.Path) -> list[str]:
    b = path.read_bytes()
    i, out = 0, []
    while i + 4 < len(b):
        n = struct.unpack_from("<I", b, i)[0]
        if 3 <= n <= 4000 and i + 4 + n <= len(b):
            try:
                t = b[i + 4:i + 4 + n].decode("utf-8")
            except UnicodeDecodeError:
                t = ""
            if t and all(c.isprintable() or c in "\r\n\t" for c in t):
                out.append(t)
                i = (i + 4 + n + 3) & ~3
                continue
        i += 4
    return out


code = [s for s in user_strings(data / "Managed" / "Assembly-CSharp.dll")
        if re.search(r"[A-Za-z]{3}", s) and " " in s.strip() and is_new(s)]
assets = []
for f in sorted(data.iterdir()):
    if f.name.startswith("level") or f.suffix == ".assets":
        assets += [s for s in asset_strings(f) if re.search(r"[a-z]{2,} [a-z]{2,}", s) and is_new(s)]
out = {"code": list(dict.fromkeys(code)), "assets": list(dict.fromkeys(assets))}
pathlib.Path(sys.argv[2]).write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
print(f"code={len(out['code'])} assets={len(out['assets'])}")
