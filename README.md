# Cable Tray Coloring — add-in Revit 2025

Add-in C# untuk pewarnaan cable tray yang **konsisten dari Revit sampai ke IFC dan
Navisworks**. DLL-nya di-build di GitHub Actions, jadi tidak perlu Visual Studio
untuk mendapatkan file yang siap dipasang.

Dasar rancangannya ada di `docs/CATATAN-COLORING-CABLE-TRAY.md`.

---

## Masalah yang diselesaikan

Warna cable tray hidup di tiga tempat yang tidak saling tahu:

| Tempat | Mekanisme | Ikut export? |
|---|---|---|
| View Revit | View Filter + Override Graphics | tidak |
| IFC | Material (**shading** color) | ya |
| Navisworks NWC | Material Revit / Appearance Profiler | ya |

Override dari View Filter **tidak pernah ikut export**. Dan karena cable tray
tidak punya MEP System seperti pipe/duct, pewarnaannya harus digantung ke
parameter lain — di sini disebut **driver parameter** (default `Comments`).

Add-in ini memakai satu `config.json` sebagai sumber kebenaran, lalu men-generate
keempat output dari sana:

```
config.json  (driver value -> warna)
     |
     +--> View Filter + Override        --> tampilan Revit
     +--> Material (shading color)      --> IFC + NWC
     +--> IfcSingleMaterialOverride     --> IFC
     +--> Search Set XML                --> Navisworks
```

---

## Ambil DLL hasil build

### Dari GitHub Actions (setiap push)

1. Buka tab **Actions** di repo ini.
2. Pilih run **build** yang terbaru dan hijau.
3. Download artifact **CableTrayColoring-Revit2025**.
4. Ekstrak, lalu jalankan `Install.ps1` (lihat di bawah).

Artifact berisi:

```
CableTrayColoring.addin
CableTrayColoring/CableTrayColoring.dll
CableTrayColoring/config.default.json
Install.ps1
README-INSTALL.txt
```

### Dari Releases (versi bertanda)

Push tag `v*` — workflow otomatis membuat GitHub Release berisi
`CableTrayColoring-Revit2025.zip`:

```bash
git tag v1.0.0
git push origin v1.0.0
```

### Build sendiri

```bash
dotnet build src/CableTrayColoring/CableTrayColoring.csproj -c Release
```

Tidak perlu Revit terpasang: RevitAPI.dll dan RevitAPIUI.dll diambil sebagai
reference-only dari NuGet (`Nice3point.Revit.Api.*` 2025.0.2) dan tidak ikut
ter-copy ke output.

---

## Install

Tutup Revit dulu, lalu:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

Atau manual — copy `CableTrayColoring.addin` dan folder `CableTrayColoring` ke:

```
%APPDATA%\Autodesk\Revit\Addins\2025
```

Buka Revit 2025 → tab **CT TOOLS**.

> DLL hasil download dari internet kadang ditandai "blocked" oleh Windows dan
> Revit menolak me-load-nya tanpa pesan yang jelas. Kalau tab tidak muncul:
> `Get-ChildItem -Recurse *.dll | Unblock-File`

Uninstall: `.\Install.ps1 -Uninstall`

---

## Ribbon

```
Tab: CT TOOLS

FILTER
  New Filter        dialog utama - rule, kategori, warna, target, nama otomatis
  Presets      v    terapkan satu preset config ke view template aktif
  Deploy Standard   generate SEMUA filter dari config sekaligus
  Manage            lihat / pasang / lepas / hapus filter

TAG
  Paint Run         klik 1 tray -> seluruh run + fitting ikut ter-tag (mode brush)
  Tag Selection     isi driver di elemen terpilih
  Eyedropper        ambil nilai dari elemen lain

SYNC EXPORT
  Pre-flight        validasi sebelum export
  Bind Parameter    bind IfcSingleMaterialOverride sebagai parameter INSTANCE
  Sync IFC          driver -> material (shading color) + IfcSingleMaterialOverride
  Navis Sets        generate Search Set XML + daftar warna Appearance Profiler
  Audit             cek untagged & fitting nyasar, bisa inherit dari tetangga

CONFIG
  Edit Config       buka config.json di editor
  Reload Config     muat ulang tanpa restart Revit
```

---

## Alur kerja yang disarankan

**Proyek baru, sekali setup:**

1. `Edit Config` — sesuaikan `prefix` dan daftar `presets` dengan standar kantor.
2. `Deploy Standard` — pilih view template tujuan. Semua filter dibuat dan dipasang.
3. `Bind Parameter` — `IfcSingleMaterialOverride` ter-bind instance ke kategori target.

**Harian:**

4. `Paint Run` — klik tray, seluruh run termasuk fitting ikut ter-tag. Esc untuk berhenti.
5. `Audit` — cek yang bolong; tombol *Inherit* mengisi fitting dari tetangganya.

**Sebelum export:**

6. `Pre-flight` — perbaiki semua `[FAIL]`.
7. `Sync IFC` — material dibuat dengan shading color yang benar, override ditulis.
8. `Navis Sets` — XML + CSV untuk Navisworks.

---

## config.json

Urutan pencarian saat add-in start:

1. environment variable `CT_COLORING_CONFIG` (path lengkap — untuk config bersama satu tim)
2. `%APPDATA%\CableTrayColoring\config.json`
3. `config.default.json` di samping DLL — dicopy ke nomor 2 saat pertama jalan

```json
{
  "namePattern": "{prefix}_E_ServiceType_{service}_{cats}",
  "prefix": "PRJ",
  "driverParameter": "Comments",
  "defaultOperator": "equals",
  "defaultCategories": ["CableTray", "CableTrayFitting"],
  "ifcOverrideParameter": "IfcSingleMaterialOverride",
  "upperCaseMaterialNames": true,
  "presets": [
    {
      "service": "LowVoltage",
      "value": "LV LADDER",
      "material": "CT_LV",
      "lineColor": [0, 0, 255],
      "surfaceColor": [0, 0, 255],
      "linePattern": "Solid",
      "transparency": 0
    }
  ],
  "fallback": { "material": "CT_UNASSIGNED", "lineColor": [128, 128, 128] },
  "autoRules": [
    { "basis": "TypeName", "contains": "LADDER", "assign": "LV LADDER" }
  ]
}
```

Token untuk `namePattern`: `{prefix}` `{service}` `{value}` `{driver}` `{cats}`.

Token kategori yang dikenal: `CableTray`, `CableTrayFitting`, `Conduit`,
`ConduitFitting`.

> Nama filter default mengandung "ServiceType" padahal rule-nya memakai
> `Comments`. Itu mengikuti konvensi yang sudah ada. Kalau ingin namanya akurat,
> pakai token `{driver}` di `namePattern`.

Setelah mengubah config, klik **Reload Config**. Satu pengecualian: **jumlah
tombol di pulldown Presets ditentukan saat Revit start** — kalau kamu menambah
preset baru, restart Revit supaya tombolnya muncul. `New Filter` dan
`Deploy Standard` selalu memakai config terbaru.

---

## Keputusan desain yang perlu diketahui

**Driver parameter default `Comments`.** Built-in, langsung jalan, template lama
kompatibel. Risikonya: orang lain bisa menimpanya untuk catatan bebas dan filter
mati tanpa jejak. Jangka panjang, ganti `driverParameter` ke shared parameter
sendiri (mis. `CT_Service`) — `Bind Parameter` akan otomatis membuat dan
mem-bind-nya sebagai instance parameter.

**Hanya parameter instance yang ditulis.** `Service Type` di banyak template
ternyata *type* parameter; menulis ke sana membuat satu Paint Run mengubah semua
tray bertipe sama di seluruh proyek. Add-in ini menolak menulis ke type
parameter, dan Pre-flight melaporkannya sebagai `[FAIL]`.

**Semua operasi idempotent.** Filter dan material dicari by name dulu, jadi tidak
pernah muncul `CT_LV 1`, `CT_LV 2`. Aman dijalankan berulang.

**Target ke View Template, bukan view aktif.** Filter di template menyebar
otomatis. Kalau `Filters` di-uncheck di Manage View Templates, filter dibuat tapi
view tidak berubah — add-in mendeteksi ini
(`GetNonControlledTemplateParameterIds`) dan memberi peringatan.

**Shading color, bukan appearance.** IFC membaca `Material.Color`. `Sync IFC`
juga mematikan `UseRenderAppearanceForShading`, karena kalau opsi itu aktif Revit
mengabaikan shading color dan hasil export tetap abu-abu.

**Nama material di-UPPERCASE.** `IfcSingleMaterialOverride` mencocokkan nama
material secara case-sensitive. Normalisasi mencegah override yang "tidak
nyambung". Atur lewat `upperCaseMaterialNames`.

**Fitting lewat BFS connector.** Paint Run menelusuri run lewat
`ConnectorManager`, jadi elbow dan tee ikut ter-tag secara struktural — bukan
karena diklik satu-satu. Ini akar penyebab "tray berwarna, elbow abu-abu".

**Operator filter hanya operator teks.** `equals`, `does not equal`, `contains`,
`does not contain`, `begins with`, `ends with`, `has a value`, `has no value`.
Driver parameter selalu Text, dan overload numerik di Revit API berubah beberapa
kali antar versi. Overload `CreateEqualsRule(paramId, value, caseSensitive)`
sudah dihapus — rule string sekarang case-insensitive.

---

## Batasan yang diketahui

**Search Set XML Navisworks butuh verifikasi sekali per versi.** Navisworks
mencocokkan property lewat atribut `internal=`, dan nama internal untuk parameter
Revit berbeda antar versi Navisworks. Default di config memakai
`LcRevitData_Element` untuk tab property. Kalau set hasil import kosong:

1. Buat satu search set manual di Navisworks.
2. Sets → export XML-nya.
3. Salin nilai `internal=` ke bagian `navisworks` di `config.json`.

CSV yang dihasilkan berdampingan dengan XML tidak terpengaruh masalah ini — isinya
nama set, nilai driver, dan RGB, siap diketik ke Appearance Profiler lalu disimpan
sebagai `.dat` yang reusable.

**Kondisi kategori di search set hanya ditulis kalau target cuma satu kategori.**
Satu `findspec` Navisworks tidak bisa meng-OR beberapa kategori sekaligus, jadi
untuk tray + fitting penyaring utamanya adalah nilai driver.

**Setting di dialog export tidak bisa diubah dari API.** Pre-flight
memunculkannya sebagai pengingat manual (baris `[ -- ]`): uncheck *Try and find
missing materials*, set *Convert element parameters = All*, dan periksa opsi
*Export only elements visible in view*.

---

## Struktur repo

```
src/CableTrayColoring/
  CtApplication.cs          IExternalApplication - ribbon CT TOOLS
  IconFactory.cs            ikon ribbon digambar saat runtime
  Configuration/            model + loader config.json
  Core/                     filter, material, driver, BFS run, audit, pre-flight, export
  UI/                       dialog WPF (dibangun dari kode, bukan XAML)
  Commands/                 IExternalCommand per tombol
  Resources/config.default.json
install/                    Install.ps1 + panduan
.github/workflows/build.yml  build DLL + artifact + release
docs/                       catatan rancangan
```

Target build: `net8.0-windows` (Revit 2025 memakai .NET 8).

UI dibangun programmatically, bukan XAML — supaya setiap referensi kontrol dicek
compiler, bukan baru meledak saat runtime di dalam Revit.
