import json
import re
from pathlib import Path

SAVE = Path.home() / "AppData/LocalLow/Questing Goose Studio/Probably Stolen" / "save_5.es3"


def fix_json_text(text):
    text = re.sub(r'\\(?![\\"/bfnrtu])', '', text)
    text = re.sub(r'(?<=[{,])(-?\d+(?:\.\d+)?)(?=\s*:)', r'"\1"', text)
    return text


def load(path):
    return json.loads(fix_json_text(path.read_text(encoding="utf-8-sig")), strict=False)


data = load(SAVE)
inv = json.loads(fix_json_text(data["playerStore"]["value"]["mainInvJSON"]), strict=False)
print("mainInvJSON keys:", list(inv.keys()))
for k, v in inv.items():
    print(" ", k, type(v).__name__, len(v) if hasattr(v, "__len__") else "")

items = inv.get("saveItems") or []
print("\nsaveItems count:", len(items))
by_uuid = {it.get("uuid"): it for it in items if isinstance(it, dict)}
print("uuid map size:", len(by_uuid))

targets = [it for it in items if isinstance(it, dict) and it.get("identifier") == "watertower"]
print("watertower items:", len(targets))
for node in targets:
    print("\n=== watertower item ===")
    print("uuid:", node.get("uuid"), "unitValue:", node.get("unitValue"), "unitCount:", node.get("unitCount"))
    print("childItems:", node.get("childItems"))
    print("childItemInventoryNode:", node.get("childItemInventoryNode"))
    keys = node.get("_keys") or []
    vals = node.get("_values") or []
    for k_, v_ in zip(keys, vals):
        if any(t in str(k_) for t in ("BOUGHT", "OWNED", "VALUE", "PRICE")):
            print("TAG", k_, "=>", json.dumps(v_, ensure_ascii=False)[:400])
    # 递归子物品
    def walk_children(uuid, depth=0):
        child = by_uuid.get(uuid)
        if not child or depth > 4:
            return
        print("  " * (depth + 1) + "- child uuid", uuid, child.get("identifier"), "unitValue", child.get("unitValue"))
        for cu in child.get("childItems") or []:
            walk_children(cu, depth + 1)
    for cu in node.get("childItems") or []:
        walk_children(cu)

# 找节点/placement 里对 uuid 的引用
print("\n=== references to uuid in top-level inventories ===")
target_uuids = set()
for node in targets:
    target_uuids.add(node.get("uuid"))
    def add_children(u):
        child = by_uuid.get(u)
        if not child: return
        target_uuids.add(u)
        for cu in child.get("childItems") or []:
            add_children(cu)
    for cu in node.get("childItems") or []:
        add_children(cu)
print("target uuids:", sorted(x for x in target_uuids if x is not None))

# 打印 inv 顶层结构里可能的节点容器
for k, v in inv.items():
    if k == "saveItems":
        continue
    print("top key", k, "->", str(v)[:300])
