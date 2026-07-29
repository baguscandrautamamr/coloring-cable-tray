using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Token kategori di config ("CableTray", "CableTrayFitting", "Conduit",
    /// "ConduitFitting") ke BuiltInCategory, plus label untuk token {cats} di nama filter.
    /// </summary>
    public static class CategoryHelper
    {
        public sealed class CategoryOption
        {
            public string Token;
            public string Display;
            public string NameToken;
            public BuiltInCategory BuiltIn;
        }

        private static readonly CategoryOption[] All =
        {
            new CategoryOption { Token = "CableTray",        Display = "Cable Trays",         NameToken = "CableTrays", BuiltIn = BuiltInCategory.OST_CableTray },
            new CategoryOption { Token = "CableTrayFitting", Display = "Cable Tray Fittings", NameToken = "Fittings",   BuiltIn = BuiltInCategory.OST_CableTrayFitting },
            new CategoryOption { Token = "Conduit",          Display = "Conduits",            NameToken = "Conduits",   BuiltIn = BuiltInCategory.OST_Conduit },
            new CategoryOption { Token = "ConduitFitting",   Display = "Conduit Fittings",    NameToken = "Fittings",   BuiltIn = BuiltInCategory.OST_ConduitFitting }
        };

        public static IReadOnlyList<CategoryOption> Options
        {
            get { return All; }
        }

        public static CategoryOption Find(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            string t = token.Trim();
            return All.FirstOrDefault(o =>
                string.Equals(o.Token, t, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.Display, t, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.BuiltIn.ToString(), t, StringComparison.OrdinalIgnoreCase));
        }

        public static List<BuiltInCategory> ToBuiltInCategories(IEnumerable<string> tokens)
        {
            List<BuiltInCategory> result = new List<BuiltInCategory>();
            if (tokens == null) return result;
            foreach (string token in tokens)
            {
                CategoryOption opt = Find(token);
                if (opt != null && !result.Contains(opt.BuiltIn)) result.Add(opt.BuiltIn);
            }
            return result;
        }

        public static List<ElementId> ToCategoryIds(IEnumerable<string> tokens)
        {
            return ToBuiltInCategories(tokens).Select(bic => new ElementId(bic)).ToList();
        }

        public static List<ElementId> ToCategoryIds(IEnumerable<BuiltInCategory> cats)
        {
            List<ElementId> ids = new List<ElementId>();
            if (cats == null) return ids;
            foreach (BuiltInCategory c in cats) ids.Add(new ElementId(c));
            return ids;
        }

        /// <summary>
        /// Token {cats} untuk nama filter. "CableTrays_Fittings" untuk tray + fitting,
        /// "CableTrays" kalau cuma tray, dst. Duplikat "Fittings" dibuang.
        /// </summary>
        public static string BuildCategoryNameToken(IEnumerable<string> tokens)
        {
            List<string> parts = new List<string>();
            foreach (string token in tokens ?? Enumerable.Empty<string>())
            {
                CategoryOption opt = Find(token);
                if (opt == null) continue;
                if (!parts.Contains(opt.NameToken)) parts.Add(opt.NameToken);
            }
            return parts.Count == 0 ? "CableTrays" : string.Join("_", parts);
        }

        public static bool IsTargetCategory(Element element, ICollection<BuiltInCategory> cats)
        {
            if (element == null || element.Category == null || cats == null) return false;
            long id = element.Category.Id.Value;
            foreach (BuiltInCategory c in cats)
                if (id == (long)c) return true;
            return false;
        }

        public static string DisplayName(BuiltInCategory bic)
        {
            CategoryOption opt = All.FirstOrDefault(o => o.BuiltIn == bic);
            return opt != null ? opt.Display : bic.ToString();
        }

        /// <summary>Kumpulkan semua elemen model di kategori target (instance saja, bukan type).</summary>
        public static List<Element> CollectElements(Document doc, IEnumerable<BuiltInCategory> cats)
        {
            List<Element> result = new List<Element>();
            if (doc == null) return result;

            foreach (BuiltInCategory bic in cats ?? Enumerable.Empty<BuiltInCategory>())
            {
                FilteredElementCollector collector = new FilteredElementCollector(doc)
                    .OfCategory(bic)
                    .WhereElementIsNotElementType();
                result.AddRange(collector);
            }
            return result;
        }
    }
}
