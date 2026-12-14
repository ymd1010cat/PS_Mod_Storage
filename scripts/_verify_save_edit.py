import json
import re
from pathlib import Path

SAVE = Path.home() / "AppData/LocalLow/Questing Goose Studio/Probably Stolen" / "save_5.es3"
TARGETS = {400, 563, 564, 565, 566, 567, 568, 569, 570, 639, 640, 641}


def clean(t):
    return re.sub(r'\\(?![\\"/bfnrtu])', '', t)


def parse(t):
    t = clean(t)
    t = re.sub(r'(?<=[{,])(-?\d+(?:\.\d+)?)(?=\s*:)', r'"\1"', t)
    return json.loads(t, strict=False)


raw = SAVE.read_text(encoding="utf-8-sig")
data = parse(raw)
cash = data["playerStore"]["value"]["playerCash"]
print("save size:", len(raw), "cash:", cash)

marker = '"mainInvJSON":"'
start = raw.find(marker) + len(marker)
end = start
esc = False
while end < len(raw):
    ch = raw[end]
    if esc:
        esc = False
    elif ch == "\\":
        esc = True
    elif ch == '"':
        break
    end += 1
nested = json.loads('"' + clean(raw[start:end]) + '"')
inv = parse(nested)
items = inv.get("saveItems") or []
print("items:", len(items))
bad = [it.get("uuid") for it in items if isinstance(it, dict) and it.get("uuid") in TARGETS]
print("target uuids remaining:", bad)
for it in items:
    if isinstance(it, dict) and it.get("uuid") == 28:
        print("parent 28 childItems:", it.get("childItems"))
        print("parent 28 node list:", it.get("childItemInventoryNode"))
print("OK" if not bad else "FAIL")
