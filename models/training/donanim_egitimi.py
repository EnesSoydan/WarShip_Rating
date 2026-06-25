"""
WarShip Donanim (Equipment) Detection - YOLO26 Training
========================================================
3 class: ana_top, VLS, CIWS
Dataset: 4000 train / 1000 valid / 500 test (4K PNG, dengeli)
GPU: RTX 4060 8GB
"""

from ultralytics import YOLO
from pathlib import Path
import yaml


def train_model(
    data_yaml,
    model_size="yolo26s.pt",
    epochs=200,
    imgsz=640,
    batch_size=16,
    patience=50,
    name="donanim_model",
    device=0
):
    print("\n" + "="*80)
    print(f"Data: {data_yaml}")
    print(f"Model: {model_size}")
    print(f"Epochs: {epochs}")
    print(f"Batch size: {batch_size}")
    print(f"imgsz: {imgsz}")
    print(f"Patience: {patience}")
    print(f"Device: {device}")
    print("="*80)

    model = YOLO(model_size)
    print(f"{model_size} yuklendi\n")

    results = model.train(
        # Dataset
        data=data_yaml,

        # Training
        epochs=epochs,
        patience=patience,
        batch=batch_size,
        imgsz=imgsz,
        device=device,

        # Optimizer
        optimizer='AdamW',
        lr0=0.001,              # Dengeli dataset, daha agresif ogrenme
        lrf=0.01,
        momentum=0.937,
        weight_decay=0.0005,
        warmup_epochs=3,
        warmup_momentum=0.8,
        warmup_bias_lr=0.1,

        # Loss weights - 3 class dengeli, standart agirliklar
        box=7.5,
        cls=0.5,
        dfl=1.5,

        # Augmentation - sentetik render gorseller icin
        hsv_h=0.02,            # Kucuk hue shift (render gorseller tutarli)
        hsv_s=0.7,             # Doygunluk varyasyonu
        hsv_v=0.45,            # Parlaklik varyasyonu (farkli isik kosullari)
        degrees=5,             # Hafif rotasyon (donanim sabittir ama aci degisir)
        translate=0.1,         # Konum kaydirma
        scale=0.35,            # Boyut varyasyonu (obje %6-24 arasi)
        shear=0,
        perspective=0.0,
        flipud=0.0,            # Dikey flip yok (donanim oryantasyonu onemli)
        fliplr=0.5,            # Yatay flip (gemi sag-sol simetrik)
        mosaic=0.5,            # Mozaik (dengeli)
        mixup=0.1,             # Hafif mixup (generalizasyon)
        copy_paste=0.0,        # Class'lar dengeli, kopyalamaya gerek yok

        # Validation & Output
        val=True,
        plots=True,
        save=True,
        save_period=-1,
        name=name,
        exist_ok=False,

        # Performance - RTX 4060 8GB
        workers=4,
        cache='disk',           # 4K PNG'ler buyuk, disk cache guvenli
        amp=True,

        # Close mosaic - son 10 epoch saf egitim
        close_mosaic=10,

        resume=False,
    )

    print(f"\nSonuclar: {name}/")
    print(f"Best model: {name}/weights/best.pt")
    return results


def main():
    DATA_YAML = r"D:\WarShip_Rating\SavasGemisi_donanim_dataset\data.yaml"
    MODEL_SIZE = "yolo26s.pt"

    EPOCHS = 200
    IMGSZ = 640             # 4K->640 resize (8GB VRAM icin guvenli)
    BATCH_SIZE = 16         # RTX 4060 8GB + imgsz=640
    PATIENCE = 40
    DEVICE = '0'

    data_yaml_path = Path(DATA_YAML)
    if not data_yaml_path.exists():
        print(f"HATA: {DATA_YAML} bulunamadi!")
        return

    with open(data_yaml_path, 'r', encoding='utf-8') as f:
        data_config = yaml.safe_load(f)

    print("\nDataset Bilgileri:")
    print(f"  Path: {data_config.get('path')}")
    print(f"  Train: {data_config.get('train')}")
    print(f"  Valid: {data_config.get('val')}")
    print(f"  Classes: {data_config.get('names')}")
    print()

    train_model(
        data_yaml=str(data_yaml_path),
        model_size=MODEL_SIZE,
        epochs=EPOCHS,
        imgsz=IMGSZ,
        batch_size=BATCH_SIZE,
        patience=PATIENCE,
        device=DEVICE,
        name='donanim_model_v1'
    )


if __name__ == '__main__':
    main()
