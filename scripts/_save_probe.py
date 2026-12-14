import json
import re
from pathlib import Path

SAVE = Path.home() / "AppData/LocalLow/Questing Goose Studio/Probably Stolen" / "save_5.es3"


def load(path):
    text = path.read_text(encoding="utf-8-sig")
    text = re.sub(r'\\(?![\\"/bfnrtu])', '', text)
    text = re.sub(r'(?<=[{,])(-?\d+(?:\.\d+)?)(?=\s*:)', r'"\1"', text)
    return json.loads(text, strict=False)


def main():
    data = load(SAVE)
    print("roots:", list(data.keys()))
    for k, v in data.items():
        if isinstance(v, dict) and "value" in v and isinstance(v["value"], dict):
            print(k, "| type:", v.get("__type"), "| value keys:", list(v["value"].keys())[:25])

    found = []

    def walk(node, path):
        if isinstance(node, dict):
            if node.get("identifier") == "watertower":
                found.append((path[:], node))
                return True
            for kk, vv in node.items():
                if walk(vv, path + [str(kk)]):
                    return True
        elif isinstance(node, list):
            for i, vv in enumerate(node):
                if walk(vv, path + [f"[{i}]"]):
                    return True
        return False

    walk(data, [])
    if not found:
        print("watertower item NOT found")
        return
    path, node = found[0]
    print("\nFOUND watertower at:", "/".join(path))
    print("unitValue:", node.get("unitValue"), "uniqueId:", node.get("uniqueId"))
    print("childItems:", node.get("childItems"))
    print("childItemInventoryNode:", node.get("childItemInventoryNode"))
    keys = node.get("_keys") or []
    vals = node.get("_values") or []
    for k_, v_ in zip(keys, vals):
        if any(t in str(k_) for t in ("BOUGHT", "OWNED", "VALUE")):
            print("TAG", k_, "=>", json.dumps(v_, ensure_ascii=False)[:400])


if __name__ == "__main__":
    main()
