from __future__ import annotations

import queue
import threading
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

from PIL import Image, ImageDraw, ImageFont, ImageTk
import tkinter as tk
from tkinter import filedialog, messagebox, ttk


ROOT = Path(__file__).resolve().parents[2]
SHIP_MODEL_PATH = ROOT / "models" / "final_ship_detect_model" / "weights" / "best.pt"
EQUIPMENT_MODEL_PATH = ROOT / "models" / "equipment_model" / "weights" / "best.pt"
OUTPUT_DIR = ROOT / "outputs" / "rating_gui"

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".bmp", ".webp"}

# GUI akisi:
# 1) main() WarshipRatingApp penceresini acar.
# 2) "Gorsel Sec" veya "Klasor Sec" sadece yolu selected_path alanina yazar.
# 3) "Calistir" run_predictions() metodunu tetikler ve gorselleri bulur.
# 4) _worker() arka planda modelleri yukler, her gorsel icin _process_image() calistirir.
# 5) _process_image() iki YOLO tahmini yapar: once gemi, sonra donanim.
# 6) draw_detections() kutulari/etiketleri cizer, build_score_summary() puani hesaplar.
# 7) Sonuclar hem outputs/rating_gui klasorune kaydedilir hem de tabloda gosterilir.

SHIP_CONF = 0.20
EQUIPMENT_CONF = 0.20
IMGSZ = 640

# Bunlar demo puanları. Hocanın beklediği formülle değiştirmek istersen burası yeterli.
SHIP_POWER = {
    "hucumbot": 100,
    "hucum_bot": 100,
    "firkateyn": 220,
    "muhrip": 320,
    "ucakgemisi": 500,
    "ucak_gemisi": 500,
}

EQUIPMENT_POWER = {
    "ana_top": 45,
    "anatop": 45,
    "vls": 80,
    "ciws": 65,
}

SHIP_COLOR = (255, 90, 40)
EQUIPMENT_COLORS = {
    "ana_top": (255, 40, 40),
    "anatop": (255, 40, 40),
    "vls": (40, 255, 80),
    "ciws": (230, 60, 255),
}
DEFAULT_EQUIPMENT_COLOR = (255, 220, 40)

DISPLAY_NAMES = {
    "hucumbot": "Hücum Bot",
    "hucum_bot": "Hücum Bot",
    "firkateyn": "Fırkateyn",
    "muhrip": "Muhrip",
    "ucakgemisi": "Uçak Gemisi",
    "ucak_gemisi": "Uçak Gemisi",
    "ana_top": "Ana Top",
    "anatop": "Ana Top",
    "vls": "VLS",
    "ciws": "CIWS",
}

IMAGE_COL_WIDTH = 275
SCORE_COL_WIDTH = 380
ROW_HEIGHT = 210
THUMBNAIL_SIZE = (255, 175)


# YOLO sonucundan gelen tek bir kutuyu, guven skorunu ve sinif adini tasir.
@dataclass(frozen=True)
class Detection:
    xyxy: tuple[float, float, float, float]
    conf: float
    cls: int
    label: str


# Bir gorsel islendikten sonra GUI tablosunda gosterilecek tum ciktlari tasir.
@dataclass(frozen=True)
class ProcessedImage:
    source: Path
    original: Image.Image
    ship_image: Image.Image
    equipment_image: Image.Image
    combined_image: Image.Image
    summary: str


# Model etiketlerini kucultur, Turkce/mojibake karakterleri sade hale getirir ve sozluk anahtarina cevirir.
def normalize_label(value: str) -> str:
    text = value.strip().lower()
    replacements = {
        "ı": "i",
        "ğ": "g",
        "ü": "u",
        "ş": "s",
        "ö": "o",
        "ç": "c",
        "Ã¼": "u",
        "Ä±": "i",
        "ÅŸ": "s",
        "Ã¶": "o",
        "Ã§": "c",
        "Ã„Â±": "i",
        "ÃƒÂ¼": "u",
        "Ã…Å¸": "s",
        "ÃƒÂ¶": "o",
        "ÃƒÂ§": "c",
    }
    for old, new in replacements.items():
        text = text.replace(old, new)
    return text.replace(" ", "_").replace("-", "_")


# Ham model etiketini kullaniciya daha okunur gorunecek ada cevirir.
def display_label(value: str) -> str:
    key = normalize_label(value)
    if key in DISPLAY_NAMES:
        return DISPLAY_NAMES[key]
    return value


# Ultralytics names yapisindan sinif id'sine karsilik gelen etiketi bulur.
def get_class_label(names, class_id: int) -> str:
    if isinstance(names, dict):
        return str(names.get(class_id, class_id))
    if isinstance(names, (list, tuple)) and 0 <= class_id < len(names):
        return str(names[class_id])
    return str(class_id)


# YOLO Result nesnesindeki boxes alanini uygulamanin Detection listesine cevirir.
def detections_from_result(result, names) -> list[Detection]:
    detections: list[Detection] = []
    if result.boxes is None:
        return detections

    for box, conf, cls in zip(result.boxes.xyxy, result.boxes.conf, result.boxes.cls):
        class_id = int(cls.item())
        detections.append(
            Detection(
                xyxy=tuple(float(v) for v in box.tolist()),
                conf=float(conf.item()),
                cls=class_id,
                label=get_class_label(names, class_id),
            )
        )
    return detections


# Verilen gorselin kopyasina tahmin kutularini ve etiket yazilarini cizer.
def draw_detections(
    image: Image.Image,
    detections: Iterable[Detection],
    default_color: tuple[int, int, int],
    color_by_label: dict[str, tuple[int, int, int]] | None = None,
) -> Image.Image:
    output = image.convert("RGB").copy()
    draw = ImageDraw.Draw(output)
    font = ImageFont.load_default()
    width = max(2, round(max(output.width, output.height) / 500))

    for detection in detections:
        key = normalize_label(detection.label)
        color = color_by_label.get(key, default_color) if color_by_label else default_color
        x1, y1, x2, y2 = [int(round(v)) for v in detection.xyxy]
        draw.rectangle((x1, y1, x2, y2), outline=color, width=width)

        text = f"{display_label(detection.label)} {detection.conf:.2f}"
        bbox = draw.textbbox((0, 0), text, font=font)
        text_w = bbox[2] - bbox[0]
        text_h = bbox[3] - bbox[1]
        label_y = max(0, y1 - text_h - 6)
        draw.rectangle((x1, label_y, x1 + text_w + 6, label_y + text_h + 5), fill=color)
        draw.text((x1 + 3, label_y + 2), text, fill=(255, 255, 255), font=font)

    return output


# Bir tahminin etiketine gore puan tablosundan gemi/donanim guc puanini bulur.
def power_for_detection(detection: Detection, table: dict[str, int]) -> int:
    key = normalize_label(detection.label)
    return int(table.get(key, table.get(str(detection.cls), 0)))


# Gemi ve donanim tahminlerinden ekranda yazan guc puani ozet metnini uretir.
def build_score_summary(ship_detections: list[Detection], equipment_detections: list[Detection]) -> str:
    ship_lines = []
    equipment_lines = []
    total = 0

    for detection in ship_detections:
        power = power_for_detection(detection, SHIP_POWER)
        total += power
        ship_lines.append(f"{display_label(detection.label)}: {power}")

    for detection in equipment_detections:
        power = power_for_detection(detection, EQUIPMENT_POWER)
        total += power
        equipment_lines.append(f"{display_label(detection.label)}: {power}")

    if not ship_lines:
        ship_lines.append("Gemi yok: 0")
    if not equipment_lines:
        equipment_lines.append("Donanım yok: 0")

    return (
        "Gemiler:\n"
        + "\n".join(ship_lines)
        + "\n\nDonanımlar:\n"
        + "\n".join(equipment_lines)
        + f"\n\nToplam güç: {total}"
    )


# Secilen yol dosyaysa tek gorsel, klasorse desteklenen tum gorseller olarak listeler.
def list_images(path: Path) -> list[Path]:
    if path.is_file() and path.suffix.lower() in IMAGE_EXTS:
        return [path]
    if path.is_dir():
        return sorted(p for p in path.rglob("*") if p.is_file() and p.suffix.lower() in IMAGE_EXTS)
    return []


# Tkinter ana penceresi; klasor secme, model calistirma, tablo ve onizleme ekranlarini yonetir.
class WarshipRatingApp(tk.Tk):
    # Pencere durumunu, model referanslarini ve arayuz degiskenlerini hazirlar.
    def __init__(self) -> None:
        super().__init__()
        self.title("WarShip Rating Demo")
        self.geometry("1500x850")
        self.minsize(1100, 650)

        self.selected_path = tk.StringVar()
        self.status_text = tk.StringVar(value="Görsel veya klasör seç.")
        self.ship_model = None
        self.equipment_model = None
        self.queue: queue.Queue[tuple[str, object]] = queue.Queue()
        self.thumbnail_refs: list[ImageTk.PhotoImage] = []
        self.gallery_images: list[tuple[str, Image.Image]] = []
        self.worker_thread: threading.Thread | None = None
        self.viewer_window: tk.Toplevel | None = None
        self.viewer_canvas: tk.Canvas | None = None
        self.viewer_title_var = tk.StringVar()
        self.viewer_photo: ImageTk.PhotoImage | None = None
        self.viewer_index = 0
        self.viewer_zoom = 1.0
        self.data_row_count = 0

        self._build_ui()
        self.after(100, self._poll_queue)

    # Ust butonlari, durum yazisini, kaydirilabilir tablo alanini ve tablo basligini kurar.
    def _build_ui(self) -> None:
        top = ttk.Frame(self, padding=8)
        top.pack(fill="x")

        ttk.Button(top, text="Görsel Seç", command=self.choose_file).pack(side="left", padx=(0, 6))
        ttk.Button(top, text="Klasör Seç", command=self.choose_folder).pack(side="left", padx=(0, 6))
        ttk.Button(top, text="Çalıştır", command=self.run_predictions).pack(side="left", padx=(0, 10))

        path_entry = ttk.Entry(top, textvariable=self.selected_path)
        path_entry.pack(side="left", fill="x", expand=True)

        ttk.Label(self, textvariable=self.status_text, anchor="w", padding=(8, 2)).pack(fill="x")

        self.canvas = tk.Canvas(self, bg="#171a20", highlightthickness=0)
        scrollbar = ttk.Scrollbar(self, orient="vertical", command=self.canvas.yview)
        self.rows_frame = ttk.Frame(self.canvas)
        self.rows_frame.bind("<Configure>", lambda _event: self.canvas.configure(scrollregion=self.canvas.bbox("all")))
        self._configure_table_columns()
        self._build_table_header()
        self.rows_window = self.canvas.create_window((0, 0), window=self.rows_frame, anchor="nw")
        self.canvas.bind("<Configure>", self._resize_rows_frame)
        self.canvas.configure(yscrollcommand=scrollbar.set)
        self.canvas.pack(side="left", fill="both", expand=True)
        scrollbar.pack(side="right", fill="y")

    # Tablo sutunlarinin sabit genisliklerini ayarlar.
    def _configure_table_columns(self) -> None:
        widths = [IMAGE_COL_WIDTH, IMAGE_COL_WIDTH, IMAGE_COL_WIDTH, IMAGE_COL_WIDTH, SCORE_COL_WIDTH]
        for col, width in enumerate(widths):
            self.rows_frame.grid_columnconfigure(col, minsize=width, weight=0)

    # Tablodaki "Orijinal / Gemi Modeli / Donanim Modeli / Toplam Sonuc / Guc Puani" basliklarini cizer.
    def _build_table_header(self) -> None:
        for col, (title, width) in enumerate(
            [
                ("Orijinal", IMAGE_COL_WIDTH),
                ("Gemi Modeli", IMAGE_COL_WIDTH),
                ("Donanım Modeli", IMAGE_COL_WIDTH),
                ("Toplam Sonuç", IMAGE_COL_WIDTH),
                ("Güç Puanı", SCORE_COL_WIDTH),
            ]
        ):
            cell = tk.Frame(self.rows_frame, width=width, height=34, bg="#eef0f2")
            cell.grid(row=0, column=col, padx=4, pady=(4, 8), sticky="n")
            cell.grid_propagate(False)
            tk.Label(cell, text=title, anchor="center", font=("Segoe UI", 10, "bold"), bg="#eef0f2").pack(
                fill="both", expand=True
            )

    # Pencere genisleyince satir cercevesini tablo minimum genisligine gore ayarlar.
    def _resize_rows_frame(self, event) -> None:
        min_width = IMAGE_COL_WIDTH * 4 + SCORE_COL_WIDTH + 48
        self.canvas.itemconfigure(self.rows_window, width=max(event.width, min_width))

    # Tek bir gorsel secme penceresini acar ve secilen yolu kaydeder.
    def choose_file(self) -> None:
        path = filedialog.askopenfilename(
            title="Görsel seç",
            filetypes=[("Image files", "*.png *.jpg *.jpeg *.bmp *.webp"), ("All files", "*.*")],
        )
        if path:
            self.selected_path.set(path)

    # Bir klasor secme penceresini acar ve secilen klasor yolunu kaydeder.
    def choose_folder(self) -> None:
        path = filedialog.askdirectory(title="Görsel klasörü seç")
        if path:
            self.selected_path.set(path)

    # "Calistir" butonunun ana girisi; yol kontrolu yapar, gorselleri bulur ve arka plan is parcacigini baslatir.
    def run_predictions(self) -> None:
        if self.worker_thread and self.worker_thread.is_alive():
            messagebox.showinfo("Çalışıyor", "Mevcut işlem bitmeden yeni işlem başlatma.")
            return

        path_text = self.selected_path.get().strip()
        if not path_text:
            messagebox.showwarning("Eksik seçim", "Önce bir görsel veya klasör seç.")
            return

        source = Path(path_text)
        images = list_images(source)
        if not images:
            messagebox.showwarning("Görsel yok", "Seçilen yolda desteklenen görsel bulunamadı.")
            return

        self._clear_rows()
        self.status_text.set(f"{len(images)} görsel işleniyor...")
        self.worker_thread = threading.Thread(target=self._worker, args=(images,), daemon=True)
        self.worker_thread.start()

    # Gemi ve donanim YOLO modellerini ilk calismada diskten yukler, sonraki calismalarda ayni nesneleri kullanir.
    def _load_models(self):
        if self.ship_model is not None and self.equipment_model is not None:
            return

        if not SHIP_MODEL_PATH.exists():
            raise FileNotFoundError(f"Gemi modeli bulunamadı: {SHIP_MODEL_PATH}")
        if not EQUIPMENT_MODEL_PATH.exists():
            raise FileNotFoundError(f"Donanım modeli bulunamadı: {EQUIPMENT_MODEL_PATH}")

        from ultralytics import YOLO

        self.queue.put(("status", "Modeller yükleniyor..."))
        self.ship_model = YOLO(str(SHIP_MODEL_PATH))
        self.equipment_model = YOLO(str(EQUIPMENT_MODEL_PATH))

    # Tahminleri GUI'yi dondurmadan arka planda calistirir ve sonuclari queue ile ana pencereye yollar.
    def _worker(self, images: list[Path]) -> None:
        try:
            self._load_models()
            OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
            for index, image_path in enumerate(images, start=1):
                self.queue.put(("status", f"{index}/{len(images)} işleniyor: {image_path.name}"))
                processed = self._process_image(image_path)
                self.queue.put(("row", processed))
            self.queue.put(("status", f"Bitti. Sonuçlar: {OUTPUT_DIR}"))
        except Exception as exc:
            self.queue.put(("error", str(exc)))

    # Tek gorsel icin asil tahmin noktasi: iki modeli calistirir, kutulari cizer, puani hesaplar ve PNG olarak kaydeder.
    def _process_image(self, image_path: Path) -> ProcessedImage:
        original = Image.open(image_path).convert("RGB")
        ship_result = self.ship_model.predict(
            source=str(image_path), conf=SHIP_CONF, imgsz=IMGSZ, verbose=False
        )[0]
        equipment_result = self.equipment_model.predict(
            source=str(image_path), conf=EQUIPMENT_CONF, imgsz=IMGSZ, verbose=False
        )[0]

        ship_detections = detections_from_result(ship_result, self.ship_model.names)
        equipment_detections = detections_from_result(equipment_result, self.equipment_model.names)

        ship_image = draw_detections(original, ship_detections, SHIP_COLOR)
        equipment_image = draw_detections(
            original, equipment_detections, DEFAULT_EQUIPMENT_COLOR, EQUIPMENT_COLORS
        )
        combined = draw_detections(original, ship_detections, SHIP_COLOR)
        combined = draw_detections(combined, equipment_detections, DEFAULT_EQUIPMENT_COLOR, EQUIPMENT_COLORS)
        summary = build_score_summary(ship_detections, equipment_detections)

        safe_stem = image_path.stem.replace(" ", "_")
        ship_image.save(OUTPUT_DIR / f"{safe_stem}_ship.png")
        equipment_image.save(OUTPUT_DIR / f"{safe_stem}_equipment.png")
        combined.save(OUTPUT_DIR / f"{safe_stem}_combined.png")

        return ProcessedImage(
            source=image_path,
            original=original,
            ship_image=ship_image,
            equipment_image=equipment_image,
            combined_image=combined,
            summary=summary,
        )

    # Arka plandan gelen status/row/error mesajlarini ana Tkinter thread'inde isler.
    def _poll_queue(self) -> None:
        try:
            while True:
                kind, payload = self.queue.get_nowait()
                if kind == "status":
                    self.status_text.set(str(payload))
                elif kind == "row":
                    self._add_row(payload)
                elif kind == "error":
                    self.status_text.set("Hata oluştu.")
                    messagebox.showerror("Hata", str(payload))
        except queue.Empty:
            pass
        self.after(100, self._poll_queue)

    # Yeni calisma baslamadan once eski tablo satirlarini, thumbnail referanslarini ve onizleme penceresini temizler.
    def _clear_rows(self) -> None:
        for child in self.rows_frame.winfo_children():
            child.destroy()
        self._configure_table_columns()
        self._build_table_header()
        self.data_row_count = 0
        self.thumbnail_refs.clear()
        self.gallery_images.clear()
        if self.viewer_window is not None and self.viewer_window.winfo_exists():
            self.viewer_window.destroy()
        self.viewer_window = None
        self.viewer_canvas = None

    # Buyuk gorselden tabloya sigacak kucuk onizleme gorseli uretir.
    def _make_thumbnail(self, image: Image.Image) -> ImageTk.PhotoImage:
        thumb = image.copy()
        thumb.thumbnail(THUMBNAIL_SIZE, Image.Resampling.LANCZOS)
        photo = ImageTk.PhotoImage(thumb)
        self.thumbnail_refs.append(photo)
        return photo

    # Islenen gorselin orijinal, gemi, donanim, toplam sonuc ve puan hucrelerini tabloya ekler.
    def _add_row(self, item: ProcessedImage) -> None:
        row_index = self.data_row_count + 1

        image_items = [
            ("Orijinal", item.original),
            ("Gemi Modeli", item.ship_image),
            ("Donanım Modeli", item.equipment_image),
            ("Toplam Sonuç", item.combined_image),
        ]
        for col, (kind, image) in enumerate(image_items):
            cell = tk.Frame(self.rows_frame, width=IMAGE_COL_WIDTH, height=ROW_HEIGHT, bg="#f4f4f4")
            cell.grid(row=row_index, column=col, padx=4, pady=6, sticky="n")
            cell.grid_propagate(False)

            gallery_index = len(self.gallery_images)
            self.gallery_images.append((f"{item.source.name} - {kind}", image.copy()))
            photo = self._make_thumbnail(image)
            label = tk.Label(cell, image=photo, bg="#f4f4f4", cursor="hand2")
            label.place(relx=0.5, rely=0.5, anchor="center")
            label.bind("<Button-1>", lambda _event, idx=gallery_index: self._open_viewer(idx))

        text = f"{item.source.name}\n\n{item.summary}"
        score_cell = tk.Frame(self.rows_frame, width=SCORE_COL_WIDTH, height=ROW_HEIGHT, bg="#f4f4f4")
        score_cell.grid(row=row_index, column=4, padx=4, pady=6, sticky="n")
        score_cell.grid_propagate(False)
        tk.Label(score_cell, text=text, justify="left", anchor="nw", wraplength=SCORE_COL_WIDTH - 18, bg="#f4f4f4").pack(
            fill="both", expand=True
        )
        self.data_row_count += 1

    # Thumbnail tiklaninca buyuk gorsel onizleme penceresini acar veya var olan pencereyi gunceller.
    def _open_viewer(self, index: int) -> None:
        if not self.gallery_images:
            return

        self.viewer_index = max(0, min(index, len(self.gallery_images) - 1))
        if self.viewer_window is None or not self.viewer_window.winfo_exists():
            self.viewer_window = tk.Toplevel(self)
            self.viewer_window.title("Görsel Önizleme")
            self.viewer_window.geometry("1100x760")
            self.viewer_window.minsize(700, 500)

            toolbar = ttk.Frame(self.viewer_window, padding=6)
            toolbar.pack(fill="x")
            ttk.Button(toolbar, text="←", width=4, command=self._viewer_previous).pack(side="left", padx=(0, 4))
            ttk.Button(toolbar, text="→", width=4, command=self._viewer_next).pack(side="left", padx=(0, 10))
            ttk.Button(toolbar, text="Yaklaştır", command=lambda: self._viewer_zoom_by(1.25)).pack(
                side="left", padx=(0, 4)
            )
            ttk.Button(toolbar, text="Uzaklaştır", command=lambda: self._viewer_zoom_by(0.8)).pack(
                side="left", padx=(0, 4)
            )
            ttk.Button(toolbar, text="Sığdır", command=self._viewer_fit).pack(side="left", padx=(0, 10))
            ttk.Label(toolbar, textvariable=self.viewer_title_var, anchor="w").pack(side="left", fill="x", expand=True)

            frame = ttk.Frame(self.viewer_window)
            frame.pack(fill="both", expand=True)
            self.viewer_canvas = tk.Canvas(frame, bg="#10131a", highlightthickness=0)
            x_scroll = ttk.Scrollbar(frame, orient="horizontal", command=self.viewer_canvas.xview)
            y_scroll = ttk.Scrollbar(frame, orient="vertical", command=self.viewer_canvas.yview)
            self.viewer_canvas.configure(xscrollcommand=x_scroll.set, yscrollcommand=y_scroll.set)
            self.viewer_canvas.grid(row=0, column=0, sticky="nsew")
            y_scroll.grid(row=0, column=1, sticky="ns")
            x_scroll.grid(row=1, column=0, sticky="ew")
            frame.rowconfigure(0, weight=1)
            frame.columnconfigure(0, weight=1)

            self.viewer_window.bind("<Left>", lambda _event: self._viewer_previous())
            self.viewer_window.bind("<Right>", lambda _event: self._viewer_next())
            self.viewer_window.bind("<Escape>", lambda _event: self.viewer_window.destroy())
            self.viewer_window.bind("+", lambda _event: self._viewer_zoom_by(1.25))
            self.viewer_window.bind("-", lambda _event: self._viewer_zoom_by(0.8))
            self.viewer_window.bind("<MouseWheel>", self._viewer_mousewheel)
            self.viewer_window.bind("<Configure>", self._viewer_configured)
            self.viewer_window.protocol("WM_DELETE_WINDOW", self._close_viewer)

        self.viewer_zoom = 1.0
        self.viewer_window.after(80, self._viewer_fit)
        self.viewer_window.lift()
        self.viewer_window.focus_force()

    # Buyuk onizleme penceresini kapatir ve ilgili referanslari temizler.
    def _close_viewer(self) -> None:
        if self.viewer_window is not None and self.viewer_window.winfo_exists():
            self.viewer_window.destroy()
        self.viewer_window = None
        self.viewer_canvas = None
        self.viewer_photo = None

    # Onizleme galerisinde bir onceki gorsele gecer.
    def _viewer_previous(self) -> None:
        if not self.gallery_images:
            return
        self.viewer_index = (self.viewer_index - 1) % len(self.gallery_images)
        self._viewer_fit()

    # Onizleme galerisinde bir sonraki gorsele gecer.
    def _viewer_next(self) -> None:
        if not self.gallery_images:
            return
        self.viewer_index = (self.viewer_index + 1) % len(self.gallery_images)
        self._viewer_fit()

    # Onizleme gorselinin yakinlastirma oranini verilen carpana gore degistirir.
    def _viewer_zoom_by(self, factor: float) -> None:
        self.viewer_zoom = max(0.1, min(8.0, self.viewer_zoom * factor))
        self._update_viewer_image()

    # Gorseli mevcut onizleme canvas alanina sigacak sekilde otomatik olceklendirir.
    def _viewer_fit(self) -> None:
        if self.viewer_canvas is None or not self.gallery_images:
            return
        self.viewer_window.update_idletasks()
        _title, image = self.gallery_images[self.viewer_index]
        canvas_w = max(300, self.viewer_canvas.winfo_width())
        canvas_h = max(250, self.viewer_canvas.winfo_height())
        self.viewer_zoom = min(canvas_w / image.width, canvas_h / image.height) * 0.96
        self.viewer_zoom = max(0.1, min(3.0, self.viewer_zoom))
        self._update_viewer_image()

    # Fare tekerlegi ile onizleme gorselini yakinlastirir veya uzaklastirir.
    def _viewer_mousewheel(self, event) -> None:
        self._viewer_zoom_by(1.12 if event.delta > 0 else 0.89)

    # Onizleme penceresi boyut degistirdiginde gorseli yeniden sigdirir.
    def _viewer_configured(self, event) -> None:
        if event.widget == self.viewer_window and self.viewer_canvas is not None:
            self.viewer_window.after(120, self._viewer_fit)

    # Secili gorseli mevcut zoom ile yeniden boyutlandirip canvas uzerine cizer.
    def _update_viewer_image(self) -> None:
        if self.viewer_canvas is None or not self.gallery_images:
            return

        title, image = self.gallery_images[self.viewer_index]
        new_size = (
            max(1, int(image.width * self.viewer_zoom)),
            max(1, int(image.height * self.viewer_zoom)),
        )
        resized = image.resize(new_size, Image.Resampling.LANCZOS)
        self.viewer_photo = ImageTk.PhotoImage(resized)

        canvas_w = max(1, self.viewer_canvas.winfo_width())
        canvas_h = max(1, self.viewer_canvas.winfo_height())
        x = max(0, (canvas_w - new_size[0]) // 2)
        y = max(0, (canvas_h - new_size[1]) // 2)
        scroll_w = max(canvas_w, new_size[0])
        scroll_h = max(canvas_h, new_size[1])

        self.viewer_canvas.delete("all")
        self.viewer_canvas.create_image(x, y, image=self.viewer_photo, anchor="nw")
        self.viewer_canvas.configure(scrollregion=(0, 0, scroll_w, scroll_h))
        self.viewer_title_var.set(
            f"{self.viewer_index + 1}/{len(self.gallery_images)}  |  {title}  |  %{self.viewer_zoom * 100:.0f}"
        )


# Uygulamanin komut satirindan calistirildiginda acilan giris noktasi.
def main() -> None:
    app = WarshipRatingApp()
    app.mainloop()


if __name__ == "__main__":
    main()
