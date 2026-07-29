using System.Collections.Generic;
using Autodesk.Revit.DB;
using CableTrayColoring.Core;

namespace CableTrayColoring.UI
{
    /// <summary>Satu rule di dialog: parameter + operator + nilai.</summary>
    internal sealed class RuleSpec
    {
        internal string ParameterName;
        internal RuleOperator Operator = RuleOperator.Equals;
        internal string Value;
    }

    /// <summary>
    /// Hasil dialog New Filter. Command yang membuka dialog hanya perlu
    /// mengeksekusi objek ini di dalam satu transaction.
    /// </summary>
    internal sealed class FilterRequest
    {
        internal string FilterName;
        internal List<string> CategoryTokens = new List<string>();
        internal List<RuleSpec> Rules = new List<RuleSpec>();
        internal RuleLogic Logic = RuleLogic.And;

        internal bool UseLineColor = true;
        internal int[] LineColor;
        internal string LinePattern = "Solid";

        internal bool UseSurfaceColor;
        internal int[] SurfaceColor;

        internal int Transparency;
        internal bool Halftone;

        /// <summary>View / view template yang akan menerima filter.</summary>
        internal List<ElementId> TargetViewIds = new List<ElementId>();

        /// <summary>Isi driver parameter di elemen terpilih dengan nilai rule pertama.</summary>
        internal bool TagSelection;

        /// <summary>Simpan setelan ini sebagai preset baru di config.</summary>
        internal bool SaveAsPreset;
        internal string PresetService;
    }
}
