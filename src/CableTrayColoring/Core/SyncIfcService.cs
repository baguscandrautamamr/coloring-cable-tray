using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Driver parameter ke material + IfcSingleMaterialOverride. Tanpa ini
    /// hasil export IFC/NWC dijamin abu-abu, karena view override tidak ikut export.
    /// </summary>
    public static class SyncIfcService
    {
        public sealed class SyncSummary
        {
            public int MaterialsEnsured;
            public int ElementsTagged;
            public int ElementsUnchanged;
            public int ElementsWithoutDriver;
            public int ElementsSkipped;
            public readonly List<string> Notes = new List<string>();

            public string Report()
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Material dibuat/diselaraskan : " + MaterialsEnsured);
                sb.AppendLine("Elemen di-set override       : " + ElementsTagged);
                sb.AppendLine("Elemen sudah benar           : " + ElementsUnchanged);
                sb.AppendLine("Elemen tanpa nilai driver    : " + ElementsWithoutDriver);
                if (ElementsSkipped > 0)
                    sb.AppendLine("Elemen dilewati              : " + ElementsSkipped);
                if (Notes.Count > 0)
                {
                    sb.AppendLine();
                    foreach (string n in Notes) sb.AppendLine("- " + n);
                }
                return sb.ToString();
            }
        }

        /// <summary>
        /// Butuh transaction terbuka. Elemen tanpa nilai driver diberi material
        /// fallback supaya langsung kelihatan di viewer, bukan diam-diam abu-abu.
        /// </summary>
        public static SyncSummary Run(
            Document doc,
            ColoringConfig config,
            ICollection<BuiltInCategory> categories,
            bool applyFallback)
        {
            SyncSummary summary = new SyncSummary();

            // value driver -> nama material
            Dictionary<string, string> valueToMaterial =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (PresetSpec preset in config.Presets)
            {
                if (string.IsNullOrWhiteSpace(preset.Value) || string.IsNullOrWhiteSpace(preset.Material)) continue;

                Color shading = GraphicsHelper.ToColor(preset.SurfaceColor) ?? GraphicsHelper.ToColor(preset.LineColor);
                string materialName = Normalize(preset.Material, config);

                MaterialService.EnsureMaterial(doc, materialName, shading, preset.Transparency ?? 0, config.MaterialClass);
                summary.MaterialsEnsured++;
                valueToMaterial[preset.Value.Trim()] = materialName;
            }

            string fallbackMaterial = null;
            if (applyFallback && config.Fallback != null && !string.IsNullOrWhiteSpace(config.Fallback.Material))
            {
                fallbackMaterial = Normalize(config.Fallback.Material, config);
                MaterialService.EnsureMaterial(
                    doc, fallbackMaterial, GraphicsHelper.ToColor(config.Fallback.LineColor), 0, config.MaterialClass);
                summary.MaterialsEnsured++;
            }

            string overrideParameter = config.IfcOverrideParameter;
            bool overrideParameterMissingReported = false;

            foreach (Element element in CategoryHelper.CollectElements(doc, categories))
            {
                string driverValue = DriverService.Read(element, config.DriverParameter);

                string materialName = null;
                if (!string.IsNullOrWhiteSpace(driverValue))
                    valueToMaterial.TryGetValue(driverValue.Trim(), out materialName);
                else
                    summary.ElementsWithoutDriver++;

                if (materialName == null)
                {
                    if (fallbackMaterial == null) { summary.ElementsSkipped++; continue; }
                    materialName = fallbackMaterial;
                }

                Parameter parameter = element.LookupParameter(overrideParameter);
                if (parameter == null)
                {
                    summary.ElementsSkipped++;
                    if (!overrideParameterMissingReported)
                    {
                        overrideParameterMissingReported = true;
                        summary.Notes.Add("Shared parameter '" + overrideParameter + "' belum ter-bind ke kategori ini. " +
                                          "Jalankan Pre-flight, lalu tombol bind, sebelum Sync IFC.");
                    }
                    continue;
                }

                if (parameter.IsReadOnly || parameter.StorageType != StorageType.String)
                {
                    summary.ElementsSkipped++;
                    continue;
                }

                if (string.Equals(parameter.AsString() ?? string.Empty, materialName, StringComparison.Ordinal))
                {
                    summary.ElementsUnchanged++;
                    continue;
                }

                if (parameter.Set(materialName)) summary.ElementsTagged++;
                else summary.ElementsSkipped++;
            }

            return summary;
        }

        /// <summary>
        /// Nama material di-UPPERCASE kalau config minta. IFC mencocokkan nama
        /// material secara case-sensitive, jadi normalisasi mencegah "tidak nyambung".
        /// </summary>
        public static string Normalize(string materialName, ColoringConfig config)
        {
            if (string.IsNullOrWhiteSpace(materialName)) return materialName;
            string trimmed = materialName.Trim();
            return config != null && config.UpperCaseMaterialNames ? trimmed.ToUpperInvariant() : trimmed;
        }
    }
}
