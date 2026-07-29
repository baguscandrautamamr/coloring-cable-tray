# Catatan Coloring Cable Tray — Revit → IFC → Navisworks

> Dokumen kerja. Berisi konsep, jebakan teknis, dan rancangan add-in untuk pewarnaan cable tray yang konsisten dari Revit sampai ke hasil export.

---

## 1. Masalah Inti

Warna cable tray hidup di **tiga tempat yang tidak saling tahu**:

| Tempat | Mekanisme | Ikut export? |
|---|---|---|
| Revit view | View Filter + Override Graphics | ❌ Tidak |
| IFC | Material (shading color) | ✅ Ya |
| Navisworks (NWC) | Material Revit / Appearance Profiler | ✅ Ya (via material) |

**Fakta yang harus dipegang:**

- Color override dari View Filter **tidak dipertahankan** saat export ke NWC. Navisworks membaca material Revit, bukan override.
- Di IFC juga sama: override tidak terbawa, hasil export jadi abu-abu semua.
- Warna di IFC berasal dari **shading color** material, bukan appearance/render asset.

**Masalah tambahan khusus tray:**

Cable tray dan conduit **tidak punya MEP System** seperti pipe/duct. Jadi tidak ada parameter System yang bisa dijadikan pegangan untuk assign material per sistem. Itu sebabnya pewarnaan tray harus digantung ke parameter lain (Comments / Service Type / shared parameter custom).

---

## 2. Arsitektur: Satu Driver, Tiga Output

```
config.json  (driver value → warna)
     │
     ├──► View Filter + Override        ──► tampilan Revit
     ├──► Material (shading color)      ──► IFC + NWC
     ├──► IfcSingleMaterialOverride     ──► IFC
     └──► Search Set XML                ──► Navisworks
```

Prinsip: **satu file config jadi satu sumber kebenaran.** Ganti standar warna = edit satu file, lalu re-deploy. Tidak ada lagi edit tiga tempat.

---

## 3. Pilihan Driver Parameter

| Opsi | Kelebihan | Risiko |
|---|---|---|
| `Comments` | Built-in, langsung jalan, template lama kompatibel | Dipakai orang lain untuk catatan bebas → filter mati tanpa jejak |
| `Service Type` | Semantiknya benar | **Cek dulu instance vs type!** Kalau type parameter, paint-per-run akan mengubah seluruh proyek |
| Shared param `CT_Service` | Dijamin instance, kontrol penuh, portable ke kategori lain | Harus di-bind per proyek (bisa diotomasi) |

### Rekomendasi

Jangka pendek: **tetap pakai `Comments`** supaya template existing langsung jalan.

Jangka panjang: migrasi ke shared parameter `CT_Service` (Text, **Instance**, group Electrical). Sediakan tombol **Migrate** yang menyalin `Comments` → `CT_Service` lalu update rule filter.

### ⚠️ Cek wajib sebelum coding

Verifikasi `Service Type` di model: **instance atau type parameter?** Kalau type parameter dan dipakai sebagai driver Paint Run, mewarnai satu run akan mengubah semua tray bertipe sama di seluruh proyek. Ini kerusakan senyap yang baru ketahuan belakangan.

---

## 4. Mapping Warna (3 Sistem)

Contoh minimal. Sesuaikan dengan standar kantor.

| Driver Value | Service | Warna | RGB | Pakai untuk |
|---|---|---|---|---|
| `LV LADDER` | LowVoltage | Biru | 0, 0, 255 | Feeder, distribusi LV |
| `HV LADDER` | HighVoltage | Magenta | 255, 0, 255 | MV/HV |
| `LIGHTING TRAY` | Lighting | Ungu | 128, 0, 255 | Instalasi penerangan |

Bisa diperluas: `ELV TRAY` (data/CCTV/BAS), `FIRE TRAY` (fire alarm).

**Konvensi nama filter** (pola existing, prefix disesuaikan per proyek):

```
<PREFIX>_E_ServiceType_<Service>_CableTrays_Fittings
```

Contoh: `<PREFIX>_E_ServiceType_LowVoltage_CableTrays_Fittings`

> Catatan: nama mengandung "ServiceType" tapi rule-nya pakai `Comments`. Bukan bug, tapi membingungkan orang lain yang buka model. Kalau nama di-generate dari config, pakai token `{driver}` supaya akurat — atau biarkan sampai migrasi ke `CT_Service` selesai.

---

## 5. Cara Cepat di Revit (tanpa add-in)

Langkah manual yang sekarang memakan waktu:

1. Buka View Template → Visibility/Graphic Overrides
2. Tab **Filters** → **Edit/New...**
3. New filter → beri nama panjang sesuai konvensi
4. Pilih Categories: `Cable Trays` + `Cable Tray Fittings`
5. Add Rule: `Comments` `equals` `LV LADDER`
6. OK → kembali ke daftar filter → **Add** filter ke view
7. Klik kolom Lines → **Line Graphics** → Pattern `Solid`, Color `Blue`
8. OK → OK → OK

**Delapan tahap, sekitar 15+ klik, per satu warna.** Untuk 6 sistem × beberapa template lantai, ini bisa setengah jam per proyek.

### Trik manual yang tetap berguna

- **Target ke View Template, bukan view aktif.** Filter di template otomatis menyebar ke semua view yang memakai template itu.
- Pastikan `Filters` **dicentang** (dikontrol) di Manage View Templates. Kalau di-uncheck, filter tidak akan menyebar dan kamu akan bingung kenapa view tidak berubah.
- **Transfer Project Standards** → View Filters, untuk memindahkan filter ke proyek baru.
- Isi `Comments` massal lewat schedule (Cable Tray Schedule + kolom Comments) — lebih cepat dari Properties satu-satu.

---

## 6. Setup untuk IFC

### Langkah

1. Buat material per service: `CT_POWER`, `CT_ELV`, `CT_FIRE`, dst.
2. **Set Shading color** (Graphics tab), bukan hanya Appearance. IFC baca shading color.
3. Buat shared parameter **`IfcSingleMaterialOverride`**
   - Type: Text
   - Binding: **Instance**
   - Categories: `Cable Trays` + `Cable Tray Fittings` (+ Conduits kalau perlu)
4. Isi nilainya dengan **nama material persis** (case-sensitive).

Tanpa langkah ini, export IFC dijamin abu-abu karena tidak ada material yang menempel langsung ke elemen.

### Setting export

- Update IFC Exporter dari Autodesk App Store (versi bawaan Revit sering lebih tua).
- Perhatikan opsi "Export only elements visible in view" — pastikan sesuai maksud.
- Object Styles → Cable Trays punya kolom Material, tapi itu **satu warna untuk seluruh kategori**. Isi dengan abu-abu netral sebagai fallback, supaya elemen yang belum di-tag langsung kelihatan.

---

## 7. Setup untuk Navisworks

Karena override tidak terbawa, jalurnya lewat **property**:

1. Export NWC dengan **Convert element parameters = All** (atau minimal Elements), supaya `Comments` terbaca di Navisworks.
2. Di Navisworks Manage: buat **Search Set** — Category `Cable Trays`, Property `Comments` = `LV LADDER`.
3. **Appearance Profiler** → assign warna per Search Set.
4. **Save profile sebagai `.dat`** → reusable untuk semua proyek berikutnya.

Sekali bikin `.dat`, seumur hidup pakai. Search Set bisa diimpor dari XML, jadi bagian membosankannya bisa di-generate oleh add-in.

### Setting yang wajib

- Export → NWC → Navisworks settings → File Readers → Revit → **uncheck "Try and find missing materials"**. Kalau tidak, material bisa tertukar sendiri saat export.
- Kalau append IFC ke Navisworks: centang **"Revit IFC"** di File → Options → File Readers → IFC.

### Shortcut darurat

Export **DWF** dari 3D view lalu append ke Navisworks — override warna **terbawa**. Properti elemennya berbeda dari NWC, jadi:

- ✅ Bagus untuk presentasi / koordinasi visual cepat
- ❌ Jangan untuk clash detection atau apapun yang butuh data lengkap

---

## 8. Rancangan Add-in

### Ribbon

```
Tab: [CT TOOLS]

Panel 1: FILTER
  ├─ [New Filter]        dialog utama, satu form untuk semua
  ├─ [Presets]      ▼    LV LADDER / HV / Lighting / ELV ...
  ├─ [Deploy Standard]   generate SEMUA filter dari config sekaligus
  └─ [Manage]            lihat / edit / hapus filter CT

Panel 2: TAG
  ├─ [Paint Run]    ▼    klik 1 tray → isi driver seluruh run + fitting
  ├─ [Tag Selection]     isi driver elemen terpilih
  └─ [Eyedropper]        ambil nilai dari elemen lain

Panel 3: SYNC EXPORT
  ├─ [Pre-flight]        validasi sebelum export
  ├─ [Sync IFC]          driver → material + IfcSingleMaterialOverride
  ├─ [Navis Sets]        generate Search Set XML
  └─ [Audit]             cek untagged & fitting nyasar
```

### Dialog "New Filter"

```
┌─ New Cable Tray Filter ──────────────────────────────┐
│  Preset:   [ LV LADDER              ▼ ] [Save as...] │
│                                                      │
│  ── RULE ───────────────────────────────────────     │
│  Parameter: [ Comments               ▼ ]             │
│  Operator:  [ equals                 ▼ ]             │
│  Value:     [ LV LADDER                    ]         │
│             [+ Add Rule]   Logic: (•) AND ( ) OR     │
│                                                      │
│  ── CATEGORIES ─────────────────────────────────     │
│  [x] Cable Trays          [ ] Conduits               │
│  [x] Cable Tray Fittings  [ ] Conduit Fittings       │
│                                                      │
│  ── GRAPHICS ───────────────────────────────────     │
│  Lines:    [x] Color [■ Blue ] Pattern [Solid  ▼]    │
│  Surface:  [ ] Color [■      ] Pattern [Solid  ▼]    │
│  Transparency: [ 0 ] %      Halftone: [ ]            │
│                                                      │
│  ── TARGET ─────────────────────────────────────     │
│  (•) View Template: <template view aktif>       ▼    │
│  ( ) Active view only                                │
│  [x] Also apply to other templates: [Select... 3]    │
│                                                      │
│  ── NAME ───────────────────────────────────────     │
│  Auto: <PREFIX>_E_ServiceType_LowVoltage_CableTr...  │
│  [ ] Override name: [                           ]    │
│                                                      │
│  [x] Tag current selection with this value (42 el.)  │
│                                                      │
│             [ Create ] [ Create & New ] [ Cancel ]   │
└──────────────────────────────────────────────────────┘
```

**Tiga hal yang bikin ini lebih cepat dari dialog native:**

1. **Target = View Template langsung.** Dropdown otomatis terisi template view aktif. Tidak perlu buka Manage View Templates. Checkbox "other templates" untuk deploy sekaligus ke template lantai lain.
2. **Nama auto-generate** dari pola di config. Nama terpanjang dan paling rawan typo justru yang paling menghemat waktu kalau diotomasi.
3. **"Create & New"** tidak menutup dialog. Bikin 6 filter berturut-turut tanpa keluar-masuk.

---

## 9. Config JSON

```json
{
  "namePattern": "{prefix}_E_ServiceType_{service}_{cats}",
  "prefix": "PRJ",
  "driverParameter": "Comments",
  "defaultOperator": "equals",
  "defaultCategories": ["CableTray", "CableTrayFitting"],
  "presets": [
    {
      "service": "LowVoltage",
      "value": "LV LADDER",
      "material": "CT_LV",
      "lineColor": [0, 0, 255],
      "linePattern": "Solid",
      "surfaceColor": null,
      "transparency": 0
    },
    {
      "service": "HighVoltage",
      "value": "HV LADDER",
      "material": "CT_HV",
      "lineColor": [255, 0, 255],
      "linePattern": "Solid"
    },
    {
      "service": "Lighting",
      "value": "LIGHTING TRAY",
      "material": "CT_LIGHTING",
      "lineColor": [128, 0, 255],
      "linePattern": "Solid"
    }
  ],
  "fallback": {
    "material": "CT_UNASSIGNED",
    "lineColor": [128, 128, 128]
  },
  "autoRules": [
    { "basis": "TypeName", "contains": "LADDER", "assign": "LV LADDER" },
    { "basis": "Offset", "min": 3700, "max": 3900, "assign": "LV LADDER" }
  ]
}
```

Simpan di folder jaringan supaya satu tim pakai standar sama.

**Deploy Standard** = satu tombol, semua filter di config dibuat dan dipasang ke template terpilih. Proyek baru: 1 klik.

---

## 10. Snippet API Inti

### Menargetkan View Template

```csharp
// View template adalah View juga
View target = doc.GetElement(activeView.ViewTemplateId) as View;
if (target == null) target = activeView;   // fallback: view tanpa template

// PENTING: cek Filters dikontrol template, bukan di-exclude
var nonControlled = target.GetNonControlledTemplateParameterIds();
var filtersParam = new ElementId(BuiltInParameter.VIS_GRAPHICS_FILTERS);
if (nonControlled.Contains(filtersParam)) {
    // warning: filter tidak akan menyebar ke view
}
```

Ini penyebab kebingungan klasik: filter sudah dibuat tapi view tidak berubah, karena `VIS_GRAPHICS_FILTERS` di-uncheck di template.

### Buat filter (idempotent)

```csharp
// Reuse kalau sudah ada — jangan bikin duplikat "... 1", "... 2"
var existing = new FilteredElementCollector(doc)
    .OfClass(typeof(ParameterFilterElement))
    .Cast<ParameterFilterElement>()
    .FirstOrDefault(f => f.Name == filterName);

ParameterFilterElement pfe = existing;
if (pfe == null)
    pfe = ParameterFilterElement.Create(doc, filterName, catIds);

pfe.SetCategories(catIds);
pfe.SetElementFilter(new ElementParameterFilter(rules));

if (!target.GetFilters().Contains(pfe.Id))
    target.AddFilter(pfe.Id);

target.SetFilterOverrides(pfe.Id, ogs);
target.SetFilterVisibility(pfe.Id, true);
```

### Override Graphics

```csharp
var ogs = new OverrideGraphicSettings();

ogs.SetProjectionLineColor(new Color(0, 0, 255));
ogs.SetProjectionLinePatternId(linePatternId);   // "Solid"

// opsional — surface fill
var solid = FillPatternElement.GetFillPatternElementByName(
    doc, FillPatternTarget.Drafting, "Solid fill");
ogs.SetSurfaceForegroundPatternId(solid.Id);
ogs.SetSurfaceForegroundPatternColor(new Color(0, 0, 255));
ogs.SetSurfaceTransparency(0);
```

### Material

```csharp
var matId = Material.Create(doc, "CT_LV");
var mat = doc.GetElement(matId) as Material;
mat.Color = new Color(0, 0, 255);   // shading color ← ini yang dibaca IFC
mat.Transparency = 0;

// tulis override
elem.LookupParameter("IfcSingleMaterialOverride")?.Set("CT_LV");
```

### Paint Run — BFS lewat connector

```csharp
var queue = new Queue<ElementId>();
var visited = new HashSet<ElementId>();
queue.Enqueue(seedId);

while (queue.Count > 0) {
    var id = queue.Dequeue();
    if (!visited.Add(id)) continue;

    var e = doc.GetElement(id);
    SetDriver(e, driverValue);

    var cm = GetConnectorManager(e);
    if (cm == null) continue;

    foreach (Connector c in cm.Connectors)
        foreach (Connector r in c.AllRefs)
            if (r.Owner != null && IsTargetCategory(r.Owner))
                queue.Enqueue(r.Owner.Id);
}
```

Ini yang menyelesaikan masalah "fitting abu-abu" secara struktural — fitting ikut lewat connector, tidak perlu di-tag manual.

**Mode brush:** setelah selesai satu run, jangan keluar dari command. Loop `PickObject` sampai user tekan Esc. Klik-klik-klik tanpa panggil command berulang.

### Mapping Operator → API

| Dropdown | Factory method |
|---|---|
| equals | `CreateEqualsRule` |
| does not equal | `CreateNotEqualsRule` |
| contains | `CreateContainsRule` |
| does not contain | `CreateNotContainsRule` |
| begins with | `CreateBeginsWithRule` |
| ends with | `CreateEndsWithRule` |
| is greater than | `CreateGreaterRule` |
| is less than | `CreateLessRule` |
| has a value | `CreateHasValueParameterRule` |
| has no value | `CreateHasNoValueParameterRule` |

Isi dropdown secara **dinamis** berdasarkan tipe parameter terpilih. Kalau user pilih parameter numerik (misal Width), operator string seperti "contains" harus hilang.

---

## 11. Pre-flight Checklist (sebelum Export)

Jalankan ini supaya tidak kejadian "sudah export 400 MB, ternyata abu-abu semua".

- [ ] Shared param `IfcSingleMaterialOverride` ter-bind ke semua kategori target
- [ ] Semua material di config ada di model
- [ ] **Shading color** material cocok dengan config (bukan cuma appearance)
- [ ] Tidak ada elemen tanpa nilai driver (kalau ada → jumlah berapa?)
- [ ] Fitting sudah ikut ter-tag (bukan hanya segment)
- [ ] "Try and find missing materials" **unchecked** di NWC settings
- [ ] Convert element parameters = All di NWC settings
- [ ] IFC Export Setup: opsi visible-in-view sesuai maksud
- [ ] `VIS_GRAPHICS_FILTERS` dikontrol oleh template (bukan excluded)

---

## 12. Jebakan Teknis

| Jebakan | Akibat | Solusi |
|---|---|---|
| Fitting tidak di-tag | Tray berwarna, elbow/tee abu-abu | Paint Run (BFS) atau opsi "inherit dari tray terdekat" |
| Nama material case-sensitive | `IfcSingleMaterialOverride` tidak nyambung | Normalisasi ke UPPERCASE di config dan saat tulis |
| Tool tidak idempotent | Material/filter duplikat: `CT_LV`, `CT_LV 1`, `CT_LV 2` | Selalu cari by name dulu, reuse kalau ada |
| Filters excluded di template | Filter dibuat tapi view tidak berubah | Cek `GetNonControlledTemplateParameterIds()` |
| `Service Type` = type parameter | Paint 1 run mengubah seluruh proyek | Verifikasi dulu; pakai shared param instance |
| `Comments` ditimpa orang | Filter mati tanpa jejak | Migrasi ke `CT_Service` |
| Appearance vs Shading color | IFC tetap abu-abu | Set **Shading** color, bukan render appearance |
| Transaction / thread | Exception saat modifikasi | Semua dalam satu `Transaction`; kalau dipicu dari luar UI thread wajib `ExternalEvent` |

### Catatan versi API

Overload `CreateEqualsRule(paramId, value, caseSensitive)` sudah **dihapus** di Revit API versi baru — string rule sekarang case-insensitive. Untuk Revit 2025 pakai overload dua-argumen. **Verifikasi langsung di IntelliSense** saat coding, karena kalau salah overload, pesan compile error-nya tidak jelas.

Target build: `net8.0-windows` untuk Revit 2025 (`net48` untuk versi lama).

---

## 13. Roadmap Build

| Fase | Isi | Nilai |
|---|---|---|
| **1** | Dialog New Filter + target view template + auto-name | Langsung ganti workflow harian |
| **2** | Config JSON + Presets + Deploy Standard | Setup proyek baru jadi 1 klik |
| **3** | Paint Run (BFS) + Tag Selection + Eyedropper | Isi driver massal, fitting ikut |
| **4** | Manage + Audit + Pre-flight | Housekeeping & pencegahan error |
| **5** | Sync IFC + Navis Sets XML | Warna ikut ke export |

Fase 1 + 2 sudah menghapus ~90% klik. Fase 5 baru dikerjakan setelah tagging benar-benar rapi — tidak ada gunanya sync material kalau driver-nya masih bolong.

### Versi Dynamo dulu?

Bisa. Yang mudah di Dynamo: buat material + tulis `IfcSingleMaterialOverride` (Fase 5 sebagian). Yang **jauh lebih nyaman di C#**: bikin View Filter programmatically, karena `ParameterFilterRuleFactory` ribet di node Dynamo, dan Paint Run butuh `PickObject` interaktif yang tidak ada di Dynamo.

Kesimpulan: mulai langsung di C# untuk Fase 1.

---

## 14. Ringkasan Satu Halaman

1. **Override tidak pernah ikut export.** Titik. Untuk export butuh **material**.
2. Tray tidak punya System → pewarnaan digantung ke **driver parameter** (`Comments` sekarang, `CT_Service` nanti).
3. Satu **config JSON** jadi sumber kebenaran → generate filter, material, dan search set.
4. **Shading color** yang dibaca IFC, bukan appearance.
5. `IfcSingleMaterialOverride` adalah kunci IFC berwarna.
6. Navisworks: **Appearance Profiler** + Search Set, simpan `.dat` sekali untuk selamanya.
7. **Fitting** adalah sumber error paling umum → selesaikan lewat BFS connector.
8. Target filter ke **View Template**, bukan view aktif.
9. Semua operasi harus **idempotent** — aman dijalankan berulang.
10. **Pre-flight sebelum export**, bukan sesudah.
