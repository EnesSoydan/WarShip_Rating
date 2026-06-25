from ultralytics import YOLO
from pathlib import Path
import yaml

def train_model(
    data_yaml,
    model_size = "yolo26s.pt",
    epochs = 200,
    imgsz = 640,
    batch_size = 16,
    patience = 50,
    name = "ship_model",
    device = 0
):
    print("\n" + "="*80)
    print("Data: {data_yaml}")
    print("Model: {model_size}")
    print("Epochs: {epochs}")
    print("Batch size: {batch_size}")
    print("Patience: {patience}")
    print("Device: {device}")

    print("📦 Model yükleniyor...")
    model = YOLO(model_size)
    print(f"✅ {model_size} yüklendi!\n")

    print("🎯 Eğitim başlıyor...")

    results = model.train(
       data = data_yaml,

       epochs = epochs,
       patience = patience,
       batch = batch_size,
       imgsz = 640,
       device = device,

       optimizer = "AdamW",
       lr0 = 0.0005,
       lrf = 0.01,
       momentum = 0.937,
       weight_decay = 0.0005,
       warmup_epochs=3,
       warmup_momentum=0.8,
       warmup_bias_lr=0.1, 

       box=7.5,
       cls=0.5,
       dfl=1.5,

       hsv_h=0.1,           # 0.015->0.1: mavi->yeşil su renk farkını kapsasın
       hsv_s=0.8,           # 0.7->0.8: doygunluk varyasyonu artır
       hsv_v=0.5,           # 0.4->0.5: karanlık koşulları kapsasın
       degrees=15,          # Hafif rotasyon (gemiler farklı açılarda)
       translate=0.1,
       scale=0.4,           # 0.3->0.4: farklı uzaklıklar
       shear=0,
       perspective=0.0,
       flipud=0.3,          # 0->0.3: dikey flip (kuş bakışı görseller)
       fliplr=0.5,
       mosaic=0.7,          # 0.5->0.7: daha çok mozaik (çeşitlilik)
       mixup=0.15,          # 0->0.15: farklı arka planları karıştır
       copy_paste=0.15,     # 0.1->0.15: az olan class'ları kopyala

       val=True,
       plots=True,
       save=True,
       save_period=-1,

       name=name,
       exist_ok=False,

       workers=4,
       cache='ram',          # 64GB RAM yeterli
       amp=True,

       close_mosaic=10,

       resume=False,
    )

def main():
    DATA_YAML = r"D:\WarShip_Rating\SavasGemisi_gemi_dataset\data.yaml"

    MODEL_SIZE = r"D:\WarShip_Rating\training\runs\detect\ship_model_v2_augmented\weights\best.pt"

    EPOCHS = 200
    IMGSZ = 640
    BATCH_SIZE = 16
    PATIENCE = 40
    DEVICE = '0'

    data_yaml_path = Path(DATA_YAML)
    if not data_yaml_path.exists():
        print(f"❌ HATA: {DATA_YAML} bulunamadı!")
        return
    
    with open(data_yaml_path, 'r', encoding='utf-8') as f:
        data_config = yaml.safe_load(f)
    
    print("\n📋 Dataset Bilgileri:")
    print(f"   Path: {data_config.get('path')}")
    print(f"   Train: {data_config.get('train')}")
    print(f"   Valid: {data_config.get('val')}")
    print(f"   Classes: {data_config.get('names')}")
    print()

    train_model(
        data_yaml=str(data_yaml_path),
        model_size=MODEL_SIZE,
        epochs=EPOCHS,
        imgsz= IMGSZ,
        batch_size=BATCH_SIZE,
        patience=PATIENCE,
        device=DEVICE,
        name='ship_model_v2_augmented'
    )

if __name__ == '__main__':
    main()