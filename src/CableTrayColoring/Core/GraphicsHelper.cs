using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.Core
{
    /// <summary>Bangun OverrideGraphicSettings dan cari pattern element.</summary>
    public static class GraphicsHelper
    {
        public static Color ToColor(int[] rgb)
        {
            if (rgb == null || rgb.Length < 3) return null;
            return new Color(Clamp(rgb[0]), Clamp(rgb[1]), Clamp(rgb[2]));
        }

        public static int[] FromColor(Color c)
        {
            if (c == null || !c.IsValid) return null;
            return new int[] { c.Red, c.Green, c.Blue };
        }

        private static byte Clamp(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        /// <summary>
        /// Line pattern by name. "Solid" (atau kosong) pakai pattern solid built-in,
        /// yang tidak punya LinePatternElement sendiri.
        /// </summary>
        public static ElementId ResolveLinePatternId(Document doc, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || string.Equals(name.Trim(), "Solid", StringComparison.OrdinalIgnoreCase))
                return LinePatternElement.GetSolidPatternId();

            LinePatternElement match = new FilteredElementCollector(doc)
                .OfClass(typeof(LinePatternElement))
                .Cast<LinePatternElement>()
                .FirstOrDefault(lp => string.Equals(lp.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

            return match != null ? match.Id : LinePatternElement.GetSolidPatternId();
        }

        /// <summary>
        /// Fill pattern solid untuk surface override. Cari berdasarkan flag IsSolidFill
        /// dulu, karena nama "Solid fill" berbeda di Revit non-Inggris.
        /// </summary>
        public static ElementId ResolveSolidFillPatternId(Document doc)
        {
            FillPatternElement solid = new FilteredElementCollector(doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(fp =>
                {
                    FillPattern pattern = fp.GetFillPattern();
                    return pattern != null && pattern.IsSolidFill &&
                           pattern.Target == FillPatternTarget.Drafting;
                });

            if (solid != null) return solid.Id;

            FillPatternElement byName =
                FillPatternElement.GetFillPatternElementByName(doc, FillPatternTarget.Drafting, "Solid fill");
            return byName != null ? byName.Id : ElementId.InvalidElementId;
        }

        /// <summary>Override graphics dari preset config.</summary>
        public static OverrideGraphicSettings Build(Document doc, PresetSpec preset)
        {
            if (preset == null) throw new ArgumentNullException("preset");
            return Build(doc,
                ToColor(preset.LineColor),
                preset.LinePattern,
                ToColor(preset.SurfaceColor),
                preset.Transparency ?? 0,
                preset.Halftone);
        }

        public static OverrideGraphicSettings Build(
            Document doc,
            Color lineColor,
            string linePatternName,
            Color surfaceColor,
            int transparency,
            bool halftone)
        {
            OverrideGraphicSettings ogs = new OverrideGraphicSettings();

            if (lineColor != null)
            {
                ogs.SetProjectionLineColor(lineColor);
                ogs.SetCutLineColor(lineColor);
                ElementId lpId = ResolveLinePatternId(doc, linePatternName);
                if (lpId != ElementId.InvalidElementId)
                {
                    ogs.SetProjectionLinePatternId(lpId);
                    ogs.SetCutLinePatternId(lpId);
                }
            }

            if (surfaceColor != null)
            {
                ElementId solidFill = ResolveSolidFillPatternId(doc);
                if (solidFill != ElementId.InvalidElementId)
                {
                    ogs.SetSurfaceForegroundPatternId(solidFill);
                    ogs.SetSurfaceForegroundPatternVisible(true);
                    ogs.SetCutForegroundPatternId(solidFill);
                    ogs.SetCutForegroundPatternVisible(true);
                }
                ogs.SetSurfaceForegroundPatternColor(surfaceColor);
                ogs.SetCutForegroundPatternColor(surfaceColor);
            }

            int t = transparency < 0 ? 0 : (transparency > 100 ? 100 : transparency);
            ogs.SetSurfaceTransparency(t);
            ogs.SetHalftone(halftone);

            return ogs;
        }

        /// <summary>Warna WPF dari RGB config, untuk swatch di dialog.</summary>
        public static System.Windows.Media.Color ToMediaColor(int[] rgb)
        {
            if (rgb == null || rgb.Length < 3) return System.Windows.Media.Colors.Transparent;
            return System.Windows.Media.Color.FromRgb(Clamp(rgb[0]), Clamp(rgb[1]), Clamp(rgb[2]));
        }

        public static int[] ToRgb(System.Windows.Media.Color c)
        {
            return new int[] { c.R, c.G, c.B };
        }

        /// <summary>Daftar nama line pattern di model, untuk dropdown.</summary>
        public static List<string> ListLinePatternNames(Document doc)
        {
            List<string> names = new List<string> { "Solid" };
            if (doc == null) return names;

            IEnumerable<string> fromModel = new FilteredElementCollector(doc)
                .OfClass(typeof(LinePatternElement))
                .Cast<LinePatternElement>()
                .Select(lp => lp.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

            foreach (string n in fromModel)
                if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);

            return names;
        }
    }
}
