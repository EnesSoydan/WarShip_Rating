from __future__ import annotations

import argparse
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

import cv2
import numpy as np
from ultralytics import YOLO


ROOT = Path(__file__).resolve().parents[2]
DEFAULT_SHIP_MODEL = ROOT / "models" / "training" / "runs" / "detect" / "ship_model_v2_augmented2" / "weights" / "best.pt"
DEFAULT_EQUIPMENT_MODEL = ROOT / "models" / "training" / "runs" / "detect" / "donanim_model_v1"
DEFAULT_OUTPUT_DIR = ROOT / "outputs" / "two_stage_sahi"


# SAHI scriptinin tek bir tahmin kutusunu, guven skorunu ve sinif bilgisini tasiyan veri modeli.
@dataclass(frozen=True)
class Detection:
    xyxy: tuple[float, float, float, float]
    conf: float
    cls: int
    label: str


# Model yolu klasor olarak verilirse weights/best.pt dosyasina indirger, goreli yolu proje kokune baglar.
def resolve_model_path(path: str | Path) -> Path:
    model_path = Path(path)
    if not model_path.is_absolute():
        model_path = ROOT / model_path
    if model_path.is_dir():
        candidate = model_path / "weights" / "best.pt"
        if candidate.exists():
            return candidate
    return model_path


# Kutu koordinatlarini gorsel sinirlari disina tasmayacak sekilde kirpar.
def clip_box(box: Iterable[float], width: int, height: int) -> tuple[float, float, float, float]:
    x1, y1, x2, y2 = box
    return (
        max(0.0, min(float(x1), float(width - 1))),
        max(0.0, min(float(y1), float(height - 1))),
        max(0.0, min(float(x2), float(width - 1))),
        max(0.0, min(float(y2), float(height - 1))),
    )


# Gemi kutusunu belirli oranda genisletir; donanim aramasi bu ROI icinde yapilir.
def expand_box(
    box: Iterable[float],
    image_width: int,
    image_height: int,
    ratio: float,
) -> tuple[int, int, int, int]:
    x1, y1, x2, y2 = box
    pad_x = (x2 - x1) * ratio
    pad_y = (y2 - y1) * ratio
    cx1, cy1, cx2, cy2 = clip_box(
        (x1 - pad_x, y1 - pad_y, x2 + pad_x, y2 + pad_y),
        image_width,
        image_height,
    )
    return int(cx1), int(cy1), int(np.ceil(cx2)), int(np.ceil(cy2))


# Ultralytics names yapisindan sinif id'sine karsilik gelen etiketi bulur.
def get_class_label(names, class_id: int) -> str:
    if isinstance(names, dict):
        return str(names.get(class_id, class_id))
    if isinstance(names, (list, tuple)) and 0 <= class_id < len(names):
        return str(names[class_id])
    return str(class_id)


# YOLO Result nesnesindeki kutulari uygulamanin Detection listesine cevirir.
def detections_from_result(result, names) -> list[Detection]:
    detections: list[Detection] = []
    if result.boxes is None:
        return detections

    for box, conf, cls in zip(result.boxes.xyxy, result.boxes.conf, result.boxes.cls):
        class_id = int(cls.item())
        xyxy = tuple(float(v) for v in box.tolist())
        detections.append(
            Detection(
                xyxy=xyxy,
                conf=float(conf.item()),
                cls=class_id,
                label=get_class_label(names, class_id),
            )
        )
    return detections


# OpenCV gorselinin uzerine tek bir tahmin kutusu ve etiket metni cizer.
def draw_box(
    image: np.ndarray,
    detection: Detection,
    color: tuple[int, int, int],
    thickness: int = 2,
) -> None:
    x1, y1, x2, y2 = [int(round(v)) for v in detection.xyxy]
    cv2.rectangle(image, (x1, y1), (x2, y2), color, thickness)
    text = f"{detection.label} {detection.conf:.2f}"
    (text_w, text_h), baseline = cv2.getTextSize(text, cv2.FONT_HERSHEY_SIMPLEX, 0.55, 2)
    label_y1 = max(0, y1 - text_h - baseline - 4)
    cv2.rectangle(image, (x1, label_y1), (x1 + text_w + 4, label_y1 + text_h + baseline + 4), color, -1)
    cv2.putText(image, text, (x1 + 2, label_y1 + text_h + 2), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (255, 255, 255), 2)


# Sinif adini karsilastirma ve esik sozluklerinde kullanilacak sade anahtara cevirir.
def normalize_label(label: str) -> str:
    return label.lower().replace(" ", "").replace("-", "_")


# Bir tahmin kutusunun piksel alanini hesaplar.
def detection_area(detection: Detection) -> float:
    x1, y1, x2, y2 = detection.xyxy
    return max(0.0, x2 - x1) * max(0.0, y2 - y1)


# Iki tahmin kutusunun kesisim alanini hesaplar.
def intersection_area(a: Detection, b: Detection) -> float:
    ax1, ay1, ax2, ay2 = a.xyxy
    bx1, by1, bx2, by2 = b.xyxy
    return max(0.0, min(ax2, bx2) - max(ax1, bx1)) * max(0.0, min(ay2, by2) - max(ay1, by1))


# Iki kutu arasindaki kesisimi kucuk kutunun alanina oranlar.
def overlap_over_smaller(a: Detection, b: Detection) -> float:
    smaller_area = min(detection_area(a), detection_area(b))
    if smaller_area <= 0:
        return 0.0
    return intersection_area(a, b) / smaller_area


# Donanim sinifina gore son guven esigini kontrol eder.
def passes_class_confidence(
    detection: Detection,
    ana_top_conf: float,
    vls_conf: float,
    ciws_conf: float,
) -> bool:
    label = normalize_label(detection.label)
    thresholds = {
        0: ana_top_conf,
        1: vls_conf,
        2: ciws_conf,
        "ana_top": ana_top_conf,
        "anatop": ana_top_conf,
        "vls": vls_conf,
        "ciws": ciws_conf,
    }
    threshold = thresholds.get(detection.cls, thresholds.get(label, 0.0))
    return detection.conf >= threshold


# Farkli siniflardan cok fazla ust uste binen kutularda daha dusuk guvenli olani eler.
def filter_cross_class_overlaps(detections: list[Detection], overlap_threshold: float) -> list[Detection]:
    kept: list[Detection] = []
    for detection in sorted(detections, key=lambda item: item.conf, reverse=True):
        should_drop = False
        for existing in kept:
            if detection.cls == existing.cls:
                continue
            if overlap_over_smaller(detection, existing) >= overlap_threshold:
                should_drop = True
                break
        if not should_drop:
            kept.append(detection)
    return kept


# SAHI'nin Ultralytics model sarmalayicisini kurar; donanim modeli burada yuklenir.
def build_sahi_detection_model(equipment_model_path: Path, confidence: float, imgsz: int, device: str):
    try:
        from sahi import AutoDetectionModel
    except ImportError as exc:
        raise RuntimeError(
            "SAHI is not installed. Install it with: python -m pip install sahi"
        ) from exc

    return AutoDetectionModel.from_pretrained(
        model_type="ultralytics",
        model_path=str(equipment_model_path),
        confidence_threshold=confidence,
        image_size=imgsz,
        device=device,
    )


# Verilen gemi ROI'sini SAHI ile dilimleyerek donanim tahmini yapar ve kutulari tam gorsel koordinatina tasir.
def run_sahi_on_roi(
    roi: np.ndarray,
    roi_offset: tuple[int, int],
    detection_model,
    slice_size: int,
    overlap_ratio: float,
    nms_iou: float,
    image_width: int,
    image_height: int,
) -> list[Detection]:
    from sahi.predict import get_sliced_prediction

    roi_rgb = cv2.cvtColor(roi, cv2.COLOR_BGR2RGB)
    result = get_sliced_prediction(
        image=roi_rgb,
        detection_model=detection_model,
        slice_height=slice_size,
        slice_width=slice_size,
        overlap_height_ratio=overlap_ratio,
        overlap_width_ratio=overlap_ratio,
        postprocess_type="NMS",
        postprocess_match_threshold=nms_iou,
        verbose=0,
    )

    offset_x, offset_y = roi_offset
    detections: list[Detection] = []
    for prediction in result.object_prediction_list:
        x1, y1, x2, y2 = prediction.bbox.to_xyxy()
        category_id = int(prediction.category.id)
        full_box = clip_box(
            (offset_x + x1, offset_y + y1, offset_x + x2, offset_y + y2),
            image_width,
            image_height,
        )
        detections.append(
            Detection(
                xyxy=full_box,
                conf=float(prediction.score.value),
                cls=category_id,
                label=str(prediction.category.name),
            )
        )
    return detections


# Iki asamali asil akisi calistirir: once gemiyi bulur, sonra her gemi ROI'sinde SAHI ile donanim arar.
def run_two_stage_sahi(
    source: Path,
    ship_model_path: Path,
    equipment_model_path: Path,
    output_dir: Path,
    ship_conf: float,
    equipment_conf: float,
    slice_size: int,
    overlap_ratio: float,
    ship_margin_ratio: float,
    nms_iou: float,
    imgsz: int,
    full_image_fallback: bool,
    device: str,
    ana_top_conf: float,
    vls_conf: float,
    ciws_conf: float,
    cross_class_overlap: float,
) -> Path:
    image = cv2.imread(str(source))
    if image is None:
        raise FileNotFoundError(f"Image could not be read: {source}")

    image_height, image_width = image.shape[:2]
    ship_model = YOLO(str(ship_model_path))
    equipment_detection_model = build_sahi_detection_model(
        equipment_model_path=equipment_model_path,
        confidence=equipment_conf,
        imgsz=imgsz,
        device=device,
    )

    ship_result = ship_model.predict(source=image, conf=ship_conf, imgsz=imgsz, verbose=False)[0]
    ship_detections = detections_from_result(ship_result, ship_model.names)
    if not ship_detections:
        if not full_image_fallback:
            raise RuntimeError("No ship was detected in the input image.")
        ship_detections = [
            Detection(
                xyxy=(0.0, 0.0, float(image_width - 1), float(image_height - 1)),
                conf=1.0,
                cls=-1,
                label="full_image_roi",
            )
        ]
        print("Warning: no ship was detected; running SAHI on the full image instead.")

    all_equipment: list[Detection] = []
    annotated = image.copy()

    for ship_detection in ship_detections:
        draw_box(annotated, ship_detection, color=(255, 80, 40), thickness=3)
        roi_x1, roi_y1, roi_x2, roi_y2 = expand_box(
            ship_detection.xyxy,
            image_width=image_width,
            image_height=image_height,
            ratio=ship_margin_ratio,
        )
        roi = image[roi_y1:roi_y2, roi_x1:roi_x2]

        all_equipment.extend(
            run_sahi_on_roi(
                roi=roi,
                roi_offset=(roi_x1, roi_y1),
                detection_model=equipment_detection_model,
                slice_size=slice_size,
                overlap_ratio=overlap_ratio,
                nms_iou=nms_iou,
                image_width=image_width,
                image_height=image_height,
            )
        )

    equipment_detections = [
        detection
        for detection in all_equipment
        if passes_class_confidence(detection, ana_top_conf, vls_conf, ciws_conf)
    ]
    equipment_detections = filter_cross_class_overlaps(equipment_detections, cross_class_overlap)
    palette = [(30, 180, 255), (40, 220, 80), (220, 80, 255), (0, 200, 200), (80, 120, 255)]
    for detection in equipment_detections:
        draw_box(annotated, detection, color=palette[detection.cls % len(palette)], thickness=2)

    output_dir.mkdir(parents=True, exist_ok=True)
    output_path = output_dir / f"{source.stem}_two_stage_sahi{source.suffix}"
    cv2.imwrite(str(output_path), annotated)

    print(f"Input: {source}")
    print(f"Ship detections: {len(ship_detections)}")
    print(f"Equipment detections before filters: {len(all_equipment)}")
    print(f"Equipment detections after filters: {len(equipment_detections)}")
    print(f"Output: {output_path}")
    return output_path


# Komut satiri argumanlarini tanimlar ve kullanicidan gelen ayarlari okur.
def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Two-stage ship and equipment detection. First detects ships, then runs SAHI-style slicing inside each ship box."
    )
    parser.add_argument("source", nargs="?", help="Path to the test image.")
    parser.add_argument("--source", dest="source_flag", help="Path to the test image.")
    parser.add_argument("--ship-model", default=str(DEFAULT_SHIP_MODEL), help="Ship model .pt path.")
    parser.add_argument(
        "--equipment-model",
        default=str(DEFAULT_EQUIPMENT_MODEL),
        help="Equipment model folder or .pt path. Folder is resolved to weights/best.pt.",
    )
    parser.add_argument("--output-dir", default=str(DEFAULT_OUTPUT_DIR), help="Directory for annotated output.")
    parser.add_argument("--ship-conf", type=float, default=0.15, help="Confidence threshold for ship detection.")
    parser.add_argument("--equipment-conf", type=float, default=0.60, help="Base confidence threshold passed to SAHI.")
    parser.add_argument("--ana-top-conf", type=float, default=0.82, help="Final confidence threshold for ana_top detections.")
    parser.add_argument("--vls-conf", type=float, default=0.82, help="Final confidence threshold for VLS detections.")
    parser.add_argument("--ciws-conf", type=float, default=0.80, help="Final confidence threshold for CIWS detections.")
    parser.add_argument("--slice-size", type=int, default=640, help="SAHI slice size inside the ship ROI.")
    parser.add_argument("--overlap-ratio", type=float, default=0.25, help="SAHI slice overlap ratio.")
    parser.add_argument("--ship-margin-ratio", type=float, default=0.03, help="Extra margin around detected ship box.")
    parser.add_argument("--nms-iou", type=float, default=0.45, help="NMS IoU threshold for merged equipment detections.")
    parser.add_argument(
        "--cross-class-overlap",
        type=float,
        default=0.35,
        help="Drop lower-confidence boxes from different classes when they overlap this much over the smaller box.",
    )
    parser.add_argument("--imgsz", type=int, default=640, help="YOLO inference image size.")
    parser.add_argument("--device", default="cpu", help="SAHI/YOLO device for equipment model, for example cpu or cuda:0.")
    parser.add_argument(
        "--no-full-image-fallback",
        action="store_true",
        help="Fail instead of running SAHI on the full image when no ship is detected.",
    )
    return parser.parse_args()


# Script dogrudan calistirildiginda argumanlari cozer ve two-stage SAHI tahminini baslatir.
def main() -> None:
    args = parse_args()
    source_value = args.source_flag or args.source
    if not source_value:
        raise SystemExit("Please provide a test image path, e.g. python predict_two_stage_sahi.py image.png")

    source = Path(source_value)
    if not source.is_absolute():
        source = ROOT / source
    output_dir = Path(args.output_dir)
    if not output_dir.is_absolute():
        output_dir = ROOT / output_dir

    run_two_stage_sahi(
        source=source,
        ship_model_path=resolve_model_path(args.ship_model),
        equipment_model_path=resolve_model_path(args.equipment_model),
        output_dir=output_dir,
        ship_conf=args.ship_conf,
        equipment_conf=args.equipment_conf,
        slice_size=args.slice_size,
        overlap_ratio=args.overlap_ratio,
        ship_margin_ratio=args.ship_margin_ratio,
        nms_iou=args.nms_iou,
        imgsz=args.imgsz,
        full_image_fallback=not args.no_full_image_fallback,
        device=args.device,
        ana_top_conf=args.ana_top_conf,
        vls_conf=args.vls_conf,
        ciws_conf=args.ciws_conf,
        cross_class_overlap=args.cross_class_overlap,
    )


if __name__ == "__main__":
    main()
