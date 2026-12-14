"""Remove the Water Tower machine (and its children) from a Probably Stolen save,
refund its total unit value into playerCash.

Surgical text edit inside the nested `mainInvJSON` string; all other bytes stay intact.

Usage:
  python scripts/remove_watertower_save.py            # dry run
  python scripts/remove_watertower_save.py --apply    # write changes (game must be closed)
"""
import argparse
import json
import re
import shutil
import subprocess
import time
from pathlib import Path

SAVE_DIR = Path.home() / "AppData/LocalLow/Questing Goose Studio/Probably Stolen"
SAVE = SAVE_DIR / "save_5.es3"
TARGET_ID = "watertower"


def clean_escapes(text):
    return re.sub(r'\\(?![\\"/bfnrtu])', '', text)


def parse_json_tolerant(text):
    t = clean_escapes(text)
    t = re.sub(r'(?<=[{,])(-?\d+(?:\.\d+)?)(?=\s*:)', r'"\1"', t)
    return json.loads(t, strict=False)


def find_span_of_json_string(raw, key):
    marker = '"' + key + '":"'
    i = raw.find(marker)
    if i < 0:
        raise SystemExit("key not found: " + key)
    start = i + len(marker)
    j = start
    escaped = False
    while j < len(raw):
        ch = raw[j]
        if escaped:
            escaped = False
        elif ch == "\\":
            escaped = True
        elif ch == '"':
            break
        j += 1
    return start, j, raw[start:j]


def item_spans(nested):
    """Return list of (uuid, start, end) for saveItems elements."""
    m = re.search(r'"saveItems"\s*:\s*\[', nested)
    if not m:
        raise SystemExit("saveItems not found")
    arr_start = m.end() - 1
    spans = []
    depth = 0
    in_str = False
    esc = False
    obj_start = None
    i = arr_start
    while i < len(nested):
        ch = nested[i]
        if in_str:
            if esc:
                esc = False
            elif ch == "\\":
                esc = True
            elif ch == '"':
                in_str = False
            i += 1
            continue
        if ch == '"':
            in_str = True
        elif ch == "[":
            depth += 1
        elif ch == "]":
            depth -= 1
            if depth == 0:
                break
        elif ch == "{":
            if depth == 1:
                obj_start = i
            depth += 1
        elif ch == "}":
            depth -= 1
            if depth == 1 and obj_start is not None:
                end = i + 1
                seg = nested[obj_start:end]
                um = re.search(r'"uuid"\s*:\s*(\d+)', seg)
                if um:
                    spans.append((int(um.group(1)), obj_start, end))
                obj_start = None
        i += 1
    return spans


def remove_items_from_nested(nested, targets):
    span_map = {u: (s, e) for (u, s, e) in item_spans(nested)}
    missing = [u for u in targets if u not in span_map]
    if missing:
        raise SystemExit(f"cannot locate item spans for uuids: {missing}")
    cuts = sorted((span_map[u][0], span_map[u][1]) for u in targets)
    pieces = []
    last = 0
    for s, e in cuts:
        # consume the separator: prefer trailing comma, else eat preceding comma
        j = e
        while j < len(nested) and nested[j] in " \t\r\n":
            j += 1
        if j < len(nested) and nested[j] == ",":
            e = j + 1
        else:
            k = s - 1
            while k >= 0 and nested[k] in " \t\r\n":
                k -= 1
            if k >= 0 and nested[k] == ",":
                s = k
        pieces.append(nested[last:s])
        last = e
    pieces.append(nested[last:])
    return "".join(pieces)


def rewrite_parent_children(nested, parent_uuid, removed):
    """Remove ids in `removed` from parent's childItems + matching childItemInventoryNode slots."""
    spans = {u: (s, e) for (u, s, e) in item_spans(nested)}
    if parent_uuid not in spans:
        print("  ! parent uuid", parent_uuid, "not found, skip")
        return nested
    s, e = spans[parent_uuid]
    seg = nested[s:e]

    cm = re.search(r'"childItems"\s*:\s*\[([^\]]*)\]', seg)
    nm = re.search(r'"childItemInventoryNode"\s*:\s*\[([^\]]*)\]', seg)
    if not cm:
        print("  ! parent", parent_uuid, "has no childItems, skip")
        return nested
    children = [int(x) for x in re.findall(r'-?\d+', cm.group(1))]
    nodes = [int(x) for x in re.findall(r'-?\d+', nm.group(1))] if nm else []
    keep_idx = [i for i, v in enumerate(children) if v not in removed]
    new_children = [children[i] for i in keep_idx]
    new_nodes = [nodes[i] for i in keep_idx] if len(nodes) == len(children) else nodes

    seg2 = seg[:cm.start(1)] + ",".join(str(v) for v in new_children) + seg[cm.end(1):]
    if nm and len(nodes) == len(children):
        nm2 = re.search(r'"childItemInventoryNode"\s*:\s*\[([^\]]*)\]', seg2)
        seg2 = seg2[:nm2.start(1)] + ",".join(str(v) for v in new_nodes) + seg2[nm2.end(1):]
    return nested[:s] + seg2 + nested[e:]


def apply(dry_run=True):
    raw = SAVE.read_text(encoding="utf-8-sig")
    ps_start, ps_end, payload = find_span_of_json_string(raw, "mainInvJSON")
    nested = json.loads('"' + clean_escapes(payload) + '"')

    inv = parse_json_tolerant(nested)
    items = inv.get("saveItems") or []
    by_uuid = {it.get("uuid"): it for it in items if isinstance(it, dict)}

    roots = [it for it in items if isinstance(it, dict) and it.get("identifier") == TARGET_ID]
    if not roots:
        raise SystemExit("watertower item not found")
    targets = set()

    def add_tree(u):
        if u in targets:
            return
        targets.add(u)
        it = by_uuid.get(u)
        if not it:
            return
        for cu in it.get("childItems") or []:
            add_tree(cu)

    for r in roots:
        add_tree(r.get("uuid"))

    parent_fixes = []
    for it in items:
        if not isinstance(it, dict):
            continue
        kids = it.get("childItems") or []
        drop = [u for u in kids if u in targets]
        if drop and it.get("uuid") not in targets:
            parent_fixes.append((it.get("uuid"), it.get("identifier"), drop))

    refund = 0
    detail = []
    for u in sorted(targets):
        it = by_uuid.get(u)
        if not it:
            continue
        val = int(it.get("unitValue") or 0) * int(it.get("unitCount") or 1)
        refund += val
        detail.append((u, it.get("identifier"), it.get("unitValue"), it.get("unitCount"), val))

    outer = parse_json_tolerant(raw)
    old_cash = int(outer["playerStore"]["value"]["playerCash"])
    new_cash = old_cash + refund
    cwp = outer["playerStore"]["value"].get("contentWindowPositions") or {}
    cwp_hits = [k for k in cwp.keys() if str(k) in {str(u) for u in targets}]

    print("save:", SAVE)
    print("outer size:", len(raw), "nested size:", len(nested))
    print("root uuid(s):", [r.get("uuid") for r in roots])
    print("items to remove:", len(detail))
    for u, ident, uv, uc, val in detail:
        print(f"  - uuid {u:<5} {ident:<28} unitValue={uv} x{uc} = {val}")
    print("parent fixes:", parent_fixes if parent_fixes else "none")
    print("contentWindowPositions refs:", cwp_hits if cwp_hits else "none")
    print(f"refund = {refund}  cash: {old_cash} -> {new_cash}")

    if dry_run:
        print("\n(dry run, nothing written)")
        return

    out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq Probably Stolen.exe", "/FO", "CSV", "/NH"],
                         capture_output=True, text=True, encoding="mbcs", errors="ignore").stdout
    if "Probably Stolen.exe" in out:
        raise SystemExit("game is running; close it first")

    stamp = time.strftime("%Y%m%d-%H%M%S")
    backup = SAVE.with_name(SAVE.stem + "_before_watertower_removal_" + stamp + ".es3")
    shutil.copy2(SAVE, backup)
    print("backup:", backup)

    # 1) remove target items
    nested = remove_items_from_nested(nested, targets)
    # 2) fix parent childItems / node slots
    for puuid, pident, drop in parent_fixes:
        nested = rewrite_parent_children(nested, puuid, set(drop))
    # 3) sanity
    new_inv = parse_json_tolerant(nested)
    remain = [it.get("uuid") for it in (new_inv.get("saveItems") or [])
              if isinstance(it, dict) and it.get("uuid") in targets]
    if remain:
        raise SystemExit(f"removal incomplete: {remain}")

    escaped_new = json.dumps(nested, ensure_ascii=False)[1:-1]
    new_raw = raw[:ps_start] + escaped_new + raw[ps_end:]
    new_raw = re.sub(r'("playerCash"\s*:\s*)(-?\d+)', lambda m: m.group(1) + str(new_cash), new_raw, count=1)

    # contentWindowPositions key cleanup (dictionary is right inside playerStore value)
    for k in cwp_hits:
        # ES3 may write bare integer keys in dictionaries
        for pat in (r'"' + re.escape(str(k)) + r'"\s*:\s*\{[^{}]*\}\s*,?', re.escape(str(k)) + r'\s*:\s*\{[^{}]*\}\s*,?'):
            new_raw = re.sub(pat, "", new_raw, count=1)

    parsed = parse_json_tolerant(new_raw)
    assert int(parsed["playerStore"]["value"]["playerCash"]) == new_cash
    rem = [it.get("uuid") for it in (parse_json_tolerant(json.loads('"' + clean_escapes(
        find_span_of_json_string(new_raw, "mainInvJSON")[2]) + '"')).get("saveItems") or [])
        if isinstance(it, dict) and it.get("uuid") in targets]
    if rem:
        raise SystemExit(f"post-write check failed: {rem}")

    SAVE.write_text(new_raw, encoding="utf-8")
    print("written:", SAVE, "size:", len(new_raw))
    print("done. refund", refund, "=> cash", new_cash)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--apply", action="store_true")
    args = ap.parse_args()
    apply(dry_run=not args.apply)
