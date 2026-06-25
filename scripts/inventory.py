# -*- coding: utf-8 -*-
"""Proje envanteri: ust seviye girdiler, boyut, tip, .py bagimliliklari, path referanslari."""
import os, re, ast
from pathlib import Path
from collections import defaultdict

ROOT = Path(r"D:\WarShip_Rating")
SKIP_SCAN = {".venv", ".venv-1", "__pycache__", "node_modules", ".git"}

def dsize(p: Path):
    t = 0; n = 0
    for dp, dn, fn in os.walk(p):
        dn[:] = [d for d in dn if d not in SKIP_SCAN]
        for f in fn:
            try:
                t += (Path(dp)/f).stat().st_size; n += 1
            except OSError:
                pass
    return t, n

def human(b):
    for u in ["B","KB","MB","GB"]:
        if b < 1024: return f"{b:.0f}{u}"
        b /= 1024
    return f"{b:.1f}TB"

print("===== UST SEVIYE GIRDILER =====")
entries = sorted(ROOT.iterdir(), key=lambda p: p.name.lower())
for p in entries:
    if p.is_dir():
        s, n = dsize(p)
        print(f"[DIR ] {p.name:<38} {human(s):>9} | {n} dosya")
    else:
        print(f"[FILE] {p.name:<38} {human(p.stat().st_size):>9} | {p.suffix}")

print("\n===== KOK SEVIYE .py / .bat / .ps1 / .cs =====")
roots = [p for p in entries if p.is_file() and p.suffix in {".py",".bat",".ps1",".cs"}]
for p in roots:
    print(" -", p.name)

print("\n===== .py IMPORT GRAFI (yerel modul bagimliliklari) =====")
pyfiles = [p for p in ROOT.iterdir() if p.is_file() and p.suffix == ".py"]
local_mods = {p.stem for p in pyfiles}
imported = defaultdict(set)
for p in pyfiles:
    try:
        tree = ast.parse(p.read_text(encoding="utf-8", errors="ignore"))
    except SyntaxError:
        continue
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            for a in node.names:
                if a.name.split(".")[0] in local_mods: imported[a.name.split(".")[0]].add(p.stem)
        elif isinstance(node, ast.ImportFrom) and node.module:
            base = node.module.split(".")[0]
            if base in local_mods: imported[base].add(p.stem)
for p in pyfiles:
    who = imported.get(p.stem)
    tag = "ENTRY/standalone" if not who else f"imported by: {sorted(who)}"
    print(f" - {p.name:<34} {tag}")

print("\n===== KOD ICINDE GECEN KLASOR/MODEL/DATASET REFERANSLARI =====")
ref_targets = [d.name for d in entries if d.is_dir()]
refmap = defaultdict(set)
scan_files = roots + [ROOT/"warship_rating_gui.py"]
for p in roots:
    txt = p.read_text(encoding="utf-8", errors="ignore")
    for t in ref_targets:
        if t in txt:
            refmap[t].add(p.name)
for t in sorted(ref_targets):
    if refmap.get(t):
        print(f" - {t:<38} <- {sorted(refmap[t])}")
print("\n(referans verilmeyen klasorler ayrica listelenecek)")
unref = [t for t in ref_targets if not refmap.get(t) and t not in SKIP_SCAN]
print("KOD'DA ADI GECMEYEN KLASORLER:", unref)
