"""Проверка переведённого файла: валидный JSON, те же ключи, сохранены теги, плейсхолдеры и переводы строк."""
import json
import re
import sys

src = json.load(open(sys.argv[1], encoding="utf-8-sig"))
dst = json.load(open(sys.argv[2], encoding="utf-8-sig"))
problems = []
missing = [k for k in src if k not in dst]
extra = [k for k in dst if k not in src]
if missing:
    problems.append(f"нет ключей: {len(missing)}, напр. {missing[:3]!r}")
if extra:
    problems.append(f"лишние ключи: {len(extra)}, напр. {extra[:3]!r}")

TAG = re.compile(r"<[^>]+>")
PH = re.compile(r"\{\d+\}|%[sd]")
for en, ru in dst.items():
    if not ru:
        continue
    if sorted(TAG.findall(en)) != sorted(TAG.findall(ru)):
        problems.append(f"теги отличаются: {en[:60]!r}")
    if sorted(PH.findall(en)) != sorted(PH.findall(ru)):
        problems.append(f"плейсхолдеры отличаются: {en[:60]!r}")
    if en.count("\n") != ru.count("\n"):
        problems.append(f"число строк (\\n) отличается: {en[:60]!r}")
    if en.endswith(" ") != ru.endswith(" ") or en.startswith(" ") != ru.startswith(" "):
        problems.append(f"крайние пробелы отличаются: {en[:60]!r}")

done = sum(1 for v in dst.values() if v)
print(f"переведено {done} из {len(src)}")
for p in problems:
    print("!", p)
sys.exit(1 if problems else 0)
