# -*- coding: utf-8 -*-
"""
Gemi dataset'lerini hedef kapsama oranina gore kirpip birlestiren pipeline.

Adimlar:
  1) ship_400_centered_final'dan hedef kapsama orani (alan%) hesaplanir.
  2) SavasGemisi_gemi_dataset ~1000'e (sinif basina esit) indirilir ve gemiler
     hedef orani kaplayacak sekilde kirpilir  -> SavasGemisi_gemi_dataset_cropped
  3) 12.05_gemi_dataset ayni sekilde kirpilir -> 12.05_gemi_dataset_cropped
  4) ship_400_centered_final (oldugu gibi) + iki kirpilmis set birlestirilir,
     sinif-dengeli train/valid bolunmesiyle -> FINAL_gemi_dataset
"""
from __future__ import annotations
import math
import random
import shutil
from pathlib import Path
from collections import defaultdict, Counter
from PIL import Image

ROOT = Path(r"D:\WarShip_Rating")
RAW = ROOT / "datasets" / "raw"
PROC = ROOT / "datasets" / "processed"
NAMES = {0: "hücumBot", 1: "Fırkateyn", 2: "Muhrip", 3: "UcakGemisi"}
IMG_EXT = [".png", ".jpg", ".jpeg", ".bmp", ".webp"]


def dpath(name: str) -> Path:
    """Dataset adini yeni duzendeki konumuna cozer (once processed, sonra raw)."""
    if (PROC / name).is_dir():
        return PROC / name
    return RAW / name

PER_CLASS = 250          # SavasGemisi: sinif basina secilecek gorsel (4*250 = 1000)
VALID_RATIO = 0.15       # final dataset dogrulama orani
SEED = 42
random.seed(SEED)


# ----------------------------------------------------------------- yardimcilar
def split_pairs(ds: str):
    """Dataset icin (images_dir, labels_dir) ciftleri."""
    base = dpath(ds)
    pairs = []
    for sp in ["train", "valid", "test"]:
        if (base / sp / "images").is_dir():
            pairs.append((base / sp / "images", base / sp / "labels"))
        if (base / "images" / sp).is_dir():
            pairs.append((base / "images" / sp, base / "labels" / sp))
    if not pairs and (base / "images").is_dir():
        pairs.append((base / "images", base / "labels"))
    return pairs


def find_image(img_dir: Path, stem: str):
    for ext in IMG_EXT:
        p = img_dir / f"{stem}{ext}"
        if p.exists():
            return p
    return None


def read_objs(lbl: Path):
    objs = []
    for line in lbl.read_text().splitlines():
        s = line.split()
        if len(s) >= 5:
            objs.append((int(float(s[0])), float(s[1]), float(s[2]), float(s[3]), float(s[4])))
    return objs


def collect(ds: str):
    """Dataset'teki tum ornekleri (img_path, lbl_path, objs, main_cls) listeler."""
    items = []
    for img_dir, lbl_dir in split_pairs(ds):
        if not lbl_dir.is_dir():
            continue
        for lbl in lbl_dir.glob("*.txt"):
            img = find_image(img_dir, lbl.stem)
            if img is None:
                continue
            objs = read_objs(lbl)
            if not objs:
                continue
            # ana sinif = en buyuk nesnenin sinifi
            main = max(objs, key=lambda o: o[3] * o[4])[0]
            items.append((img, lbl, objs, main))
    return items


def target_coverage():
    """ship_400_centered_final ortalama bbox alan orani."""
    areas = []
    for _img, _lbl, objs, _c in collect("ship_400_centered_final"):
        for o in objs:
            areas.append(o[3] * o[4])
    p = sum(areas) / len(areas)
    return p, len(areas)


def crop_to_coverage(img_path: Path, objs, expansion: float, out_img: Path, out_lbl: Path):
    """Gemiyi hedef orani kaplayacak sekilde kirpar, etiketi yeniden hesaplar."""
    im = Image.open(img_path).convert("RGB")
    W, H = im.size
    # tum nesnelerin birlesim bbox'i (piksel)
    xs1, ys1, xs2, ys2 = [], [], [], []
    for _c, cx, cy, w, h in objs:
        xs1.append((cx - w / 2) * W); ys1.append((cy - h / 2) * H)
        xs2.append((cx + w / 2) * W); ys2.append((cy + h / 2) * H)
    ux1, uy1, ux2, uy2 = min(xs1), min(ys1), max(xs2), max(ys2)
    ubw, ubh = ux2 - ux1, uy2 - uy1
    ucx, ucy = (ux1 + ux2) / 2, (uy1 + uy2) / 2

    crop_w = min(W, ubw * expansion)
    crop_h = min(H, ubh * expansion)
    cx = min(max(ucx, crop_w / 2), W - crop_w / 2)
    cy = min(max(ucy, crop_h / 2), H - crop_h / 2)
    x1 = max(0, int(round(cx - crop_w / 2)));  y1 = max(0, int(round(cy - crop_h / 2)))
    x2 = min(W, int(round(cx + crop_w / 2)));  y2 = min(H, int(round(cy + crop_h / 2)))
    nW, nH = x2 - x1, y2 - y1
    if nW < 2 or nH < 2:
        return None

    crop = im.crop((x1, y1, x2, y2))
    crop.save(out_img, quality=95)

    lines = []
    for c, cx0, cy0, w0, h0 in objs:
        bx1 = max(cx0 * W - w0 * W / 2, x1); by1 = max(cy0 * H - h0 * H / 2, y1)
        bx2 = min(cx0 * W + w0 * W / 2, x2); by2 = min(cy0 * H + h0 * H / 2, y2)
        if bx2 - bx1 < 1 or by2 - by1 < 1:
            continue
        ncx = ((bx1 + bx2) / 2 - x1) / nW
        ncy = ((by1 + by2) / 2 - y1) / nH
        nw = (bx2 - bx1) / nW
        nh = (by2 - by1) / nH
        lines.append(f"{c} {ncx:.6f} {ncy:.6f} {nw:.6f} {nh:.6f}")
    if not lines:
        return None
    out_lbl.write_text("\n".join(lines) + "\n")
    # gerceklesen kapsama (ana nesne)
    return nw * nh if len(lines) == 1 else sum(float(l.split()[3]) * float(l.split()[4]) for l in lines) / len(lines)


def fresh_dir(path: Path):
    if path.exists():
        shutil.rmtree(path)
    (path / "images").mkdir(parents=True, exist_ok=True)
    (path / "labels").mkdir(parents=True, exist_ok=True)


def write_yaml(base: Path, splits: dict):
    lines = [f"path: {base}"]
    for k, v in splits.items():
        lines.append(f"{k}: {v}")
    lines += ["nc: 4", "names:"]
    for i in range(4):
        lines.append(f"  {i}: {NAMES[i]}")
    (base / "data.yaml").write_text("\n".join(lines) + "\n", encoding="utf-8")


# --------------------------------------------------------------------- pipeline
def build_cropped(ds: str, out_name: str, expansion: float, per_class: int | None):
    items = collect(ds)
    by_cls = defaultdict(list)
    for it in items:
        by_cls[it[3]].append(it)
    chosen = []
    for c in sorted(by_cls):
        lst = by_cls[c]
        random.shuffle(lst)
        chosen += lst[:per_class] if per_class else lst
    out = PROC / out_name
    fresh_dir(out)
    covs = []
    cls_count = Counter()
    tag = out_name.split("_")[0][:5]
    for i, (img, lbl, objs, main) in enumerate(chosen):
        stem = f"{tag}_{i:05d}"
        cov = crop_to_coverage(img, objs, expansion,
                               out / "images" / f"{stem}.jpg",
                               out / "labels" / f"{stem}.txt")
        if cov is not None:
            covs.append(cov)
            cls_count[main] += 1
    write_yaml(out, {"train": "./images", "val": "./images"})
    mean_cov = sum(covs) / len(covs) if covs else 0
    return out, len(covs), mean_cov, cls_count


def build_final(sources: list[Path]):
    """sources: kirpilmis flat dataset'ler + ship_400 (split'li)."""
    out = PROC / "FINAL_gemi_dataset"
    if out.exists():
        shutil.rmtree(out)
    for sp in ["train", "valid"]:
        (out / "images" / sp).mkdir(parents=True, exist_ok=True)
        (out / "labels" / sp).mkdir(parents=True, exist_ok=True)

    pool = []  # (img, lbl, main_cls, tag)
    # ship_400 oldugu gibi
    for img, lbl, objs, main in collect("ship_400_centered_final"):
        pool.append((img, lbl, main, "s400"))
    # kirpilmis flat set'ler
    for src in sources:
        tag = src.name.split("_")[0][:5]
        for lbl in (src / "labels").glob("*.txt"):
            img = find_image(src / "images", lbl.stem)
            if img:
                objs = read_objs(lbl)
                main = max(objs, key=lambda o: o[3] * o[4])[0] if objs else 0
                pool.append((img, lbl, main, tag))

    by_cls = defaultdict(list)
    for it in pool:
        by_cls[it[2]].append(it)

    counts = {"train": Counter(), "valid": Counter()}
    n = 0
    for c in sorted(by_cls):
        lst = by_cls[c]
        random.shuffle(lst)
        k = int(round(len(lst) * VALID_RATIO))
        for j, (img, lbl, main, tag) in enumerate(lst):
            sp = "valid" if j < k else "train"
            stem = f"{tag}_{c}_{j:05d}"
            shutil.copy2(img, out / "images" / sp / f"{stem}{img.suffix.lower()}")
            shutil.copy2(lbl, out / "labels" / sp / f"{stem}.txt")
            counts[sp][main] += 1
            n += 1
    write_yaml(out, {"train": "./images/train", "val": "./images/valid"})
    return out, n, counts


def main():
    p, nref = target_coverage()
    expansion = 1.0 / math.sqrt(p)
    print(f"[HEDEF] ship_400_centered_final ort. alan kapsama = {p*100:.2f}%  "
          f"(kenar ~{math.sqrt(p)*100:.1f}%) | referans nesne={nref}")
    print(f"[HEDEF] uniform bbox genisletme katsayisi = {expansion:.4f}x\n")

    out1, n1, c1, k1 = build_cropped("SavasGemisi_gemi_dataset",
                                     "SavasGemisi_gemi_dataset_cropped", expansion, PER_CLASS)
    print(f"[1] {out1.name}: {n1} gorsel | gerceklesen ort.kapsama={c1*100:.2f}% | "
          f"sinif={dict(sorted(k1.items()))}")

    out2, n2, c2, k2 = build_cropped("12.05_gemi_dataset",
                                     "12.05_gemi_dataset_cropped", expansion, None)
    print(f"[2] {out2.name}: {n2} gorsel | gerceklesen ort.kapsama={c2*100:.2f}% | "
          f"sinif={dict(sorted(k2.items()))}")

    outf, nf, cc = build_final([out1, out2])
    print(f"\n[FINAL] {outf.name}: toplam {nf} gorsel")
    print(f"        train sinif dagilimi = {dict(sorted(cc['train'].items()))}")
    print(f"        valid sinif dagilimi = {dict(sorted(cc['valid'].items()))}")
    print(f"        data.yaml -> {outf / 'data.yaml'}")


if __name__ == "__main__":
    main()
