using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Generate Search Set XML untuk Navisworks (Sets > Import Search Sets) plus
    /// lembar contek untuk Appearance Profiler.
    ///
    /// Catatan penting: Navisworks mencocokkan property lewat atribut internal
    /// name, dan nama internal untuk parameter Revit berbeda antar versi.
    /// Kalau hasil import menghasilkan set kosong, simpan satu search set manual
    /// di Navisworks, export XML-nya, lalu salin nilai internal name ke bagian
    /// "navisworks" di config.json.
    /// </summary>
    public static class NavisSetExporter
    {
        public sealed class ExportResult
        {
            public string XmlPath;
            public string CheatSheetPath;
            public int SetCount;
        }

        public static ExportResult Write(
            string folder,
            string baseFileName,
            ColoringConfig config,
            ICollection<BuiltInCategory> categories,
            RuleOperator op)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Folder output kosong.");
            Directory.CreateDirectory(folder);

            string safeBase = string.IsNullOrWhiteSpace(baseFileName) ? "CT_SearchSets" : baseFileName;
            foreach (char c in Path.GetInvalidFileNameChars()) safeBase = safeBase.Replace(c, '_');

            ExportResult result = new ExportResult();
            result.XmlPath = Path.Combine(folder, safeBase + ".xml");
            result.CheatSheetPath = Path.Combine(folder, safeBase + "_appearance-profiler.csv");

            XmlWriterSettings settings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "  ",
                Encoding = new UTF8Encoding(false)
            };

            using (XmlWriter w = XmlWriter.Create(result.XmlPath, settings))
            {
                w.WriteStartDocument();
                w.WriteStartElement("exchange");
                w.WriteAttributeString("units", "m");
                w.WriteAttributeString("filename", "");
                w.WriteAttributeString("filepath", "");

                w.WriteComment(
                    " Dibuat oleh add-in Cable Tray Coloring. Driver parameter: " + config.DriverParameter +
                    ". Kalau set hasil import kosong, sesuaikan internal name di config.json > navisworks. ");

                w.WriteStartElement("selectionsets");

                foreach (PresetSpec preset in config.Presets)
                {
                    if (string.IsNullOrWhiteSpace(preset.Value)) continue;
                    WriteSelectionSet(w, config, preset.Service, preset.Value, EffectiveCategories(preset, categories), op);
                    result.SetCount++;
                }

                w.WriteEndElement(); // selectionsets
                w.WriteEndElement(); // exchange
                w.WriteEndDocument();
            }

            WriteCheatSheet(result.CheatSheetPath, config, categories);
            return result;
        }

        private static void WriteSelectionSet(
            XmlWriter w,
            ColoringConfig config,
            string service,
            string value,
            ICollection<BuiltInCategory> categories,
            RuleOperator op)
        {
            string setName = string.IsNullOrWhiteSpace(service) ? value : "CT_" + service;

            w.WriteStartElement("selectionset");
            w.WriteAttributeString("name", setName);

            w.WriteStartElement("findspec");
            w.WriteAttributeString("mode", "all");
            w.WriteAttributeString("disjoint", "0");

            w.WriteStartElement("conditions");

            // Kondisi 1..n: kategori Revit (Cable Trays / Cable Tray Fittings).
            // Beberapa kategori = OR, jadi ditulis sebagai findspec terpisah tidak
            // mungkin di satu set; pakai kondisi nilai driver sebagai penyaring utama
            // dan kategori sebagai penyaring opsional saat hanya satu kategori.
            if (config.Navisworks.IncludeCategoryCondition && categories.Count == 1)
            {
                foreach (BuiltInCategory bic in categories)
                {
                    WriteCondition(
                        w,
                        "equals",
                        config.Navisworks.CategoryInternalName,
                        config.Navisworks.CategoryDisplayName,
                        config.Navisworks.RevitCategoryInternalName,
                        config.Navisworks.RevitCategoryDisplayName,
                        CategoryHelper.DisplayName(bic));
                }
            }

            string propertyInternal = string.IsNullOrWhiteSpace(config.Navisworks.PropertyInternalName)
                ? config.DriverParameter
                : config.Navisworks.PropertyInternalName;

            WriteCondition(
                w,
                RuleOperators.NavisworksTest(op),
                config.Navisworks.CategoryInternalName,
                config.Navisworks.CategoryDisplayName,
                propertyInternal,
                config.DriverParameter,
                value);

            w.WriteEndElement(); // conditions

            w.WriteElementString("locator", "/");
            w.WriteEndElement(); // findspec
            w.WriteEndElement(); // selectionset
        }

        private static void WriteCondition(
            XmlWriter w,
            string test,
            string categoryInternal,
            string categoryDisplay,
            string propertyInternal,
            string propertyDisplay,
            string value)
        {
            w.WriteStartElement("condition");
            w.WriteAttributeString("test", test);
            w.WriteAttributeString("flags", "10"); // 10 = ignore case + ignore string diacritics

            w.WriteStartElement("category");
            w.WriteStartElement("name");
            w.WriteAttributeString("internal", categoryInternal ?? string.Empty);
            w.WriteString(categoryDisplay ?? string.Empty);
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("property");
            w.WriteStartElement("name");
            w.WriteAttributeString("internal", propertyInternal ?? string.Empty);
            w.WriteString(propertyDisplay ?? string.Empty);
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("value");
            w.WriteStartElement("data");
            w.WriteAttributeString("type", "wstring");
            w.WriteString(value ?? string.Empty);
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteEndElement(); // condition
        }

        /// <summary>
        /// Daftar set + warna RGB, untuk diketik sekali di Appearance Profiler lalu
        /// disimpan sebagai .dat yang bisa dipakai di semua proyek berikutnya.
        /// </summary>
        private static void WriteCheatSheet(string path, ColoringConfig config, ICollection<BuiltInCategory> categories)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SetName,DriverParameter,DriverValue,R,G,B,Transparency,Material,Categories");

            foreach (PresetSpec preset in config.Presets)
            {
                if (string.IsNullOrWhiteSpace(preset.Value)) continue;

                int[] rgb = preset.SurfaceColor ?? preset.LineColor ?? new[] { 128, 128, 128 };
                string setName = string.IsNullOrWhiteSpace(preset.Service) ? preset.Value : "CT_" + preset.Service;
                string cats = string.Join(" + ", ToDisplayNames(EffectiveCategories(preset, categories)));

                sb.AppendLine(string.Join(",",
                    Csv(setName),
                    Csv(config.DriverParameter),
                    Csv(preset.Value),
                    rgb[0].ToString(CultureInfo.InvariantCulture),
                    rgb[1].ToString(CultureInfo.InvariantCulture),
                    rgb[2].ToString(CultureInfo.InvariantCulture),
                    (preset.Transparency ?? 0).ToString(CultureInfo.InvariantCulture),
                    Csv(preset.Material),
                    Csv(cats)));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        /// <summary>
        /// Kategori milik preset itu sendiri kalau ada, kalau tidak kategori target
        /// umum. Penting sejak device dan fixture punya preset sendiri: preset yang
        /// menyasar tepat satu kategori jadi bisa menulis kondisi kategori lagi,
        /// yang tidak mungkin kalau semua preset dipaksa memakai gabungan kategori.
        /// </summary>
        private static ICollection<BuiltInCategory> EffectiveCategories(
            PresetSpec preset, ICollection<BuiltInCategory> fallback)
        {
            if (preset == null || preset.Categories == null || preset.Categories.Count == 0) return fallback;

            List<BuiltInCategory> own = CategoryHelper.ToBuiltInCategories(preset.Categories);
            return own.Count > 0 ? own : fallback;
        }

        private static List<string> ToDisplayNames(ICollection<BuiltInCategory> categories)
        {
            List<string> names = new List<string>();
            foreach (BuiltInCategory bic in categories) names.Add(CategoryHelper.DisplayName(bic));
            return names;
        }

        private static string Csv(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.IndexOfAny(new[] { ',', '"', '\n' }) >= 0
                ? "\"" + value.Replace("\"", "\"\"") + "\""
                : value;
        }
    }
}
