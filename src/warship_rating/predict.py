"""Donanim modeli ile tek bir gorsel/klasor uzerinde hizli tahmin."""
from pathlib import Path

from ultralytics import YOLO

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / "models" / "equipment_model" / "weights" / "best.pt"


# Donanim YOLO modelini yukler ve verilen gorsel/klasor uzerinde hizli tahmin alir.
def main(source: str) -> None:
    model = YOLO(str(MODEL))
    model.predict(source=source, conf=0.2, save=True)


# Script komut satirindan calistirilirsa kaynak yolunu argumandan okuyup main() fonksiyonuna verir.
if __name__ == "__main__":
    import sys

    if len(sys.argv) < 2:
        raise SystemExit("Kullanim: python predict.py <gorsel_veya_klasor_yolu>")
    main(sys.argv[1])
