# WarShip Rating

Sentetik veriler üzerinde derin öğrenme ile **savaş gemisi tespiti, sınıflandırması** ve gemi üzerindeki **donanımların (silah sistemleri) tespiti** yapıp her gemiye sayısal bir **güç (rating) puanı** atayan sistem.

İki aşamalı bir YOLO hattı kullanır: (1) gemiyi tespit eden model, (2) gemi bölgesi içinde SAHI dilimlemesiyle küçük donanımları tespit eden model. Sonuçlar bir güç puanına dönüştürülür ve masaüstü arayüzde gösterilir.

---

## Proje Yapısı

```
WarShip_Rating/
├── README.md                 # bu dosya
├── requirements.txt          # Python bağımlılıkları
├── .gitignore
├── run_rating_gui.bat        # arayüzü başlatır (src/warship_rating/gui.py)
│
├── src/warship_rating/       # UYGULAMA + ÇIKARIM KÜTÜPHANESİ
│   ├── __init__.py
│   ├── gui.py                # Tkinter arayüzü (ana uygulama)
│   ├── two_stage_sahi.py     # iki aşamalı (gemi → SAHI donanım) çıkarım
│   ├── predict.py            # tek görsel/klasör hızlı tahmin
│   └── validate.py           # modeli test bölünmesinde doğrular (mAP)
│
├── scripts/                  # VERİ HATTI / YARDIMCI ARAÇLAR
│   ├── prepare_model1_dataset.py
│   ├── prepare_model2_dataset.py
│   ├── create_sliced_equipment_dataset.py
│   ├── build_centered_ship_dataset.ps1
│   ├── build_final_dataset.py     # kırpma + birleştirme (FINAL dataset üretimi)
│   ├── analyze_datasets.py        # sınıf dağılımı / kapsama analizi
│   ├── preview_crops.py           # kırpılmış örnek önizleme
│   └── inventory.py               # proje envanteri
│
├── unity/                    # SENTETİK VERİ ÜRETİMİ (C#)
│   ├── ShipEquipmentDatasetGenerator.cs
│   ├── ShipDatasetBatchRunner.cs
│   ├── TestImageGenerator.cs
│   └── scene_backups/
│
├── models/                   # MODEL AĞIRLIKLARI
│   ├── ship_detect_model/    # gemi modeli (GUI kullanır)
│   ├── equipment_model/      # donanım modeli (GUI kullanır; eski 18.05_donanim_model)
│   └── training/             # ham eğitim çıktıları (two_stage/validate kullanır)
│
├── datasets/                 # VERİ SETLERİ
│   ├── raw/                  # üretilmiş ham setler
│   │   ├── SavasGemisi_gemi_dataset/      (12.796 görsel)
│   │   ├── SavasGemisi_donanim_dataset/   (10.500 görsel)
│   │   ├── 12.05_gemi_dataset/
│   │   ├── Ship_Equipment_On_Ship_Dataset/
│   │   └── ship_400_selected_original/
│   ├── processed/           # türetilmiş/kırpılmış setler
│   │   ├── ship_400_centered_final/       (referans, %56,5 kapsama)
│   │   ├── SavasGemisi_gemi_dataset_cropped/
│   │   ├── 12.05_gemi_dataset_cropped/
│   │   └── FINAL_gemi_dataset/            (2000 görsel, sınıf-dengeli) ★
│   ├── test_images/         # gerçekçi + sentetik test görselleri
│   └── renders/             # 3B model render önizlemeleri
│
├── outputs/                  # çıkarım çıktıları (eski "runs")
│
├── docs/                     # RAPOR VE DÖKÜMANTASYON
│   ├── WarShip_Rating_Proje_Raporu.docx
│   ├── Sablon-Proje-Raporu.docx
│   ├── assets/              # rapor diyagramları (fig1-3, önizlemeler)
│   └── report_build/        # raporu üreten betikler (build_report.js, make_diagrams.py)
│
└── archive/                  # KULLANILMAYAN / DEBUG (silinmedi, incelenebilir)
    ├── debug_images/
    ├── logs/
    └── misc/                # .venv-1, __pycache__, node_modules, ~$ kilit dosyası
```

★ Eğitim için önerilen birincil set: `datasets/processed/FINAL_gemi_dataset`.

---

## Kurulum

```bash
python -m venv .venv
.venv\Scripts\activate         # Windows
pip install -r requirements.txt
```

## Kullanım

| Amaç | Komut |
|------|-------|
| Arayüzü başlat | `run_rating_gui.bat` veya `python src/warship_rating/gui.py` |
| İki aşamalı çıkarım | `python src/warship_rating/two_stage_sahi.py <gorsel.png>` |
| Hızlı tahmin | `python src/warship_rating/predict.py <gorsel_veya_klasor>` |
| Doğrulama (mAP) | `python src/warship_rating/validate.py` |
| FINAL dataset üret | `python scripts/build_final_dataset.py` |
| Dataset analizi | `python scripts/analyze_datasets.py` |

## Modeller

| Model | Sınıflar | mAP@0.5 |
|-------|----------|---------|
| Gemi (`models/ship_detect_model`) | HücumBot, Fırkateyn, Muhrip, UçakGemisi | 0.989 |
| Donanım (`models/equipment_model`) | ana_top, VLS, CIWS | 0.982 |

Her ikisi de YOLO26s, 640×640, 50 epoch.

## Güç Derecelendirme

Toplam güç = gemi taban puanı + tespit edilen donanım puanları.
Taban: HücumBot 100, Fırkateyn 220, Muhrip 320, UçakGemisi 500.
Donanım: ana_top 45, CIWS 65, VLS 80. *(Puanlar `gui.py` içinde yapılandırılabilir.)*
