using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Baca / tulis driver parameter di elemen. Semua akses lewat sini supaya
    /// perilakunya konsisten: hanya parameter instance yang boleh ditulis, karena
    /// menulis ke type parameter akan mengubah semua tray bertipe sama.
    /// </summary>
    public static class DriverService
    {
        public static bool IsCommentsParameter(string parameterName)
        {
            return string.Equals(parameterName, "Comments", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Ambil parameter instance dengan nama tersebut, null kalau tidak ada.</summary>
        public static Parameter GetInstanceParameter(Element element, string parameterName)
        {
            if (element == null || string.IsNullOrWhiteSpace(parameterName)) return null;

            if (IsCommentsParameter(parameterName))
            {
                Parameter builtIn = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                if (builtIn != null) return builtIn;
            }

            // LookupParameter pada instance tidak melihat type parameter - itu memang
            // yang kita mau: type parameter tidak boleh jadi target tulis.
            return element.LookupParameter(parameterName);
        }

        public static string Read(Element element, string parameterName)
        {
            Parameter p = GetInstanceParameter(element, parameterName);
            if (p == null || p.StorageType != StorageType.String) return null;
            return p.AsString();
        }

        /// <summary>
        /// Tulis nilai driver. Idempotent: kalau nilainya sudah sama, tidak ada
        /// perubahan model. Butuh transaction terbuka.
        /// </summary>
        public static WriteResult Write(Element element, string parameterName, string value)
        {
            Parameter p = GetInstanceParameter(element, parameterName);
            if (p == null) return WriteResult.ParameterMissing;
            if (p.IsReadOnly) return WriteResult.ReadOnly;
            if (p.StorageType != StorageType.String) return WriteResult.WrongStorageType;

            string current = p.AsString();
            if (string.Equals(current ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal))
                return WriteResult.Unchanged;

            return p.Set(value ?? string.Empty) ? WriteResult.Written : WriteResult.Failed;
        }

        public enum WriteResult
        {
            Written,
            Unchanged,
            ParameterMissing,
            ReadOnly,
            WrongStorageType,
            Failed
        }

        public static bool IsSuccess(WriteResult r)
        {
            return r == WriteResult.Written || r == WriteResult.Unchanged;
        }

        /// <summary>
        /// Deteksi jebakan "Service Type ternyata type parameter": kalau parameter
        /// tidak ada di instance tapi ada di type-nya, Paint Run akan tampak diam
        /// padahal sebenarnya salah target.
        /// </summary>
        public static bool ExistsOnTypeOnly(Document doc, Element element, string parameterName)
        {
            if (doc == null || element == null) return false;
            if (GetInstanceParameter(element, parameterName) != null) return false;

            ElementId typeId = element.GetTypeId();
            if (typeId == null || typeId == ElementId.InvalidElementId) return false;

            Element type = doc.GetElement(typeId);
            return type != null && type.LookupParameter(parameterName) != null;
        }

        /// <summary>Nilai driver unik yang benar-benar dipakai di model, terurut.</summary>
        public static SortedDictionary<string, int> CollectUsedValues(
            Document doc, IEnumerable<BuiltInCategory> categories, string parameterName)
        {
            SortedDictionary<string, int> counts = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Element e in CategoryHelper.CollectElements(doc, categories))
            {
                string v = Read(e, parameterName);
                if (string.IsNullOrWhiteSpace(v)) continue;
                int n;
                counts.TryGetValue(v, out n);
                counts[v] = n + 1;
            }
            return counts;
        }
    }
}
