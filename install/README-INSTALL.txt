Cable Tray Coloring - Revit 2025
================================

Isi paket
---------
  CableTrayColoring.addin        manifest add-in
  CableTrayColoring\             DLL + config default
  Install.ps1                    installer

Install cepat
-------------
1. Tutup Revit.
2. Klik kanan Install.ps1 -> Run with PowerShell
   atau dari terminal:
       powershell -ExecutionPolicy Bypass -File .\Install.ps1
3. Buka Revit 2025 -> tab "CT TOOLS".

Install manual
--------------
Copy "CableTrayColoring.addin" dan folder "CableTrayColoring" ke:
    %APPDATA%\Autodesk\Revit\Addins\2025

Struktur akhirnya:
    ...\Addins\2025\CableTrayColoring.addin
    ...\Addins\2025\CableTrayColoring\CableTrayColoring.dll
    ...\Addins\2025\CableTrayColoring\config.default.json

Uninstall
---------
    powershell -ExecutionPolicy Bypass -File .\Install.ps1 -Uninstall

Kalau DLL diblokir Windows
--------------------------
DLL hasil download dari internet kadang ditandai "blocked" dan Revit
menolak me-load-nya tanpa pesan yang jelas. Unblock dulu:

    Get-ChildItem -Recurse *.dll | Unblock-File

Config
------
Urutan pencarian config saat add-in start:
  1. environment variable CT_COLORING_CONFIG (path lengkap ke config.json)
  2. %APPDATA%\CableTrayColoring\config.json
  3. config.default.json di samping DLL (dicopy ke nomor 2 saat pertama jalan)

Untuk satu standar warna se-tim: taruh config.json di folder jaringan,
lalu set CT_COLORING_CONFIG di semua PC.
