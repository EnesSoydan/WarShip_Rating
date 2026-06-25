# -*- coding: utf-8 -*-
"""Dataset analizi: sinif dagilimi, kapsama orani, resim basina nesne."""
from pathlib import Path
from collections import Counter, defaultdict

ROOT = Path(r"D:\WarShip_Rating")
RAW = ROOT / "datasets" / "raw"
PROC = ROOT / "datasets" / "processed"
NAMES = {0: "HucumBot", 1: "Firkateyn", 2: "Muhrip", 3: "UcakGemisi"}
IMG_EXT = {".png", ".jpg", ".jpeg", ".bmp", ".webp"}


def dpath(name):
    return PROC / name if (PROC / name).is_dir() else RAW / name


def label_dirs(ds):
    """(images_dir, labels_dir) ciftlerini dondurur."""
    base = dpath(ds)
    pairs = []
    # split'li yapi: train/valid/test -> images/labels
    for split in ["train", "valid", "test"]:
        if (base / split / "images").is_dir():
            pairs.append((base / split / "images", base / split / "labels"))
    # images/{train,valid} yapisi
    for split in ["train", "valid", "test"]:
        if (base / "images" / split).is_dir():
            pairs.append((base / "images" / split, base / "labels" / split))
    # flat: images/ labels/
    if not pairs and (base / "images").is_dir() and (base / "labels").is_dir():
        pairs.append((base / "images", base / "labels"))
    return pairs


def iter_labels(ds):
    for img_dir, lbl_dir in label_dirs(ds):
        if not lbl_dir.is_dir():
            continue
        for lf in lbl_dir.glob("*.txt"):
            yield lf


def analyze(ds):
    cls_obj = Counter()          # sinif basina nesne (etiket) sayisi
    cls_img = Counter()          # sinif basina goruntu sayisi (o sinifi iceren)
    obj_per_img = Counter()      # resimdeki nesne sayisi dagilimi
    areas = defaultdict(list)    # sinif -> bbox alan orani listesi
    n_files = 0
    for lf in iter_labels(ds):
        n_files += 1
        rows = [r.split() for r in lf.read_text().splitlines() if r.strip()]
        obj_per_img[len(rows)] += 1
        present = set()
        for r in rows:
            c = int(float(r[0])); w = float(r[3]); h = float(r[4])
            cls_obj[c] += 1
            areas[c].append(w * h)
            present.add(c)
        for c in present:
            cls_img[c] += 1
    return cls_obj, cls_img, obj_per_img, areas, n_files


def show(ds):
    cls_obj, cls_img, opi, areas, n = analyze(ds)
    print(f"\n##### {ds}  (toplam label dosyasi: {n}) #####")
    print(" sinif        | nesne | goruntu | ort.alan% | ort.kenar%(sqrt)")
    all_a = []
    for c in sorted(NAMES):
        a = areas.get(c, [])
        all_a += a
        ma = sum(a)/len(a) if a else 0
        import math
        print(f" {NAMES[c]:<12} | {cls_obj.get(c,0):5d} | {cls_img.get(c,0):7d} | {ma*100:8.2f} | {math.sqrt(ma)*100:8.2f}")
    if all_a:
        import math
        mean_area = sum(all_a)/len(all_a)
        print(f" TOPLAM nesne={sum(cls_obj.values())}  ORT.alan%={mean_area*100:.2f}  ORT.kenar%(sqrt)={math.sqrt(mean_area)*100:.2f}")
    # resim basina nesne dagilimi (ilk birkac)
    dist = ", ".join(f"{k}nesne:{v}" for k, v in sorted(opi.items())[:6])
    print(" resim basina nesne ->", dist)


for ds in ["SavasGemisi_gemi_dataset", "ship_400_centered_final", "12.05_gemi_dataset"]:
    show(ds)
