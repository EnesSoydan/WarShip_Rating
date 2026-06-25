# -*- coding: utf-8 -*-
"""Kirpilmis dataset'lerden ornek gorselleri kutulariyla onizleme montaji."""
import random
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(r"D:\WarShip_Rating")
random.seed(7)
COLORS = {0: (255, 80, 40), 1: (40, 255, 80), 2: (240, 60, 255), 3: (40, 160, 255)}
CELL = 260
COLS = 4


def draw(img_path, lbl_path):
    im = Image.open(img_path).convert("RGB")
    W, H = im.size
    d = ImageDraw.Draw(im)
    for line in lbl_path.read_text().splitlines():
        s = line.split()
        if len(s) < 5:
            continue
        c = int(float(s[0])); cx, cy, w, h = map(float, s[1:5])
        x1 = (cx - w / 2) * W; y1 = (cy - h / 2) * H
        x2 = (cx + w / 2) * W; y2 = (cy + h / 2) * H
        d.rectangle([x1, y1, x2, y2], outline=COLORS.get(c, (255, 255, 0)),
                    width=max(2, W // 150))
    im.thumbnail((CELL - 8, CELL - 8))
    return im


rows = []
for ds in ["SavasGemisi_gemi_dataset_cropped", "12.05_gemi_dataset_cropped"]:
    lbls = list((ROOT / "datasets" / "processed" / ds / "labels").glob("*.txt"))
    random.shuffle(lbls)
    sample = lbls[:COLS]
    imgs = []
    for lbl in sample:
        img = ROOT / "datasets" / "processed" / ds / "images" / f"{lbl.stem}.jpg"
        if img.exists():
            imgs.append(draw(img, lbl))
    rows.append((ds, imgs))

montage = Image.new("RGB", (COLS * CELL, len(rows) * CELL), (25, 28, 35))
dd = ImageDraw.Draw(montage)
for r, (ds, imgs) in enumerate(rows):
    for c, im in enumerate(imgs):
        x = c * CELL + (CELL - im.width) // 2
        y = r * CELL + (CELL - im.height) // 2
        montage.paste(im, (x, y))
    dd.text((6, r * CELL + 4), ds, fill=(255, 255, 0))

out = ROOT / "rapor_assets" / "crop_preview.png"
montage.save(out)
print("kaydedildi:", out)
