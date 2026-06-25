from __future__ import annotations

import argparse
import random
import shutil
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

IMAGE_EXTENSIONS = (".jpg", ".jpeg", ".png", ".bmp", ".webp")

SPLIT_SOURCE_NAMES = [
    "Fırkateyn_Kaos_Egitim_Seti",
    "hücumBot_Kaos_Egitim_Seti",
    "Muhrip_Kaos_Egitim_Seti",
    "UcakGemisi_Kaos_Egitim_Seti",
]
TEST_SOURCE_NAMES = [

]


@dataclass(frozen=True)
class Sample:
    image_path: Path
    label_path: Path


def collect_samples(source_root: Path) -> list[Sample]:
    labels_dir = source_root / "labels"
    images_dir = source_root / "images"

    if not labels_dir.exists() or not images_dir.exists():
        raise FileNotFoundError(
            f"Expected 'images' and 'labels' under: {source_root}"
        )

    image_by_stem: dict[str, Path] = {}
    for ext in IMAGE_EXTENSIONS:
        for image_path in images_dir.glob(f"*{ext}"):
            image_by_stem[image_path.stem] = image_path
        for image_path in images_dir.glob(f"*{ext.upper()}"):
            image_by_stem[image_path.stem] = image_path

    samples: list[Sample] = []
    missing_images: list[str] = []

    for label_path in sorted(labels_dir.glob("*.txt")):
        stem = label_path.stem
        image_path = image_by_stem.get(stem)
        if image_path is None:
            missing_images.append(stem)
            continue
        samples.append(Sample(image_path=image_path, label_path=label_path))

    if missing_images:
        print(
            f"[WARN] {source_root.name}: {len(missing_images)} label(s) had no matching image."
        )

    return samples


def split_train_valid(
    samples: list[Sample], train_ratio: float, rng: random.Random
) -> tuple[list[Sample], list[Sample]]:
    shuffled = samples[:]
    rng.shuffle(shuffled)

    if not shuffled:
        return [], []

    train_count = int(len(shuffled) * train_ratio)
    if train_count == 0:
        train_count = 1
    if train_count > len(shuffled):
        train_count = len(shuffled)

    return shuffled[:train_count], shuffled[train_count:]


def ensure_output_tree(output_root: Path, overwrite: bool) -> None:
    if output_root.exists() and overwrite:
        shutil.rmtree(output_root)

    for subset in ("train", "valid", "test"):
        (output_root / subset / "images").mkdir(parents=True, exist_ok=True)
        (output_root / subset / "labels").mkdir(parents=True, exist_ok=True)


def copy_with_new_name(
    samples: Iterable[Sample],
    output_root: Path,
    subset: str,
    prefix: str,
    counter_start: int,
) -> int:
    counter = counter_start

    for sample in samples:
        new_stem = f"{prefix}_{counter}"
        new_image_path = output_root / subset / "images" / f"{new_stem}{sample.image_path.suffix.lower()}"
        new_label_path = output_root / subset / "labels" / f"{new_stem}.txt"

        shutil.copy2(sample.image_path, new_image_path)
        shutil.copy2(sample.label_path, new_label_path)

        counter += 1

    return counter


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Merge YOLO datasets with per-source train/valid split and unique filenames."
    )
    parser.add_argument(
        "--workspace",
        type=Path,
        default=Path("."),
        help="Workspace root containing source dataset folders.",
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=Path("SavasGemisi_Model2_Merged"),
        help="Output folder to write merged dataset.",
    )
    parser.add_argument(
        "--train-ratio",
        type=float,
        default=0.8,
        help="Train ratio per split source (e.g. 0.8 means 80%% train, 20%% valid).",
    )
    parser.add_argument(
        "--seed",
        type=int,
        default=42,
        help="Random seed for reproducible splits.",
    )
    parser.add_argument(
        "--prefix",
        type=str,
        default="multi_ship",
        help="Filename prefix for generated files.",
    )
    parser.add_argument(
        "--start-index",
        type=int,
        default=1,
        help="Starting index for renamed files.",
    )
    parser.add_argument(
        "--overwrite",
        action="store_true",
        help="Delete output folder if it already exists.",
    )
    return parser.parse_args()


def main() -> None:
    args = parse_args()

    if not (0 < args.train_ratio <= 1):
        raise ValueError("--train-ratio must be in (0, 1].")

    workspace = args.workspace.resolve()
    output_root = (workspace / args.output).resolve()

    ensure_output_tree(output_root, overwrite=args.overwrite)

    rng = random.Random(args.seed)
    counter = args.start_index

    totals = {"train": 0, "valid": 0, "test": 0}

    for source_name in SPLIT_SOURCE_NAMES:
        source_root = workspace / source_name
        samples = collect_samples(source_root)
        train_samples, valid_samples = split_train_valid(samples, args.train_ratio, rng)

        counter = copy_with_new_name(train_samples, output_root, "train", args.prefix, counter)
        counter = copy_with_new_name(valid_samples, output_root, "valid", args.prefix, counter)

        totals["train"] += len(train_samples)
        totals["valid"] += len(valid_samples)

        print(
            f"[OK] {source_name}: total={len(samples)} train={len(train_samples)} valid={len(valid_samples)}"
        )

    for test_name in TEST_SOURCE_NAMES:
        test_root = workspace / test_name
        test_samples = collect_samples(test_root)
        counter = copy_with_new_name(test_samples, output_root, "test", args.prefix, counter)
        totals["test"] += len(test_samples)
        print(f"[OK] {test_name}: total={len(test_samples)} -> test={len(test_samples)}")

    print(f"[DONE] Wrote merged dataset: {output_root}")
    print(
        f"[DONE] Totals -> train={totals['train']} valid={totals['valid']} test={totals['test']}"
    )
    print(
        f"[DONE] File index range -> {args.prefix}_{args.start_index} ... {args.prefix}_{counter - 1}"
    )


if __name__ == "__main__":
    main()
