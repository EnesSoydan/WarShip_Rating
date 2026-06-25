from __future__ import annotations

import argparse
import math
import shutil
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

from PIL import Image, ImageDraw, ImageFont


IMAGE_EXTS = (".png", ".jpg", ".jpeg", ".bmp", ".webp")
CLASS_COLORS = {
    0: (255, 50, 50),
    1: (40, 255, 80),
    2: (240, 60, 255),
}


@dataclass(frozen=True)
class Box:
    class_id: int
    x1: float
    y1: float
    x2: float
    y2: float
    source_index: int

    @property
    def width(self) -> float:
        return self.x2 - self.x1

    @property
    def height(self) -> float:
        return self.y2 - self.y1


@dataclass(frozen=True)
class Crop:
    x1: float
    y1: float
    x2: float
    y2: float

    @property
    def width(self) -> float:
        return self.x2 - self.x1

    @property
    def height(self) -> float:
        return self.y2 - self.y1


class UnionFind:
    def __init__(self, count: int) -> None:
        self.parent = list(range(count))

    def find(self, value: int) -> int:
        while self.parent[value] != value:
            self.parent[value] = self.parent[self.parent[value]]
            value = self.parent[value]
        return value

    def union(self, a: int, b: int) -> bool:
        ra = self.find(a)
        rb = self.find(b)
        if ra == rb:
            return False
        self.parent[rb] = ra
        return True

    def components(self) -> list[list[int]]:
        grouped: dict[int, list[int]] = {}
        for i in range(len(self.parent)):
            grouped.setdefault(self.find(i), []).append(i)
        return list(grouped.values())


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description=(
            "Create an object-centered sliced YOLO dataset without touching the original dataset. "
            "Nearby objects that would appear in the same slice are grouped and labelled together."
        )
    )
    parser.add_argument(
        "--input",
        default=r"C:\Users\eness\Masaüstü\Unity\My project\Ship_Equipment_On_Ship_Dataset",
        help="Original YOLO dataset root containing train/valid folders.",
    )
    parser.add_argument(
        "--output",
        default=r"C:\Users\eness\Masaüstü\Unity\My project\Ship_Equipment_On_Ship_Dataset_sliced",
        help="New sliced YOLO dataset root.",
    )
    parser.add_argument("--min-slice-size", type=int, default=640, help="Minimum crop width/height in source pixels.")
    parser.add_argument(
        "--square-slices",
        action="store_true",
        help="Force square crops. By default width/height grow independently to avoid unnecessary padding.",
    )
    parser.add_argument(
        "--context-ratio",
        type=float,
        default=1.2,
        help="Extra context around a cluster, relative to the largest cluster side.",
    )
    parser.add_argument("--min-context-px", type=int, default=96, help="Minimum context padding around each cluster.")
    parser.add_argument(
        "--max-slice-size",
        type=int,
        default=0,
        help="Optional maximum crop width/height. 0 means unlimited so objects are never cut.",
    )
    parser.add_argument(
        "--resize-output",
        type=int,
        default=0,
        help="Optional final resize size. 0 keeps generated slice resolution, usually 640 or larger.",
    )
    parser.add_argument("--pad-color", default="auto", help="Padding color as R,G,B or 'auto' for image corner color.")
    parser.add_argument("--preview-count", type=int, default=24, help="Number of labelled slices to draw in preview.")
    parser.add_argument("--overwrite", action="store_true", help="Delete output folder first if it already exists.")
    return parser.parse_args()


def find_image(images_dir: Path, stem: str) -> Path | None:
    for ext in IMAGE_EXTS:
        candidate = images_dir / f"{stem}{ext}"
        if candidate.exists():
            return candidate
    return None


def read_boxes(label_path: Path, image_w: int, image_h: int) -> list[Box]:
    boxes: list[Box] = []
    if not label_path.exists():
        return boxes

    for line in label_path.read_text(encoding="utf-8", errors="ignore").splitlines():
        line = line.strip()
        if not line:
            continue
        parts = line.split()
        if len(parts) < 5:
            continue
        class_id = int(float(parts[0]))
        cx = float(parts[1]) * image_w
        cy = float(parts[2]) * image_h
        bw = float(parts[3]) * image_w
        bh = float(parts[4]) * image_h
        x1 = max(0.0, cx - bw / 2.0)
        y1 = max(0.0, cy - bh / 2.0)
        x2 = min(float(image_w), cx + bw / 2.0)
        y2 = min(float(image_h), cy + bh / 2.0)
        if x2 <= x1 or y2 <= y1:
            continue
        boxes.append(Box(class_id=class_id, x1=x1, y1=y1, x2=x2, y2=y2, source_index=len(boxes)))
    return boxes


def union_bounds(boxes: list[Box], indices: Iterable[int]) -> tuple[float, float, float, float]:
    selected = [boxes[i] for i in indices]
    return (
        min(box.x1 for box in selected),
        min(box.y1 for box in selected),
        max(box.x2 for box in selected),
        max(box.y2 for box in selected),
    )


def make_crop(
    boxes: list[Box],
    indices: Iterable[int],
    image_w: int,
    image_h: int,
    min_slice_size: int,
    context_ratio: float,
    min_context_px: int,
    max_slice_size: int,
    square_slices: bool,
) -> Crop:
    x1, y1, x2, y2 = union_bounds(boxes, indices)
    cluster_w = x2 - x1
    cluster_h = y2 - y1
    selected_boxes = [boxes[i] for i in indices]
    largest_object_side = max(max(box.width, box.height) for box in selected_boxes)
    context = max(float(min_context_px), largest_object_side * context_ratio)
    needed_w = max(float(min_slice_size), cluster_w + 2.0 * context)
    needed_h = max(float(min_slice_size), cluster_h + 2.0 * context)
    if square_slices:
        side = max(needed_w, needed_h)
        needed_w = side
        needed_h = side

    if max_slice_size > 0:
        needed_w = min(float(max_slice_size), max(needed_w, cluster_w))
        needed_h = min(float(max_slice_size), max(needed_h, cluster_h))
        if needed_w < cluster_w:
            needed_w = cluster_w
        if needed_h < cluster_h:
            needed_h = cluster_h

    crop_w = math.ceil(needed_w)
    crop_h = math.ceil(needed_h)
    cx = (x1 + x2) / 2.0
    cy = (y1 + y2) / 2.0
    crop_x1 = cx - crop_w / 2.0
    crop_y1 = cy - crop_h / 2.0

    if crop_w <= image_w:
        crop_x1 = min(max(crop_x1, 0.0), image_w - crop_w)
    else:
        crop_x1 = (image_w - crop_w) / 2.0

    if crop_h <= image_h:
        crop_y1 = min(max(crop_y1, 0.0), image_h - crop_h)
    else:
        crop_y1 = (image_h - crop_h) / 2.0

    return Crop(crop_x1, crop_y1, crop_x1 + crop_w, crop_y1 + crop_h)


def intersects(crop: Crop, box: Box, eps: float = 0.5) -> bool:
    return crop.x1 < box.x2 - eps and crop.x2 > box.x1 + eps and crop.y1 < box.y2 - eps and crop.y2 > box.y1 + eps


def contains(crop: Crop, box: Box, eps: float = 0.75) -> bool:
    return crop.x1 <= box.x1 + eps and crop.y1 <= box.y1 + eps and crop.x2 >= box.x2 - eps and crop.y2 >= box.y2 - eps


def build_components(
    boxes: list[Box],
    image_w: int,
    image_h: int,
    min_slice_size: int,
    context_ratio: float,
    min_context_px: int,
    max_slice_size: int,
    square_slices: bool,
) -> list[list[int]]:
    uf = UnionFind(len(boxes))
    changed = True
    guard = 0
    while changed and guard < 100:
        guard += 1
        changed = False
        for comp in uf.components():
            crop = make_crop(
                boxes,
                comp,
                image_w,
                image_h,
                min_slice_size,
                context_ratio,
                min_context_px,
                max_slice_size,
                square_slices,
            )
            for other_idx, box in enumerate(boxes):
                if other_idx in comp:
                    continue
                if intersects(crop, box):
                    changed = uf.union(comp[0], other_idx) or changed
    return uf.components()


def parse_pad_color(value: str, image: Image.Image) -> tuple[int, int, int]:
    if value.lower() == "auto":
        rgb = image.convert("RGB")
        corners = [
            rgb.getpixel((0, 0)),
            rgb.getpixel((rgb.width - 1, 0)),
            rgb.getpixel((0, rgb.height - 1)),
            rgb.getpixel((rgb.width - 1, rgb.height - 1)),
        ]
        return tuple(int(sum(pixel[i] for pixel in corners) / len(corners)) for i in range(3))
    parts = [int(part.strip()) for part in value.split(",")]
    if len(parts) != 3:
        raise ValueError("--pad-color must be 'auto' or R,G,B")
    return tuple(max(0, min(255, part)) for part in parts)


def crop_with_padding(image: Image.Image, crop: Crop, pad_color: tuple[int, int, int]) -> Image.Image:
    left = math.floor(crop.x1)
    top = math.floor(crop.y1)
    right = math.ceil(crop.x2)
    bottom = math.ceil(crop.y2)
    out_w = right - left
    out_h = bottom - top

    canvas = Image.new("RGB", (out_w, out_h), pad_color)
    src_left = max(0, left)
    src_top = max(0, top)
    src_right = min(image.width, right)
    src_bottom = min(image.height, bottom)
    if src_right > src_left and src_bottom > src_top:
        patch = image.convert("RGB").crop((src_left, src_top, src_right, src_bottom))
        canvas.paste(patch, (src_left - left, src_top - top))
    return canvas


def box_to_yolo(box: Box, crop: Crop, out_w: int, out_h: int, resize_output: int) -> str:
    crop_w = crop.width
    crop_h = crop.height
    x1 = (box.x1 - crop.x1) / crop_w
    y1 = (box.y1 - crop.y1) / crop_h
    x2 = (box.x2 - crop.x1) / crop_w
    y2 = (box.y2 - crop.y1) / crop_h

    if resize_output > 0:
        # Normalized YOLO values are unchanged by uniform resizing.
        out_w = resize_output
        out_h = resize_output

    x1 = min(max(x1, 0.0), 1.0)
    y1 = min(max(y1, 0.0), 1.0)
    x2 = min(max(x2, 0.0), 1.0)
    y2 = min(max(y2, 0.0), 1.0)
    cx = (x1 + x2) / 2.0
    cy = (y1 + y2) / 2.0
    bw = x2 - x1
    bh = y2 - y1
    _ = (out_w, out_h)
    return f"{box.class_id} {cx:.6f} {cy:.6f} {bw:.6f} {bh:.6f}"


def draw_preview_image(image_path: Path, label_path: Path, out_path: Path) -> None:
    image = Image.open(image_path).convert("RGB")
    draw = ImageDraw.Draw(image)
    font = ImageFont.load_default()
    if label_path.exists():
        for line in label_path.read_text(encoding="utf-8", errors="ignore").splitlines():
            parts = line.split()
            if len(parts) < 5:
                continue
            class_id = int(float(parts[0]))
            color = CLASS_COLORS.get(class_id, (255, 255, 0))
            cx = float(parts[1]) * image.width
            cy = float(parts[2]) * image.height
            bw = float(parts[3]) * image.width
            bh = float(parts[4]) * image.height
            x1 = cx - bw / 2.0
            y1 = cy - bh / 2.0
            x2 = cx + bw / 2.0
            y2 = cy + bh / 2.0
            draw.rectangle((x1, y1, x2, y2), outline=color, width=3)
            draw.text((x1 + 2, y1 + 2), str(class_id), fill=color, font=font)
    image.save(out_path)


def create_preview_sheet(output_root: Path, preview_count: int) -> Path | None:
    if preview_count <= 0:
        return None
    examples: list[tuple[Path, Path]] = []
    for split in ("train", "valid"):
        images_dir = output_root / split / "images"
        labels_dir = output_root / split / "labels"
        for image_path in sorted(images_dir.glob("*.png")):
            label_path = labels_dir / f"{image_path.stem}.txt"
            examples.append((image_path, label_path))
            if len(examples) >= preview_count:
                break
        if len(examples) >= preview_count:
            break
    if not examples:
        return None

    thumb_w = 320
    thumb_h = 320
    cols = min(4, len(examples))
    rows = math.ceil(len(examples) / cols)
    sheet = Image.new("RGB", (cols * thumb_w, rows * thumb_h), (22, 26, 34))
    tmp_dir = output_root / "_preview_tmp"
    tmp_dir.mkdir(exist_ok=True)
    try:
        for i, (image_path, label_path) in enumerate(examples):
            drawn = tmp_dir / f"preview_{i:03d}.png"
            draw_preview_image(image_path, label_path, drawn)
            img = Image.open(drawn).convert("RGB")
            img.thumbnail((thumb_w, thumb_h), Image.Resampling.LANCZOS)
            x = (i % cols) * thumb_w + (thumb_w - img.width) // 2
            y = (i // cols) * thumb_h + (thumb_h - img.height) // 2
            sheet.paste(img, (x, y))
        preview_path = output_root / "slice_preview.png"
        sheet.save(preview_path)
        return preview_path
    finally:
        shutil.rmtree(tmp_dir, ignore_errors=True)


def copy_data_yaml(input_root: Path, output_root: Path) -> None:
    source_yaml = input_root / "data.yaml"
    names_block = "names:\n  0: ana_top\n  1: VLS\n  2: CIWS\n"
    nc_line = "nc: 3\n"
    if source_yaml.exists():
        lines = source_yaml.read_text(encoding="utf-8", errors="ignore").splitlines()
        nc_lines = [line for line in lines if line.strip().startswith("nc:")]
        if nc_lines:
            nc_line = nc_lines[0] + "\n"
        if any(line.strip().startswith("names:") for line in lines):
            start = next(i for i, line in enumerate(lines) if line.strip().startswith("names:"))
            names_block = "\n".join(lines[start:]).rstrip() + "\n"
    text = f"path: {output_root}\ntrain: ./train/images\nval: ./valid/images\n{nc_line}{names_block}"
    (output_root / "data.yaml").write_text(text, encoding="utf-8")


def process_split(input_root: Path, output_root: Path, split: str, args: argparse.Namespace) -> dict[str, int]:
    images_dir = input_root / split / "images"
    labels_dir = input_root / split / "labels"
    out_images_dir = output_root / split / "images"
    out_labels_dir = output_root / split / "labels"
    out_images_dir.mkdir(parents=True, exist_ok=True)
    out_labels_dir.mkdir(parents=True, exist_ok=True)

    stats = {
        "source_images": 0,
        "source_objects": 0,
        "empty_label_images": 0,
        "slices": 0,
        "labels": 0,
        "partial_violations": 0,
    }

    label_paths = sorted(labels_dir.glob("*.txt"))
    for label_path in label_paths:
        image_path = find_image(images_dir, label_path.stem)
        if image_path is None:
            continue
        stats["source_images"] += 1
        with Image.open(image_path) as image:
            image = image.convert("RGB")
            boxes = read_boxes(label_path, image.width, image.height)
            if not boxes:
                stats["empty_label_images"] += 1
                continue
            stats["source_objects"] += len(boxes)
            components = build_components(
                boxes,
                image.width,
                image.height,
                args.min_slice_size,
                args.context_ratio,
                args.min_context_px,
                args.max_slice_size,
                args.square_slices,
            )
            pad_color = parse_pad_color(args.pad_color, image)

            for slice_index, component in enumerate(components):
                crop = make_crop(
                    boxes,
                    component,
                    image.width,
                    image.height,
                    args.min_slice_size,
                    args.context_ratio,
                    args.min_context_px,
                    args.max_slice_size,
                    args.square_slices,
                )

                component_set = set(component)
                for i, box in enumerate(boxes):
                    is_visible = intersects(crop, box)
                    if is_visible and i not in component_set:
                        stats["partial_violations"] += 1
                    if i in component_set and not contains(crop, box):
                        stats["partial_violations"] += 1

                slice_image = crop_with_padding(image, crop, pad_color)
                if args.resize_output > 0:
                    slice_image = slice_image.resize((args.resize_output, args.resize_output), Image.Resampling.LANCZOS)

                out_stem = f"{image_path.stem}_slice_{slice_index:03d}"
                out_image_path = out_images_dir / f"{out_stem}.png"
                out_label_path = out_labels_dir / f"{out_stem}.txt"
                label_lines = [
                    box_to_yolo(boxes[i], crop, slice_image.width, slice_image.height, args.resize_output)
                    for i in sorted(component)
                ]
                slice_image.save(out_image_path)
                out_label_path.write_text("\n".join(label_lines) + "\n", encoding="utf-8")
                stats["slices"] += 1
                stats["labels"] += len(label_lines)

    return stats


def main() -> None:
    args = parse_args()
    input_root = Path(args.input)
    output_root = Path(args.output)

    if not input_root.exists():
        raise SystemExit(f"Input dataset not found: {input_root}")
    if output_root.resolve() == input_root.resolve():
        raise SystemExit("Output root must be different from input root.")
    if output_root.exists():
        if not args.overwrite:
            raise SystemExit(f"Output already exists, use --overwrite or choose a new path: {output_root}")
        shutil.rmtree(output_root)

    for split in ("train", "valid"):
        (output_root / split / "images").mkdir(parents=True, exist_ok=True)
        (output_root / split / "labels").mkdir(parents=True, exist_ok=True)

    copy_data_yaml(input_root, output_root)

    all_stats: dict[str, dict[str, int]] = {}
    for split in ("train", "valid"):
        all_stats[split] = process_split(input_root, output_root, split, args)

    preview_path = create_preview_sheet(output_root, args.preview_count)

    print(f"[DONE] Sliced dataset written: {output_root}")
    for split, stats in all_stats.items():
        print(
            f"[{split}] source_images={stats['source_images']} "
            f"source_objects={stats['source_objects']} "
            f"empty_label_images={stats['empty_label_images']} "
            f"slices={stats['slices']} labels={stats['labels']} "
            f"partial_violations={stats['partial_violations']}"
        )
    if preview_path:
        print(f"[PREVIEW] {preview_path}")


if __name__ == "__main__":
    main()
