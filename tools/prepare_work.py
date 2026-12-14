"""Готовит задания для перевода из ru_dump.json: строки, которых ещё нет в translations/*.json.

python tools/prepare_work.py <ru_dump.json> <out_dir>
Создаёт:
  names.json  — названия предметов и категорий {en: ""}
  descriptions.json — описания предметов и категорий {en: ""}
  ui_N.json — прочие строки интерфейса порциями
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
dump = json.loads(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
out = pathlib.Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)

known = set()
for f in (ROOT / "translations").glob("*.json"):
    known.update(json.loads(f.read_text(encoding="utf-8-sig")).keys())
known_lower = {k.lower() for k in known}

KEYCODE = re.compile(r"^(Alpha\d|Mouse\d|Keypad\w*|(Left|Right)(Shift|Alt|Control|Command|Apple|Windows|Bracket)|F\d{1,2}|[A-Z0-9]|"
                     r"Space|None|Backspace|Tab|Return|Escape|Delete|Insert|Home|End|PageUp|PageDown|UpArrow|DownArrow|"
                     r"LeftArrow|RightArrow|BackQuote|Minus|Equals|Comma|Period|Slash|Backslash|Semicolon|Quote|CapsLock|"
                     r"Numlock|ScrollLock|Print|Pause|Menu|JoystickButton\d+|Joystick\d+Button\d+)$")


def is_new(s: str) -> bool:
    return s and s not in known and s.lower() not in known_lower


names, descs = {}, {}
for c in dump["catalog"]:
    if is_new(c["name"]):
        names[c["name"]] = ""
    d = c["description"]
    if is_new(d):
        descs[d] = ""

ui = []
seen = set(names) | set(descs)
for s in dump["missing"]:
    if s in seen or not is_new(s) or KEYCODE.match(s.strip()):
        continue
    seen.add(s)
    ui.append(s)

(out / "names.json").write_text(json.dumps(names, ensure_ascii=False, indent=1), encoding="utf-8")
(out / "descriptions.json").write_text(json.dumps(descs, ensure_ascii=False, indent=1), encoding="utf-8")
CHUNK = int(sys.argv[3]) if len(sys.argv) > 3 else 400
for i in range(0, len(ui), CHUNK):
    part = {s: "" for s in ui[i:i + CHUNK]}
    (out / f"ui_{i // CHUNK + 1}.json").write_text(json.dumps(part, ensure_ascii=False, indent=1), encoding="utf-8")
print(f"names={len(names)} descriptions={len(descs)} ui={len(ui)} -> {out}")
