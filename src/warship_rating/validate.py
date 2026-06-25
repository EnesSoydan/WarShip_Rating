"""Donanim modelini test bolunmesi uzerinde dogrular (mAP vb.)."""
from pathlib import Path

from ultralytics import YOLO

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / "models" / "training" / "runs" / "detect" / "donanim_model_v1" / "weights" / "best.pt"
DATA = ROOT / "datasets" / "raw" / "SavasGemisi_donanim_dataset" / "data.yaml"


# Donanim modelini test bolunmesi uzerinde dogrular; mAP gibi metrikleri Ultralytics hesaplar.
def main() -> None:
    model = YOLO(str(MODEL))
    model.val(data=str(DATA), split="test")


# Script dogrudan calistirilirsa validasyon islemini baslatir.
if __name__ == "__main__":
    main()
