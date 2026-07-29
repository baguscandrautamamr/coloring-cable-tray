using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;
using CableTrayColoring.UI;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Eksekusi pembuatan filter. Semua penulisan model lewat sini supaya
    /// perilaku New Filter, Presets, dan Deploy Standard benar-benar sama.
    /// </summary>
    internal static class FilterExecutor
    {
        internal sealed class ExecutionResult
        {
            internal int FiltersCreated;
            internal int FiltersUpdated;
            internal int ViewsTouched;
            internal readonly List<string> Warnings = new List<string>();
            internal TaggingService.TagSummary TagSummary;
        }

        /// <summary>Butuh transaction terbuka.</summary>
        internal static ExecutionResult Execute(Document doc, FilterRequest request)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            if (request == null) throw new ArgumentNullException("request");

            ExecutionResult result = new ExecutionResult();

            List<ElementId> categoryIds = CategoryHelper.ToCategoryIds(request.CategoryTokens);
            if (categoryIds.Count == 0) throw new InvalidOperationException("Kategori target kosong.");

            List<FilterRule> rules = new List<FilterRule>();
            foreach (RuleSpec rule in request.Rules)
            {
                ElementId parameterId =
                    FilterService.ResolveFilterableParameterId(doc, categoryIds, rule.ParameterName);

                if (parameterId == ElementId.InvalidElementId)
                    throw new InvalidOperationException(
                        "Parameter '" + rule.ParameterName + "' tidak filterable untuk kategori yang dipilih.");

                rules.Add(RuleOperators.CreateRule(rule.Operator, parameterId, rule.Value));
            }

            bool existed = FilterService.FindByName(doc, request.FilterName) != null;
            ParameterFilterElement filter =
                FilterService.EnsureFilter(doc, request.FilterName, categoryIds, rules, request.Logic);

            if (existed) result.FiltersUpdated++;
            else result.FiltersCreated++;

            OverrideGraphicSettings ogs = GraphicsHelper.Build(
                doc,
                request.UseLineColor ? GraphicsHelper.ToColor(request.LineColor) : null,
                request.LinePattern,
                request.UseSurfaceColor ? GraphicsHelper.ToColor(request.SurfaceColor) : null,
                request.Transparency,
                request.Halftone);

            foreach (ElementId viewId in request.TargetViewIds)
            {
                View view = doc.GetElement(viewId) as View;
                if (view == null) continue;

                try
                {
                    FilterService.ApplyToView(view, filter, ogs);
                    result.ViewsTouched++;

                    if (view.IsTemplate && !FilterService.FiltersControlledByTemplate(view))
                        result.Warnings.Add("Template '" + view.Name + "': Filters di-uncheck, " +
                                            "jadi filter belum menyebar ke view yang memakainya.");
                }
                catch (Exception ex)
                {
                    result.Warnings.Add("View '" + view.Name + "': " + ex.Message);
                }
            }

            return result;
        }

        /// <summary>
        /// FilterRequest untuk satu preset config, target ke view yang diberikan.
        /// </summary>
        internal static FilterRequest BuildRequest(
            ColoringConfig config, PresetSpec preset, IEnumerable<ElementId> targetViewIds)
        {
            List<string> categories = preset.Categories ?? config.DefaultCategories;

            FilterRequest request = new FilterRequest
            {
                FilterName = FilterService.BuildFilterName(config, preset, categories),
                CategoryTokens = new List<string>(categories),
                Logic = RuleLogic.And,
                UseLineColor = preset.LineColor != null,
                LineColor = preset.LineColor,
                LinePattern = string.IsNullOrWhiteSpace(preset.LinePattern) ? "Solid" : preset.LinePattern,
                UseSurfaceColor = preset.SurfaceColor != null,
                SurfaceColor = preset.SurfaceColor,
                Transparency = preset.Transparency ?? 0,
                Halftone = preset.Halftone,
                TargetViewIds = targetViewIds != null ? targetViewIds.ToList() : new List<ElementId>()
            };

            request.Rules.Add(new RuleSpec
            {
                ParameterName = config.DriverParameter,
                Operator = RuleOperators.Parse(config.DefaultOperator),
                Value = preset.Value
            });

            return request;
        }
    }
}
