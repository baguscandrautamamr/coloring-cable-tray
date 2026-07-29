using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Material adalah satu-satunya jalur warna yang ikut ke IFC dan NWC.
    /// Yang dibaca IFC adalah shading color (Material.Color), bukan render appearance.
    /// </summary>
    public static class MaterialService
    {
        public static Material FindByName(Document doc, string name)
        {
            if (doc == null || string.IsNullOrWhiteSpace(name)) return null;
            string wanted = name.Trim();
            return new FilteredElementCollector(doc)
                .OfClass(typeof(Material))
                .Cast<Material>()
                .FirstOrDefault(m => string.Equals(m.Name, wanted, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Buat material kalau belum ada, lalu selaraskan shading color-nya dengan
        /// config. Idempotent - tidak pernah menghasilkan "CT_LV 1". Butuh transaction.
        /// </summary>
        public static Material EnsureMaterial(
            Document doc, string name, Color shadingColor, int transparency, string materialClass)
        {
            if (doc == null) throw new ArgumentNullException("doc");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Nama material kosong.");

            string wanted = name.Trim();
            Material material = FindByName(doc, wanted);

            if (material == null)
            {
                ElementId id = Material.Create(doc, wanted);
                material = doc.GetElement(id) as Material;
                if (material == null)
                    throw new InvalidOperationException("Gagal membuat material '" + wanted + "'.");
            }

            if (shadingColor != null)
            {
                // Kalau ini true, Revit mengabaikan Material.Color dan ikut render
                // appearance - itu penyebab IFC tetap abu-abu.
                if (material.UseRenderAppearanceForShading)
                    material.UseRenderAppearanceForShading = false;

                if (!SameColor(material.Color, shadingColor))
                    material.Color = shadingColor;
            }

            int t = transparency < 0 ? 0 : (transparency > 100 ? 100 : transparency);
            if (material.Transparency != t) material.Transparency = t;

            if (!string.IsNullOrWhiteSpace(materialClass) &&
                !string.Equals(material.MaterialClass, materialClass, StringComparison.Ordinal))
            {
                try
                {
                    material.MaterialClass = materialClass;
                }
                catch (Exception)
                {
                    // MaterialClass bisa ditolak untuk nilai tertentu; bukan hal kritis.
                }
            }

            return material;
        }

        private static bool SameColor(Color a, Color b)
        {
            if (a == null || b == null) return false;
            if (!a.IsValid || !b.IsValid) return false;
            return a.Red == b.Red && a.Green == b.Green && a.Blue == b.Blue;
        }

        public static bool ColorMatches(Material material, Color expected)
        {
            if (material == null || expected == null) return false;
            if (material.UseRenderAppearanceForShading) return false;
            return SameColor(material.Color, expected);
        }

        public static List<string> ListMaterialNames(Document doc)
        {
            if (doc == null) return new List<string>();
            return new FilteredElementCollector(doc)
                .OfClass(typeof(Material))
                .Cast<Material>()
                .Select(m => m.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
