"""Generate Steam Workshop cover images (1024x512) through the local ComfyUI API.

Usage:
  python scripts/comfyui_cover.py --prompt "..." --out dist/workshop/preview.png [--seed 123]
"""
import argparse
import json
import time
import urllib.request
import urllib.parse
from pathlib import Path

from PIL import Image

BASE = "http://127.0.0.1:8188"
MODEL = "Juggernaut-XL_v9_RunDiffusionPhoto_v2.safetensors"
DEFAULT_NEGATIVE = ("text, watermark, logo, signature, lowres, blurry, bad anatomy, "
                    "deformed, cartoon, anime, frame")


def post(path, payload):
    req = urllib.request.Request(BASE + path, data=json.dumps(payload).encode(),
                                 headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=120) as r:
        return json.load(r)


def get(path):
    with urllib.request.urlopen(BASE + path, timeout=60) as r:
        return json.load(r)


def workflow(prompt, negative, seed, gen_w, gen_h, steps, cfg, sampler, scheduler):
    return {
        "1": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": MODEL}},
        "2": {"class_type": "CLIPTextEncode", "inputs": {"text": prompt, "clip": ["1", 1]}},
        "3": {"class_type": "CLIPTextEncode", "inputs": {"text": negative, "clip": ["1", 1]}},
        "4": {"class_type": "EmptyLatentImage", "inputs": {"width": gen_w, "height": gen_h, "batch_size": 1}},
        "5": {"class_type": "KSampler", "inputs": {
            "seed": seed, "steps": steps, "cfg": cfg,
            "sampler_name": sampler, "scheduler": scheduler, "denoise": 1.0,
            "model": ["1", 0], "positive": ["2", 0], "negative": ["3", 0], "latent_image": ["4", 0]}},
        "6": {"class_type": "VAEDecode", "inputs": {"samples": ["5", 0], "vae": ["1", 2]}},
        "7": {"class_type": "SaveImage", "inputs": {"filename_prefix": "workshop_cover", "images": ["6", 0]}},
    }


def generate(prompt, negative, seed, out_path, gen_w=1536, gen_h=768, steps=28, cfg=6.0,
             sampler="dpmpp_2m", scheduler="karras"):
    wf = workflow(prompt, negative, seed, gen_w, gen_h, steps, cfg, sampler, scheduler)
    print("submit:", flush=True)
    res = post("/prompt", {"prompt": wf, "client_id": "dsh-cover-gen"})
    pid = res.get("prompt_id")
    if not pid:
        raise SystemExit("no prompt_id: %s" % res)
    deadline = time.time() + 600
    hist = None
    while time.time() < deadline:
        time.sleep(4)
        h = get("/history/%s" % pid)
        if pid in h:
            hist = h[pid]
            break
    if not hist:
        raise SystemExit("timeout")
    print("status:", hist.get("status", {}).get("status_str"), flush=True)
    tmp = None
    for node in hist.get("outputs", {}).values():
        for img in node.get("images", []):
            qs = urllib.parse.urlencode({"filename": img["filename"],
                                         "subfolder": img.get("subfolder", ""),
                                         "type": img.get("type", "output")})
            with urllib.request.urlopen(BASE + "/view?" + qs, timeout=120) as r:
                data = r.read()
            tmp = Path(str(out_path) + ".raw.png")
            tmp.parent.mkdir(parents=True, exist_ok=True)
            tmp.write_bytes(data)
    if not tmp:
        raise SystemExit("no image output")
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    im = Image.open(tmp).convert("RGB")
    # 1536x768 (2:1) -> 1024x512
    im = im.resize((1024, 512), Image.LANCZOS)
    im.save(out_path, "PNG")
    tmp.unlink(missing_ok=True)
    print("saved:", out_path, out_path.stat().st_size, "bytes", flush=True)
    return out_path


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--prompt", required=True)
    ap.add_argument("--negative", default=DEFAULT_NEGATIVE)
    ap.add_argument("--out", required=True)
    ap.add_argument("--seed", type=int, default=-1)
    ap.add_argument("--steps", type=int, default=28)
    ap.add_argument("--cfg", type=float, default=6.0)
    args = ap.parse_args()
    seed = args.seed if args.seed >= 0 else int(time.time()) % 2147483647
    generate(args.prompt, args.negative, seed, args.out, steps=args.steps, cfg=args.cfg)


if __name__ == "__main__":
    main()
