using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Cek sebelum export, bukan sesudah. Yang bisa diperiksa dari dalam Revit
    /// diperiksa otomatis; setting NWC/IFC yang ada di dialog export dimunculkan
    /// sebagai pengingat manual.
    /// </summary>
    public static class PreflightService
    {
        public enum CheckLevel
        {
            Ok,
            Warning,
            Error,
            Manual
        }

        public sealed class Check
        {
            public CheckLevel Level;
            public string Title;
            public string Detail;

            public string Marker
            {
                get
                {
                    switch (Level)
                    {
                        case CheckLevel.Ok:      return "[ OK ]";
                        case CheckLevel.Warning: return "[WARN]";
                        case CheckLevel.Error:   return "[FAIL]";
                        default:            return "[ -- ]";
                    }
                }
            }
        }

        public sealed class PreflightResult
        {
            public readonly List<Check> Checks = new List<Check>();

            public bool HasErrors
            {
                get { return Checks.Any(c => c.Level == CheckLevel.Error); }
            }

            public bool HasWarnings
            {
                get { return Checks.Any(c => c.Level == CheckLevel.Warning); }
            }

            public string Report()
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("PRE-FLIGHT SEBELUM EXPORT");
                sb.AppendLine("=========================");
                sb.AppendLine();

                foreach (Check c in Checks)
                {
                    sb.AppendLine(c.Marker + " " + c.Title);
                    if (!string.IsNullOrWhiteSpace(c.Detail))
                        foreach (string line in c.Detail.Split('\n'))
                            sb.AppendLine("       " + line.TrimEnd('\r'));
                }

                sb.AppendLine();
                sb.AppendLine(HasErrors
                    ? "Ada FAIL. Perbaiki dulu, kalau tidak hasil export akan abu-abu."
                    : (HasWarnings ? "Tidak ada FAIL, tapi cek WARN di atas." : "Semua cek otomatis lolos."));
                sb.AppendLine();
                sb.AppendLine("Baris [ -- ] harus dicek manual di dialog export.");
                return sb.ToString();
            }
        }

        public static PreflightResult Run(
            Document doc, View activeView, ColoringConfig config, ICollection<BuiltInCategory> categories)
        {
            PreflightResult result = new PreflightResult();

            CheckDriverParameter(doc, config, categories, result);
            CheckIfcOverrideParameter(doc, config, categories, result);
            CheckMaterials(doc, config, result);
            CheckUntagged(doc, config, categories, result);
            CheckFittings(doc, config, categories, result);
            CheckLoadableFamilyCategories(doc, config, categories, result);
            CheckViewTemplateFilters(doc, activeView, result);
            AddManualReminders(result);

            return result;
        }

        private static void CheckDriverParameter(
            Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories, PreflightResult result)
        {
            List<Element> elements = CategoryHelper.CollectElements(doc, categories);
            if (elements.Count == 0)
            {
                Add(result, CheckLevel.Warning, "Tidak ada elemen di kategori target",
                    "Model belum punya cable tray / conduit di kategori yang dipilih config.");
                return;
            }

            Element sample = elements[0];
            if (DriverService.GetInstanceParameter(sample, config.DriverParameter) != null)
            {
                Add(result, CheckLevel.Ok, "Driver parameter '" + config.DriverParameter + "' ada sebagai instance parameter");
                return;
            }

            if (DriverService.ExistsOnTypeOnly(doc, sample, config.DriverParameter))
                Add(result, CheckLevel.Error, "Driver parameter '" + config.DriverParameter + "' adalah TYPE parameter",
                    "Tagging per run akan mengubah semua elemen bertipe sama.\n" +
                    "Ganti driverParameter di config ke Comments atau shared parameter instance.");
            else
                Add(result, CheckLevel.Error, "Driver parameter '" + config.DriverParameter + "' tidak ditemukan",
                    "Tidak ada di instance maupun type. Cek ejaan di config.json.");
        }

        private static void CheckIfcOverrideParameter(
            Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories, PreflightResult result)
        {
            string name = config.IfcOverrideParameter;

            if (!SharedParameterService.IsBoundAtAll(doc, name))
            {
                Add(result, CheckLevel.Error, "Shared parameter '" + name + "' belum ter-bind",
                    "Ini kunci IFC berwarna. Pakai tombol 'Bind Parameter' di panel SYNC EXPORT.");
                return;
            }

            if (!SharedParameterService.IsBoundToInstance(doc, name))
            {
                Add(result, CheckLevel.Error, "'" + name + "' ter-bind sebagai TYPE parameter",
                    "Harus instance. Hapus binding-nya lewat Project Parameters, lalu bind ulang dari add-in.");
                return;
            }

            List<BuiltInCategory> missing = SharedParameterService.MissingCategories(doc, name, categories);
            if (missing.Count > 0)
                Add(result, CheckLevel.Warning, "'" + name + "' belum mencakup semua kategori target",
                    "Belum tercakup: " + string.Join(", ", missing.Select(CategoryHelper.DisplayName)));
            else
                Add(result, CheckLevel.Ok, "'" + name + "' ter-bind instance ke semua kategori target");
        }

        private static void CheckMaterials(Document doc, ColoringConfig config, PreflightResult result)
        {
            List<string> missing = new List<string>();
            List<string> wrongColor = new List<string>();
            List<string> renderShading = new List<string>();

            foreach (PresetSpec preset in config.Presets)
            {
                if (string.IsNullOrWhiteSpace(preset.Material)) continue;

                string name = SyncIfcService.Normalize(preset.Material, config);
                Material material = MaterialService.FindByName(doc, name);
                if (material == null) { missing.Add(name); continue; }

                if (material.UseRenderAppearanceForShading)
                {
                    renderShading.Add(name);
                    continue;
                }

                Color expected = GraphicsHelper.ToColor(preset.SurfaceColor) ?? GraphicsHelper.ToColor(preset.LineColor);
                if (expected != null && !MaterialService.ColorMatches(material, expected))
                    wrongColor.Add(name);
            }

            if (missing.Count > 0)
                Add(result, CheckLevel.Warning, "Material di config belum ada di model",
                    string.Join(", ", missing) + "\nSync IFC akan membuatnya otomatis.");
            else
                Add(result, CheckLevel.Ok, "Semua material di config sudah ada di model");

            if (renderShading.Count > 0)
                Add(result, CheckLevel.Error, "Material masih pakai render appearance untuk shading",
                    string.Join(", ", renderShading) +
                    "\nIFC membaca shading color. Sync IFC akan mematikan opsi ini.");

            if (wrongColor.Count > 0)
                Add(result, CheckLevel.Warning, "Shading color material tidak cocok dengan config",
                    string.Join(", ", wrongColor) + "\nJalankan Sync IFC untuk menyelaraskan.");
        }

        private static void CheckUntagged(
            Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories, PreflightResult result)
        {
            int untagged = 0;
            int total = 0;
            foreach (Element e in CategoryHelper.CollectElements(doc, categories))
            {
                total++;
                if (string.IsNullOrWhiteSpace(DriverService.Read(e, config.DriverParameter))) untagged++;
            }

            if (total == 0) return;

            if (untagged == 0)
                Add(result, CheckLevel.Ok, "Semua " + total + " elemen punya nilai driver");
            else
                Add(result, CheckLevel.Warning, untagged + " dari " + total + " elemen belum punya nilai driver",
                    "Elemen ini akan dapat material fallback '" + config.Fallback.Material + "' saat Sync IFC.");
        }

        private static void CheckFittings(
            Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories, PreflightResult result)
        {
            List<BuiltInCategory> fittingCats = categories
                .Where(c => c == BuiltInCategory.OST_CableTrayFitting || c == BuiltInCategory.OST_ConduitFitting)
                .ToList();

            if (fittingCats.Count == 0)
            {
                Add(result, CheckLevel.Warning, "Kategori fitting tidak termasuk target",
                    "Elbow/tee tidak akan ikut berwarna. Tambahkan CableTrayFitting di config.");
                return;
            }

            int untaggedFittings = CategoryHelper.CollectElements(doc, fittingCats)
                .Count(e => string.IsNullOrWhiteSpace(DriverService.Read(e, config.DriverParameter)));

            if (untaggedFittings == 0)
                Add(result, CheckLevel.Ok, "Semua fitting sudah ter-tag");
            else
                Add(result, CheckLevel.Warning, untaggedFittings + " fitting belum ter-tag",
                    "Ini sumber 'tray berwarna, elbow abu-abu'. Pakai Audit > Inherit ke fitting, atau Paint Run.");
        }

        /// <summary>
        /// Device, fixture, dan equipment adalah loadable family: geometri di dalamnya
        /// punya material sendiri. Override warna di view tetap benar, dan
        /// IfcSingleMaterialOverride tetap ditulis per instance, tapi hasil export baru
        /// ikut kalau exporter IFC memang membaca override itu. Ini tidak bisa
        /// diperiksa dari API, jadi dimunculkan sebagai pengingat manual.
        /// </summary>
        private static void CheckLoadableFamilyCategories(
            Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories, PreflightResult result)
        {
            List<BuiltInCategory> familyCats = categories
                .Where(c => !CategoryHelper.SupportsRunTraversal(c))
                .ToList();

            if (familyCats.Count == 0) return;

            int count = CategoryHelper.CollectElements(doc, familyCats).Count;
            if (count == 0) return;

            string names = string.Join(", ", familyCats.Select(CategoryHelper.DisplayName));

            Add(result, CheckLevel.Manual,
                count + " elemen di kategori family (" + names + ")",
                "Geometri family punya material sendiri. Pastikan di dialog IFC Export " +
                "opsi 'Export IFC common property sets' aktif dan " + config.IfcOverrideParameter +
                " ikut ter-export, kalau tidak warnanya diambil dari material family. " +
                "Untuk NWC, andalkan Appearance Profiler dari CSV yang dibuat Navis Sets.");

            Add(result, CheckLevel.Manual,
                "Paint Run tidak menelusuri run untuk kategori family",
                "Device dan fixture tidak tersambung lewat connector cable tray, jadi " +
                "di-tag satu per satu. Untuk banyak elemen sekaligus pakai Tag Selection.");
        }

        private static void CheckViewTemplateFilters(Document doc, View activeView, PreflightResult result)
        {
            View target = FilterService.ResolveTargetView(activeView);
            if (target == null || !target.IsTemplate)
            {
                Add(result, CheckLevel.Warning, "View aktif tidak memakai view template",
                    "Filter hanya berlaku di view ini. Target ke view template supaya menyebar.");
                return;
            }

            if (FilterService.FiltersControlledByTemplate(target))
                Add(result, CheckLevel.Ok, "Filters dikontrol view template '" + target.Name + "'");
            else
                Add(result, CheckLevel.Error, "Filters TIDAK dikontrol template '" + target.Name + "'",
                    "VIS_GRAPHICS_FILTERS di-uncheck, jadi filter tidak akan menyebar ke view.\n" +
                    "Manage > View Templates > centang Filters.");
        }

        private static void AddManualReminders(PreflightResult result)
        {
            Add(result, CheckLevel.Manual, "NWC: uncheck 'Try and find missing materials'",
                "File Readers > Revit. Kalau tidak, material bisa tertukar saat export.");
            Add(result, CheckLevel.Manual, "NWC: Convert element parameters = All",
                "Supaya nilai driver terbaca di Navisworks dan search set-nya nyangkut.");
            Add(result, CheckLevel.Manual, "IFC: cek opsi 'Export only elements visible in view'",
                "Pastikan sesuai maksud - ini sering bikin elemen hilang tanpa pesan.");
            Add(result, CheckLevel.Manual, "IFC: update IFC Exporter dari Autodesk App Store",
                "Versi bawaan Revit biasanya lebih tua.");
            Add(result, CheckLevel.Manual, "Object Styles > Cable Trays: isi Material fallback abu-abu netral",
                "Elemen yang belum di-tag langsung kelihatan.");
        }

        private static void Add(PreflightResult result, CheckLevel level, string title, string detail = null)
        {
            result.Checks.Add(new Check { Level = level, Title = title, Detail = detail });
        }
    }
}
