"""Poly Haven CC0 downloader for Dark Road (lead-owned, agents: use, don't edit).

usage:
  python -I tools/polyhaven.py texture <asset_id> <out_dir> [1k|2k|4k]
  python -I tools/polyhaven.py model   <asset_id> <out_dir> [1k|2k]
  python -I tools/polyhaven.py info    <asset_id>

texture -> <out>/<id>_diff.jpg, <id>_nor_gl.jpg, <id>_mask.png (HDRP MaskMap: R=metal G=AO B=1 A=smoothness),
           and <id>_alpha.png / diffuse-with-alpha png when the asset has an Alpha map (foliage).
model   -> <out>/<id>.fbx + its textures (as referenced by the fbx), plus an HDRP mask png made from any *_arm_* texture.
Prints the written files. Files are only images/fbx (data). Out dir must be inside the project Assets/Art/...
"""
import json, os, sys, urllib.request

API = "https://api.polyhaven.com"
UA = {"User-Agent": "DarkRoadAssetFetcher/1.0"}


def get(url):
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=120) as r:
        return r.read()


def save(url, path):
    if os.path.exists(path) and os.path.getsize(path) > 0:
        return path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = get(url)
    with open(path, "wb") as f:
        f.write(data)
    return path


def make_mask(arm_path, out_path):
    from PIL import Image
    arm = Image.open(arm_path).convert("RGB")
    ao, rough, metal = arm.split()
    smooth = rough.point(lambda v: 255 - v)
    detail = Image.new("L", arm.size, 255)
    Image.merge("RGBA", (metal, ao, detail, smooth)).save(out_path)
    return out_path


def merge_alpha(diff_path, alpha_path, out_path):
    from PIL import Image
    d = Image.open(diff_path).convert("RGB")
    a = Image.open(alpha_path).convert("L").resize(d.size)
    d.putalpha(a)
    d.save(out_path)
    return out_path


def files(asset):
    return json.loads(get(f"{API}/files/{asset}"))


def pick(entry, res, fmt_pref=("jpg", "png")):
    if res not in entry:
        res = sorted(entry.keys(), key=lambda r: int(r[:-1]))[0]
    for fmt in fmt_pref:
        if fmt in entry[res]:
            return entry[res][fmt]["url"], fmt
    return None, None


def texture(asset, out, res="2k"):
    f = files(asset)
    written = []
    m = {"Diffuse": "diff", "nor_gl": "nor_gl", "arm": "arm", "Alpha": "alpha"}
    paths = {}
    for key, short in m.items():
        if key in f:
            url, fmt = pick(f[key], res, ("png", "jpg") if key == "Alpha" else ("jpg", "png"))
            if url:
                p = os.path.join(out, f"{asset}_{short}.{fmt}")
                paths[short] = save(url, p)
                written.append(p)
    if "arm" in paths:
        written.append(make_mask(paths["arm"], os.path.join(out, f"{asset}_mask.png")))
        os.remove(paths["arm"]); written.remove(paths["arm"])
    if "alpha" in paths and "diff" in paths:
        written.append(merge_alpha(paths["diff"], paths["alpha"], os.path.join(out, f"{asset}_diff_alpha.png")))
    print("\n".join(written))


def model(asset, out, res="1k"):
    f = files(asset)
    if "fbx" not in f:
        print("NO FBX for", asset, "formats:", list(f.keys())); return
    entry = f["fbx"]
    if res not in entry:
        res = sorted(entry.keys(), key=lambda r: int(r[:-1]))[0]
    e = entry[res]["fbx"]
    written = [save(e["url"], os.path.join(out, f"{asset}.fbx"))]
    for rel, inc in e.get("include", {}).items():
        p = os.path.join(out, rel.replace("/", os.sep))
        written.append(save(inc["url"], p))
    for p in list(written):
        if "_arm_" in os.path.basename(p):
            mp = p.replace("_arm_", "_mask_").rsplit(".", 1)[0] + ".png"
            written.append(make_mask(p, mp))
    diffs = [p for p in written if "_diff_" in os.path.basename(p)]
    alphas = [p for p in written if "_alpha_" in os.path.basename(p)]
    for d in diffs:
        stem = os.path.basename(d).split("_diff_")[0]
        for a in alphas:
            if os.path.basename(a).split("_alpha_")[0] == stem:
                written.append(merge_alpha(d, a, d.rsplit(".", 1)[0] + "_withalpha.png"))
    print("\n".join(written))


def info(asset):
    a = json.loads(get(f"{API}/info/{asset}"))
    print(json.dumps({k: a.get(k) for k in ("name", "categories", "tags", "polycount", "dimensions")}, indent=1))
    print("formats:", list(files(asset).keys()))


if __name__ == "__main__":
    cmd = sys.argv[1]
    if cmd == "texture": texture(sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else "2k")
    elif cmd == "model": model(sys.argv[2], sys.argv[3], sys.argv[4] if len(sys.argv) > 4 else "1k")
    elif cmd == "info": info(sys.argv[2])
