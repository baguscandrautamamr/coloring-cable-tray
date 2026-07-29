using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>Audit tagging: apa yang bolong sebelum warna disinkron ke export.</summary>
    public static class AuditService
    {
        public sealed class AuditResult
        {
            public int Total;
            public readonly SortedDictionary<string, int> KnownValues =
                new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public readonly SortedDictionary<string, int> UnknownValues =
                new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public readonly List<ElementId> Untagged = new List<ElementId>();
            public readonly List<ElementId> UntaggedFittings = new List<ElementId>();
            public readonly Dictionary<ElementId, string> Inheritable = new Dictionary<ElementId, string>();
            public bool DriverIsTypeParameter;

            public string Report(ColoringConfig config)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("AUDIT TAGGING");
                sb.AppendLine("=============");
                sb.AppendLine("Driver parameter : " + config.DriverParameter);
                sb.AppendLine("Total elemen     : " + Total);
                sb.AppendLine();

                if (DriverIsTypeParameter)
                {
                    sb.AppendLine("!! PERINGATAN: '" + config.DriverParameter + "' terdeteksi sebagai TYPE parameter.");
                    sb.AppendLine("   Satu perubahan akan mengenai semua elemen bertipe sama. Ganti ke");
                    sb.AppendLine("   Comments atau shared parameter instance sebelum melakukan tagging massal.");
                    sb.AppendLine();
                }

                sb.AppendLine("Nilai yang dikenal config:");
                if (KnownValues.Count == 0) sb.AppendLine("  (tidak ada)");
                foreach (KeyValuePair<string, int> kv in KnownValues)
                    sb.AppendLine("  " + kv.Key.PadRight(28) + kv.Value + " elemen");

                if (UnknownValues.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Nilai TIDAK ada di config (tidak akan berwarna):");
                    foreach (KeyValuePair<string, int> kv in UnknownValues)
                        sb.AppendLine("  " + kv.Key.PadRight(28) + kv.Value + " elemen");
                }

                sb.AppendLine();
                sb.AppendLine("Tanpa nilai driver     : " + Untagged.Count);
                sb.AppendLine("  di antaranya fitting : " + UntaggedFittings.Count);
                sb.AppendLine("Bisa diwarisi tetangga : " + Inheritable.Count +
                              (Inheritable.Count > 0 ? "   <- pakai tombol 'Inherit ke fitting'" : ""));

                if (Untagged.Count == 0 && UnknownValues.Count == 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Bersih. Aman untuk Sync IFC.");
                }

                return sb.ToString();
            }
        }

        public static AuditResult Run(Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories)
        {
            AuditResult result = new AuditResult();

            HashSet<string> configured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PresetSpec p in config.Presets)
                if (!string.IsNullOrWhiteSpace(p.Value)) configured.Add(p.Value.Trim());

            HashSet<long> fittingCategories = new HashSet<long>
            {
                (long)BuiltInCategory.OST_CableTrayFitting,
                (long)BuiltInCategory.OST_ConduitFitting
            };

            List<Element> elements = CategoryHelper.CollectElements(doc, categories);
            result.Total = elements.Count;

            bool typeParameterChecked = false;

            foreach (Element element in elements)
            {
                string value = DriverService.Read(element, config.DriverParameter);

                if (!typeParameterChecked)
                {
                    typeParameterChecked = true;
                    result.DriverIsTypeParameter =
                        DriverService.ExistsOnTypeOnly(doc, element, config.DriverParameter);
                }

                if (string.IsNullOrWhiteSpace(value))
                {
                    result.Untagged.Add(element.Id);
                    if (element.Category != null && fittingCategories.Contains(element.Category.Id.Value))
                        result.UntaggedFittings.Add(element.Id);
                    continue;
                }

                string key = value.Trim();
                SortedDictionary<string, int> bucket = configured.Contains(key) ? result.KnownValues : result.UnknownValues;
                int n;
                bucket.TryGetValue(key, out n);
                bucket[key] = n + 1;
            }

            if (result.Untagged.Count > 0)
            {
                Dictionary<ElementId, string> inheritable =
                    RunTraversal.FindInheritableValues(doc, categories, config.DriverParameter);
                foreach (KeyValuePair<ElementId, string> kv in inheritable)
                    result.Inheritable[kv.Key] = kv.Value;
            }

            return result;
        }

        /// <summary>
        /// Terapkan nilai warisan ke elemen yang belum ter-tag. Butuh transaction.
        /// Dijalankan beberapa kali akan menyebar semakin jauh sepanjang run.
        /// </summary>
        public static int ApplyInheritance(
            Document doc, ColoringConfig config, ICollection<BuiltInCategory> categories, int passes = 3)
        {
            int written = 0;
            for (int pass = 0; pass < Math.Max(1, passes); pass++)
            {
                Dictionary<ElementId, string> inheritable =
                    RunTraversal.FindInheritableValues(doc, categories, config.DriverParameter);
                if (inheritable.Count == 0) break;

                int writtenThisPass = 0;
                foreach (KeyValuePair<ElementId, string> kv in inheritable)
                {
                    Element element = doc.GetElement(kv.Key);
                    if (element == null) continue;
                    if (DriverService.Write(element, config.DriverParameter, kv.Value) ==
                        DriverService.WriteResult.Written)
                        writtenThisPass++;
                }

                written += writtenThisPass;
                if (writtenThisPass == 0) break;
            }
            return written;
        }
    }
}
