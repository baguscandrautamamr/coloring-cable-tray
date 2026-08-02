using System.Collections.Generic;

namespace CableTrayColoring.Configuration
{
    /// <summary>
    /// Satu sumber kebenaran: dari sini di-generate view filter, material,
    /// IfcSingleMaterialOverride, dan search set Navisworks.
    /// </summary>
    public class ColoringConfig
    {
        public string NamePattern { get; set; } = "{prefix}_E_ServiceType_{service}_{cats}";
        public string Prefix { get; set; } = "PRJ";
        public string DriverParameter { get; set; } = "Comments";
        public string DefaultOperator { get; set; } = "equals";
        public List<string> DefaultCategories { get; set; } = new List<string> { "CableTray", "CableTrayFitting" };

        public string IfcOverrideParameter { get; set; } = "IfcSingleMaterialOverride";

        /// <summary>Path shared parameter file. Kosong = pakai file sementara di %APPDATA%.</summary>
        public string SharedParameterFile { get; set; } = "";
        public string SharedParameterGroup { get; set; } = "CT_Coloring";

        /// <summary>Nama material di-normalisasi UPPERCASE supaya cocok dengan IFC yang case-sensitive.</summary>
        public bool UpperCaseMaterialNames { get; set; } = true;
        public string MaterialClass { get; set; } = "Metal";

        public List<PresetSpec> Presets { get; set; } = new List<PresetSpec>();
        public FallbackSpec Fallback { get; set; } = new FallbackSpec();
        public List<AutoRuleSpec> AutoRules { get; set; } = new List<AutoRuleSpec>();
        public NavisworksSpec Navisworks { get; set; } = new NavisworksSpec();
    }

    public class PresetSpec
    {
        /// <summary>Nama service, dipakai untuk token {service} di nama filter.</summary>
        public string Service { get; set; }

        /// <summary>Nilai driver parameter yang dicari filter, mis. "LV LADDER".</summary>
        public string Value { get; set; }

        /// <summary>
        /// Nama filter yang dipakai apa adanya, mengabaikan namePattern. Diisi kalau
        /// preset ini harus menempel ke filter yang sudah ada di view template -
        /// filter dicari by name, jadi rule, kategori, dan override-nya ditimpa,
        /// bukan dibuatkan filter baru di sebelahnya. Kosong = nama dari pola.
        /// </summary>
        public string FilterName { get; set; }

        public string Material { get; set; }
        public int[] LineColor { get; set; }
        public string LinePattern { get; set; } = "Solid";
        public int[] SurfaceColor { get; set; }
        public int? Transparency { get; set; }
        public bool Halftone { get; set; }

        /// <summary>Null = pakai DefaultCategories dari config.</summary>
        public List<string> Categories { get; set; }

        public string Label
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Service) && !string.IsNullOrWhiteSpace(Value))
                    return Service + "  (" + Value + ")";
                return string.IsNullOrWhiteSpace(Service) ? (Value ?? "(unnamed)") : Service;
            }
        }
    }

    public class FallbackSpec
    {
        public string Material { get; set; } = "CT_UNASSIGNED";
        public int[] LineColor { get; set; } = new[] { 128, 128, 128 };
    }

    /// <summary>
    /// Aturan auto-tag. Basis "TypeName" atau "FamilyName"; cocok kalau nama
    /// mengandung <see cref="Contains"/>.
    /// </summary>
    public class AutoRuleSpec
    {
        public string Basis { get; set; } = "TypeName";
        public string Contains { get; set; }
        public string Assign { get; set; }
    }

    public class NavisworksSpec
    {
        public string CategoryDisplayName { get; set; } = "Element";
        public string CategoryInternalName { get; set; } = "LcRevitData_Element";

        /// <summary>Kosong = pakai nama tampilan driver parameter sebagai internal name.</summary>
        public string PropertyInternalName { get; set; } = "";

        public bool IncludeCategoryCondition { get; set; } = true;
        public string RevitCategoryDisplayName { get; set; } = "Category";
        public string RevitCategoryInternalName { get; set; } = "LcRevitPropertyElemCategory";
    }
}
