using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Operator string yang didukung filter. Hanya operator teks + has/has-no value:
    /// driver parameter selalu Text, dan overload numerik di API sudah berubah
    /// beberapa kali antar versi.
    /// </summary>
    public enum RuleOperator
    {
        Equals,
        NotEquals,
        Contains,
        NotContains,
        BeginsWith,
        EndsWith,
        HasValue,
        HasNoValue
    }

    public static class RuleOperators
    {
        private static readonly Dictionary<RuleOperator, string> Labels = new Dictionary<RuleOperator, string>
        {
            { RuleOperator.Equals,      "equals" },
            { RuleOperator.NotEquals,   "does not equal" },
            { RuleOperator.Contains,    "contains" },
            { RuleOperator.NotContains, "does not contain" },
            { RuleOperator.BeginsWith,  "begins with" },
            { RuleOperator.EndsWith,    "ends with" },
            { RuleOperator.HasValue,    "has a value" },
            { RuleOperator.HasNoValue,  "has no value" }
        };

        public static IEnumerable<RuleOperator> AllOperators
        {
            get { return Labels.Keys; }
        }

        public static string Label(RuleOperator op)
        {
            string s;
            return Labels.TryGetValue(op, out s) ? s : op.ToString();
        }

        public static RuleOperator Parse(string text, RuleOperator fallback = RuleOperator.Equals)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string t = text.Trim();
            foreach (KeyValuePair<RuleOperator, string> kv in Labels)
            {
                if (string.Equals(kv.Value, t, StringComparison.OrdinalIgnoreCase)) return kv.Key;
                if (string.Equals(kv.Key.ToString(), t, StringComparison.OrdinalIgnoreCase)) return kv.Key;
            }
            return fallback;
        }

        /// <summary>True kalau operator butuh nilai teks.</summary>
        public static bool NeedsValue(RuleOperator op)
        {
            return op != RuleOperator.HasValue && op != RuleOperator.HasNoValue;
        }

        /// <summary>
        /// Bangun FilterRule. Catatan: overload caseSensitive sudah dihapus dari API,
        /// rule string sekarang case-insensitive.
        /// </summary>
        public static FilterRule CreateRule(RuleOperator op, ElementId parameterId, string value)
        {
            string v = value ?? string.Empty;
            switch (op)
            {
                case RuleOperator.Equals:      return ParameterFilterRuleFactory.CreateEqualsRule(parameterId, v);
                case RuleOperator.NotEquals:   return ParameterFilterRuleFactory.CreateNotEqualsRule(parameterId, v);
                case RuleOperator.Contains:    return ParameterFilterRuleFactory.CreateContainsRule(parameterId, v);
                case RuleOperator.NotContains: return ParameterFilterRuleFactory.CreateNotContainsRule(parameterId, v);
                case RuleOperator.BeginsWith:  return ParameterFilterRuleFactory.CreateBeginsWithRule(parameterId, v);
                case RuleOperator.EndsWith:    return ParameterFilterRuleFactory.CreateEndsWithRule(parameterId, v);
                case RuleOperator.HasValue:    return ParameterFilterRuleFactory.CreateHasValueParameterRule(parameterId);
                case RuleOperator.HasNoValue:  return ParameterFilterRuleFactory.CreateHasNoValueParameterRule(parameterId);
                default:
                    throw new NotSupportedException("Operator tidak didukung: " + op);
            }
        }

        /// <summary>Nama test Navisworks yang setara, untuk generate search set XML.</summary>
        public static string NavisworksTest(RuleOperator op)
        {
            switch (op)
            {
                case RuleOperator.Equals:      return "equals";
                case RuleOperator.NotEquals:   return "not_equals";
                case RuleOperator.Contains:    return "contains";
                case RuleOperator.NotContains: return "not_contains";
                case RuleOperator.BeginsWith:  return "wildcard";
                case RuleOperator.EndsWith:    return "wildcard";
                case RuleOperator.HasValue:    return "defined";
                case RuleOperator.HasNoValue:  return "not_defined";
                default:                       return "equals";
            }
        }
    }
}
