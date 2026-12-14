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


def main():
    data = load(SAVE)
    hits = []

    def walk(node, path):
        if isinstance(node, dict):
            for k, v in node.items():
                walk(v, path + [str(k)])
        elif isinstance(node, list):
            for i, v in enumerate(node):
                walk(v, path + [f"[{i}]"])
        elif isinstance(node, str):
            if '"identifier":"watertower"' in node or 'identifier\\":\\"watertower' in node:
                hits.append((path[:], node))

    walk(data, [])
    print("string hits:", len(hits))
    for path, s in hits:
        print("  PATH:", "/".join(path), "len:", len(s))
        try:
            parsed = json.loads(fix_json_text(s.replace('\\"', '"')), strict=False)
            print("  parsed type:", type(parsed).__name__, "keys:", list(parsed.keys())[:10] if isinstance(parsed, dict) else "")
        except Exception as e:
            print("  nested parse fail:", e)

    # 打印 storeStation 全部 key
    ss = data["storeStation"]["value"]
    print("\nstoreStation keys:", list(ss.keys()))
    ps = data["playerStore"]["value"]
    print("\nplayerStore keys:", list(ps.keys()))


if __name__ == "__main__":
    main()
