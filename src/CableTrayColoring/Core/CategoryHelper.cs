using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Token kategori di config ke BuiltInCategory, plus label untuk token {cats}
    /// di nama filter. Dua rumpun: containment (tray/conduit, elemen MEPCurve yang
    /// tersambung jadi run) dan device/fixture/equipment (family instance yang
    /// berdiri sendiri).
    /// </summary>
    public static class CategoryHelper
    {
        /// <summary>Label ringkas dipakai kalau kategori yang dipilih terlalu banyak untuk ditulis satu per satu.</summary>
        public const string GroupContainment = "Containment";
        public const string GroupDevices = "Devices";
        public const string GroupFixtures = "Fixtures";
        public const string GroupEquipment = "Equipment";

        /// <summary>Di atas jumlah ini, {cats} memakai nama grup, bukan daftar kategori.</summary>
        private const int MaxNamePartsBeforeGrouping = 3;

        public sealed class CategoryOption
        {
            public string Token;
            public string Display;
            public string NameToken;
            public string Group;
            public BuiltInCategory BuiltIn;

            /// <summary>
            /// Hanya tray dan conduit yang membentuk run lewat connector. Family
            /// instance seperti lighting fixture tidak, jadi Paint Run tidak boleh
            /// mencoba menelusuri dari sana.
            /// </summary>
            public bool SupportsRunTraversal;
        }

        private static readonly CategoryOption[] All =
        {
            // --- containment: MEPCurve + fitting, tersambung lewat connector ---
            new CategoryOption { Token = "CableTray",           Display = "Cable Trays",           NameToken = "CableTrays",         Group = GroupContainment, SupportsRunTraversal = true,  BuiltIn = BuiltInCategory.OST_CableTray },
            new CategoryOption { Token = "CableTrayFitting",    Display = "Cable Tray Fittings",   NameToken = "Fittings",           Group = GroupContainment, SupportsRunTraversal = true,  BuiltIn = BuiltInCategory.OST_CableTrayFitting },
            new CategoryOption { Token = "Conduit",             Display = "Conduits",              NameToken = "Conduits",           Group = GroupContainment, SupportsRunTraversal = true,  BuiltIn = BuiltInCategory.OST_Conduit },
            new CategoryOption { Token = "ConduitFitting",      Display = "Conduit Fittings",      NameToken = "Fittings",           Group = GroupContainment, SupportsRunTraversal = true,  BuiltIn = BuiltInCategory.OST_ConduitFitting },

            // --- fixture & equipment ---
            new CategoryOption { Token = "LightingFixture",     Display = "Lighting Fixtures",     NameToken = "LightingFixtures",   Group = GroupFixtures,    SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_LightingFixtures },
            new CategoryOption { Token = "ElectricalFixture",   Display = "Electrical Fixtures",   NameToken = "ElectricalFixtures", Group = GroupFixtures,    SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_ElectricalFixtures },
            new CategoryOption { Token = "ElectricalEquipment", Display = "Electrical Equipment",  NameToken = "ElectricalEquip",    Group = GroupEquipment,   SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_ElectricalEquipment },

            // --- device ---
            new CategoryOption { Token = "LightingDevice",      Display = "Lighting Devices",      NameToken = "LightingDevices",    Group = GroupDevices,     SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_LightingDevices },
            new CategoryOption { Token = "CommunicationDevice", Display = "Communication Devices", NameToken = "CommDevices",        Group = GroupDevices,     SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_CommunicationDevices },
            new CategoryOption { Token = "SecurityDevice",      Display = "Security Devices",      NameToken = "SecurityDevices",    Group = GroupDevices,     SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_SecurityDevices },
            new CategoryOption { Token = "FireAlarmDevice",     Display = "Fire Alarm Devices",    NameToken = "FireAlarmDevices",   Group = GroupDevices,     SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_FireAlarmDevices },
            new CategoryOption { Token = "TelephoneDevice",     Display = "Telephone Devices",     NameToken = "TelephoneDevices",   Group = GroupDevices,     SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_TelephoneDevices },
            new CategoryOption { Token = "DataDevice",          Display = "Data Devices",          NameToken = "DataDevices",        Group = GroupDevices,     SupportsRunTraversal = false, BuiltIn = BuiltInCategory.OST_DataDevices }
        };

        public static IReadOnlyList<CategoryOption> Options
        {
            get { return All; }
        }

        public static CategoryOption Find(BuiltInCategory bic)
        {
            return All.FirstOrDefault(o => o.BuiltIn == bic);
        }

        /// <summary>
        /// Kategori ini membentuk run lewat connector? Dipakai Paint Run untuk
        /// memutuskan antara menelusuri run atau nge-tag satu elemen saja.
        /// </summary>
        public static bool SupportsRunTraversal(BuiltInCategory bic)
        {
            CategoryOption opt = Find(bic);
            return opt != null && opt.SupportsRunTraversal;
        }

        public static bool SupportsRunTraversal(Element element)
        {
            if (element == null || element.Category == null) return false;
            long id = element.Category.Id.Value;
            return All.Any(o => o.SupportsRunTraversal && (long)o.BuiltIn == id);
        }

        /// <summary>Bagian dari kumpulan kategori yang bisa ditelusuri sebagai run.</summary>
        public static List<BuiltInCategory> TraversableSubset(IEnumerable<BuiltInCategory> cats)
        {
            List<BuiltInCategory> result = new List<BuiltInCategory>();
            foreach (BuiltInCategory c in cats ?? Enumerable.Empty<BuiltInCategory>())
                if (SupportsRunTraversal(c) && !result.Contains(c)) result.Add(c);
            return result;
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
        ///
        /// Dengan 13 kategori, memilih banyak sekaligus akan menghasilkan nama filter
        /// yang tidak terbaca. Di atas <see cref="MaxNamePartsBeforeGrouping"/> bagian,
        /// nama grup dipakai sebagai gantinya ("Devices" bukan enam nama device), dan
        /// kalau grupnya pun banyak, jatuh ke "Electrical".
        /// </summary>
        public static string BuildCategoryNameToken(IEnumerable<string> tokens)
        {
            List<string> parts = new List<string>();
            List<string> groups = new List<string>();

            foreach (string token in tokens ?? Enumerable.Empty<string>())
            {
                CategoryOption opt = Find(token);
                if (opt == null) continue;
                if (!parts.Contains(opt.NameToken)) parts.Add(opt.NameToken);
                if (!string.IsNullOrEmpty(opt.Group) && !groups.Contains(opt.Group)) groups.Add(opt.Group);
            }

            if (parts.Count == 0) return "CableTrays";
            if (parts.Count <= MaxNamePartsBeforeGrouping) return string.Join("_", parts);
            if (groups.Count <= 2) return string.Join("_", groups);
            return "Electrical";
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
