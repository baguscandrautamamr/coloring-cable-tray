using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Semua operasi ParameterFilterElement. Semuanya idempotent: dijalankan
    /// dua kali tidak menghasilkan "nama filter 1", "nama filter 2".
    /// </summary>
    public static class FilterService
    {
        /// <summary>
        /// View yang harus jadi target override. View template kalau ada, karena
        /// filter di template otomatis menyebar ke semua view yang memakainya.
        /// </summary>
        public static View ResolveTargetView(View activeView, bool preferTemplate = true)
        {
            if (activeView == null) return null;
            if (activeView.IsTemplate) return activeView;
            if (!preferTemplate) return activeView;

            ElementId templateId = activeView.ViewTemplateId;
            if (templateId != null && templateId != ElementId.InvalidElementId)
            {
                View template = activeView.Document.GetElement(templateId) as View;
                if (template != null) return template;
            }
            return activeView;
        }

        /// <summary>Semua view template di model yang bisa menampung filter.</summary>
        public static List<View> ListViewTemplates(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate && v.AreGraphicsOverridesAllowed())
                .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Jebakan klasik: filter dibuat tapi view tidak berubah, karena
        /// VIS_GRAPHICS_FILTERS di-uncheck di template.
        /// </summary>
        public static bool FiltersControlledByTemplate(View view)
        {
            if (view == null || !view.IsTemplate) return true;
            try
            {
                ICollection<ElementId> nonControlled = view.GetNonControlledTemplateParameterIds();
                ElementId filtersParam = new ElementId(BuiltInParameter.VIS_GRAPHICS_FILTERS);
                return !nonControlled.Any(id => id == filtersParam);
            }
            catch (Exception)
            {
                // Kalau API menolak, jangan blokir alur kerja - anggap terkontrol.
                return true;
            }
        }

        /// <summary>
        /// ElementId parameter untuk dipakai di rule. Hanya parameter yang benar-benar
        /// filterable untuk kombinasi kategori tersebut yang valid.
        /// </summary>
        public static ElementId ResolveFilterableParameterId(
            Document doc, ICollection<ElementId> categoryIds, string parameterName)
        {
            if (doc == null || categoryIds == null || categoryIds.Count == 0) return ElementId.InvalidElementId;
            if (string.IsNullOrWhiteSpace(parameterName)) return ElementId.InvalidElementId;

            string wanted = parameterName.Trim();

            ICollection<ElementId> filterable;
            try
            {
                filterable = ParameterFilterUtilities.GetFilterableParametersInCommon(doc, categoryIds);
            }
            catch (Exception)
            {
                return ElementId.InvalidElementId;
            }

            foreach (ElementId id in filterable)
            {
                if (string.Equals(GetParameterName(doc, id), wanted, StringComparison.OrdinalIgnoreCase))
                    return id;
            }
            return ElementId.InvalidElementId;
        }

        public static string GetParameterName(Document doc, ElementId parameterId)
        {
            if (parameterId == null || parameterId == ElementId.InvalidElementId) return null;

            if (parameterId.Value < 0)
            {
                try
                {
                    return LabelUtils.GetLabelFor((BuiltInParameter)parameterId.Value);
                }
                catch (Exception)
                {
                    // Sebagian BuiltInParameter tidak punya label; abaikan.
                    return null;
                }
            }

            ParameterElement pe = doc.GetElement(parameterId) as ParameterElement;
            return pe != null ? pe.Name : null;
        }

        /// <summary>Nama semua parameter filterable, untuk dropdown "Parameter".</summary>
        public static List<string> ListFilterableParameterNames(Document doc, ICollection<ElementId> categoryIds)
        {
            List<string> names = new List<string>();
            if (doc == null || categoryIds == null || categoryIds.Count == 0) return names;

            ICollection<ElementId> filterable;
            try
            {
                filterable = ParameterFilterUtilities.GetFilterableParametersInCommon(doc, categoryIds);
            }
            catch (Exception)
            {
                return names;
            }

            foreach (ElementId id in filterable)
            {
                string n = GetParameterName(doc, id);
                if (!string.IsNullOrWhiteSpace(n) && !names.Contains(n, StringComparer.OrdinalIgnoreCase))
                    names.Add(n);
            }

            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public static ParameterFilterElement FindByName(Document doc, string name)
        {
            if (doc == null || string.IsNullOrWhiteSpace(name)) return null;
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>()
                .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.Ordinal));
        }

        /// <summary>
        /// Buat atau update filter. Butuh transaction terbuka.
        /// </summary>
        public static ParameterFilterElement EnsureFilter(
            Document doc,
            string filterName,
            ICollection<ElementId> categoryIds,
            IList<FilterRule> rules,
            RuleLogic logic)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            if (string.IsNullOrWhiteSpace(filterName)) throw new ArgumentException("Nama filter kosong.");
            if (categoryIds == null || categoryIds.Count == 0) throw new ArgumentException("Kategori belum dipilih.");
            if (rules == null || rules.Count == 0) throw new ArgumentException("Rule belum diisi.");

            ParameterFilterElement pfe = FindByName(doc, filterName);
            if (pfe == null)
                pfe = ParameterFilterElement.Create(doc, filterName, categoryIds);
            else
                pfe.SetCategories(categoryIds);

            ElementFilter elementFilter = BuildElementFilter(rules, logic);
            pfe.SetElementFilter(elementFilter);
            return pfe;
        }

        private static ElementFilter BuildElementFilter(IList<FilterRule> rules, RuleLogic logic)
        {
            if (rules.Count == 1 || logic == RuleLogic.And)
            {
                // ElementParameterFilter dengan beberapa rule = AND.
                return new ElementParameterFilter(rules);
            }

            List<ElementFilter> parts = new List<ElementFilter>();
            foreach (FilterRule r in rules) parts.Add(new ElementParameterFilter(r));
            return new LogicalOrFilter(parts);
        }

        /// <summary>Pasang filter ke view dan set override-nya. Butuh transaction terbuka.</summary>
        public static void ApplyToView(View view, ParameterFilterElement pfe, OverrideGraphicSettings ogs, bool visible = true)
        {
            if (view == null) throw new ArgumentNullException("view");
            if (pfe == null) throw new ArgumentNullException("pfe");

            if (!view.AreGraphicsOverridesAllowed())
                throw new InvalidOperationException("View '" + view.Name + "' tidak mengizinkan graphic override.");

            if (!view.GetFilters().Any(id => id == pfe.Id))
                view.AddFilter(pfe.Id);

            view.SetFilterOverrides(pfe.Id, ogs);
            view.SetFilterVisibility(pfe.Id, visible);
        }

        public static void RemoveFromView(View view, ParameterFilterElement pfe)
        {
            if (view == null || pfe == null) return;
            if (view.GetFilters().Any(id => id == pfe.Id))
                view.RemoveFilter(pfe.Id);
        }

        /// <summary>Nama filter dari pola di config.</summary>
        public static string BuildFilterName(ColoringConfig config, PresetSpec preset, IEnumerable<string> categoryTokens)
        {
            // Nama eksplisit menang atas pola: itu satu-satunya cara menempelkan
            // preset ke filter yang sudah ada di view template.
            if (preset != null && !string.IsNullOrWhiteSpace(preset.FilterName))
                return preset.FilterName.Trim();

            return BuildAutoFilterName(config, preset, categoryTokens);
        }

        /// <summary>Nama dari pola, mengabaikan override. Dipakai UI untuk menampilkan "Auto:".</summary>
        public static string BuildAutoFilterName(ColoringConfig config, PresetSpec preset, IEnumerable<string> categoryTokens)
        {
            string pattern = string.IsNullOrWhiteSpace(config.NamePattern)
                ? "{prefix}_E_ServiceType_{service}_{cats}"
                : config.NamePattern;

            string service = string.IsNullOrWhiteSpace(preset.Service) ? Sanitize(preset.Value) : preset.Service;

            return pattern
                .Replace("{prefix}", config.Prefix ?? string.Empty)
                .Replace("{service}", service ?? string.Empty)
                .Replace("{value}", Sanitize(preset.Value) ?? string.Empty)
                .Replace("{driver}", Sanitize(config.DriverParameter) ?? string.Empty)
                .Replace("{cats}", CategoryHelper.BuildCategoryNameToken(categoryTokens))
                .Trim('_', ' ');
        }

        private static string Sanitize(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            // Karakter ini dilarang di nama elemen Revit.
            foreach (char c in new[] { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' })
                s = s.Replace(c, '-');
            return s.Trim().Replace(' ', '_');
        }

        /// <summary>Filter yang dikelola add-in ini, dikenali dari prefix config.</summary>
        /// <summary>
        /// Nama semua filter di model, tanpa penyaringan prefix. Dipakai editor preset
        /// untuk menawarkan filter yang sudah ada di template - termasuk yang dibuat
        /// orang lain di luar add-in ini.
        /// </summary>
        public static List<string> ListAllFilterNames(Document doc)
        {
            if (doc == null) return new List<string>();
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>()
                .Select(f => f.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<ParameterFilterElement> ListManagedFilters(Document doc, ColoringConfig config)
        {
            List<ParameterFilterElement> all = new FilteredElementCollector(doc)
                .OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>()
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (config == null || string.IsNullOrWhiteSpace(config.Prefix)) return all;

            List<ParameterFilterElement> managed = all
                .Where(f => f.Name.StartsWith(config.Prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();

            return managed.Count > 0 ? managed : all;
        }

        /// <summary>View (termasuk template) yang memakai filter tersebut.</summary>
        public static List<View> FindViewsUsingFilter(Document doc, ElementId filterId)
        {
            List<View> result = new List<View>();
            foreach (View v in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>())
            {
                if (!v.AreGraphicsOverridesAllowed()) continue;
                try
                {
                    if (v.GetFilters().Any(id => id == filterId)) result.Add(v);
                }
                catch (Exception)
                {
                    // Beberapa view menolak GetFilters; lewati.
                }
            }
            return result;
        }
    }

    public enum RuleLogic
    {
        And,
        Or
    }
}
