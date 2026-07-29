using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>Tulis nilai driver ke sekumpulan elemen, dengan ringkasan hasil.</summary>
    public static class TaggingService
    {
        public sealed class TagSummary
        {
            public int Written;
            public int Unchanged;
            public int Skipped;
            public int Failed;
            public readonly List<string> Notes = new List<string>();

            public int Touched
            {
                get { return Written + Unchanged; }
            }

            public override string ToString()
            {
                string s = Written + " di-set, " + Unchanged + " sudah benar";
                if (Skipped > 0) s += ", " + Skipped + " dilewati";
                if (Failed > 0) s += ", " + Failed + " gagal";
                return s;
            }
        }

        /// <summary>Butuh transaction terbuka.</summary>
        public static TagSummary Apply(
            Document doc, IEnumerable<ElementId> elementIds, string driverParameter, string value)
        {
            TagSummary summary = new TagSummary();
            bool typeOnlyReported = false;

            foreach (ElementId id in elementIds)
            {
                Element element = doc.GetElement(id);
                if (element == null) { summary.Skipped++; continue; }

                DriverService.WriteResult result = DriverService.Write(element, driverParameter, value);
                switch (result)
                {
                    case DriverService.WriteResult.Written:
                        summary.Written++;
                        break;
                    case DriverService.WriteResult.Unchanged:
                        summary.Unchanged++;
                        break;
                    case DriverService.WriteResult.ParameterMissing:
                        summary.Skipped++;
                        if (!typeOnlyReported && DriverService.ExistsOnTypeOnly(doc, element, driverParameter))
                        {
                            typeOnlyReported = true;
                            summary.Notes.Add(
                                "'" + driverParameter + "' ternyata TYPE parameter, bukan instance. " +
                                "Menulisnya akan mengubah semua elemen bertipe sama, jadi dilewati. " +
                                "Pakai Comments atau shared parameter instance (mis. CT_Service).");
                        }
                        break;
                    case DriverService.WriteResult.ReadOnly:
                        summary.Skipped++;
                        break;
                    case DriverService.WriteResult.WrongStorageType:
                        summary.Skipped++;
                        break;
                    default:
                        summary.Failed++;
                        break;
                }
            }

            if (summary.Skipped > 0 && summary.Touched == 0 && summary.Notes.Count == 0)
                summary.Notes.Add("Parameter '" + driverParameter + "' tidak ditemukan sebagai instance parameter " +
                                  "di elemen terpilih. Cek nama parameter di config.");

            return summary;
        }

        /// <summary>
        /// Nilai yang disarankan autoRules untuk satu elemen, null kalau tidak ada
        /// yang cocok. Rule pertama yang match menang.
        /// </summary>
        public static string SuggestValue(Document doc, Element element, ColoringConfig config)
        {
            if (element == null || config == null || config.AutoRules == null) return null;

            foreach (AutoRuleSpec rule in config.AutoRules)
            {
                if (string.IsNullOrWhiteSpace(rule.Contains) || string.IsNullOrWhiteSpace(rule.Assign)) continue;

                string basis = GetBasisText(doc, element, rule.Basis);
                if (string.IsNullOrWhiteSpace(basis)) continue;

                if (basis.IndexOf(rule.Contains, StringComparison.OrdinalIgnoreCase) >= 0)
                    return rule.Assign;
            }
            return null;
        }

        private static string GetBasisText(Document doc, Element element, string basis)
        {
            string b = string.IsNullOrWhiteSpace(basis) ? "TypeName" : basis.Trim();

            if (string.Equals(b, "FamilyName", StringComparison.OrdinalIgnoreCase))
            {
                FamilyInstance fi = element as FamilyInstance;
                if (fi != null && fi.Symbol != null && fi.Symbol.Family != null) return fi.Symbol.Family.Name;
                return GetTypeName(doc, element);
            }

            if (string.Equals(b, "ElementName", StringComparison.OrdinalIgnoreCase))
                return element.Name;

            return GetTypeName(doc, element);
        }

        private static string GetTypeName(Document doc, Element element)
        {
            ElementId typeId = element.GetTypeId();
            if (typeId == null || typeId == ElementId.InvalidElementId) return element.Name;
            Element type = doc.GetElement(typeId);
            return type != null ? type.Name : element.Name;
        }
    }
}
