using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Telusuri satu run lewat connector. Ini yang menyelesaikan masalah
    /// "fitting abu-abu" secara struktural: elbow/tee ikut ter-tag karena
    /// tersambung, bukan karena di-klik manual.
    /// </summary>
    public static class RunTraversal
    {
        /// <summary>
        /// Semua elemen yang tersambung ke seed (termasuk seed), dibatasi ke
        /// kategori target. BFS, tahan terhadap loop.
        ///
        /// Penelusuran hanya lewat connector cable tray / conduit. Lighting fixture
        /// dan device juga punya connector, tapi connector listrik: AllRefs di sana
        /// mengembalikan seluruh anggota circuit, bukan tetangga fisik, jadi satu klik
        /// bisa menjalar sampai ke panel. Untuk kategori itu seed dikembalikan sendirian.
        /// </summary>
        public static List<ElementId> CollectConnectedRun(
            Document doc, ElementId seedId, ICollection<BuiltInCategory> categories, int maxElements = 20000)
        {
            List<ElementId> ordered = new List<ElementId>();
            if (doc == null || seedId == null || seedId == ElementId.InvalidElementId) return ordered;

            HashSet<ElementId> visited = new HashSet<ElementId>();
            Queue<ElementId> queue = new Queue<ElementId>();
            queue.Enqueue(seedId);

            while (queue.Count > 0 && ordered.Count < maxElements)
            {
                ElementId id = queue.Dequeue();
                if (!visited.Add(id)) continue;

                Element element = doc.GetElement(id);
                if (element == null) continue;
                if (!CategoryHelper.IsTargetCategory(element, categories)) continue;

                ordered.Add(id);

                // Device / fixture berdiri sendiri - jangan menelusuri keluar dari sana.
                if (!CategoryHelper.SupportsRunTraversal(element)) continue;

                ConnectorManager manager = GetConnectorManager(element);
                if (manager == null) continue;

                foreach (Connector connector in manager.Connectors)
                {
                    if (!IsContainmentConnector(connector)) continue;

                    ConnectorSet refs;
                    try
                    {
                        refs = connector.AllRefs;
                    }
                    catch (Exception)
                    {
                        // Connector tanpa referensi valid; lewati.
                        continue;
                    }

                    foreach (Connector reference in refs)
                    {
                        Element owner = reference.Owner;
                        if (owner == null) continue;
                        if (owner.Id == id) continue;
                        if (visited.Contains(owner.Id)) continue;
                        if (!CategoryHelper.IsTargetCategory(owner, categories)) continue;
                        if (!CategoryHelper.SupportsRunTraversal(owner)) continue;
                        queue.Enqueue(owner.Id);
                    }
                }
            }

            return ordered;
        }

        /// <summary>
        /// Connector cable tray / conduit saja. Connector listrik sengaja ditolak:
        /// yang di ujungnya adalah anggota circuit, bukan elemen yang bersambungan
        /// secara fisik.
        /// </summary>
        public static bool IsContainmentConnector(Connector connector)
        {
            if (connector == null) return false;
            try
            {
                return connector.Domain == Domain.DomainCableTrayConduit;
            }
            catch (Exception)
            {
                // Connector yang menolak ditanya domain-nya tidak layak ditelusuri.
                return false;
            }
        }

        public static ConnectorManager GetConnectorManager(Element element)
        {
            MEPCurve curve = element as MEPCurve;
            if (curve != null) return curve.ConnectorManager;

            FamilyInstance instance = element as FamilyInstance;
            if (instance != null && instance.MEPModel != null) return instance.MEPModel.ConnectorManager;

            return null;
        }

        /// <summary>
        /// Fitting yang belum punya nilai driver, tapi tetangganya punya. Ini
        /// kandidat "inherit dari tray terdekat" yang dipakai Audit. Hanya berlaku
        /// untuk tray/conduit - device tidak punya tetangga fisik untuk diwarisi.
        /// </summary>
        public static Dictionary<ElementId, string> FindInheritableValues(
            Document doc, ICollection<BuiltInCategory> categories, string driverParameter)
        {
            Dictionary<ElementId, string> result = new Dictionary<ElementId, string>();

            List<BuiltInCategory> traversable = CategoryHelper.TraversableSubset(categories);
            if (traversable.Count == 0) return result;

            foreach (Element element in CategoryHelper.CollectElements(doc, traversable))
            {
                string own = DriverService.Read(element, driverParameter);
                if (!string.IsNullOrWhiteSpace(own)) continue;

                ConnectorManager manager = GetConnectorManager(element);
                if (manager == null) continue;

                string inherited = null;
                bool conflict = false;

                foreach (Connector connector in manager.Connectors)
                {
                    if (!IsContainmentConnector(connector)) continue;

                    ConnectorSet refs;
                    try { refs = connector.AllRefs; }
                    catch (Exception) { continue; }

                    foreach (Connector reference in refs)
                    {
                        Element owner = reference.Owner;
                        if (owner == null || owner.Id == element.Id) continue;
                        if (!CategoryHelper.IsTargetCategory(owner, traversable)) continue;

                        string neighbour = DriverService.Read(owner, driverParameter);
                        if (string.IsNullOrWhiteSpace(neighbour)) continue;

                        if (inherited == null) inherited = neighbour;
                        else if (!string.Equals(inherited, neighbour, StringComparison.OrdinalIgnoreCase)) conflict = true;
                    }
                }

                // Tetangga saling bertentangan -> jangan menebak, biarkan user yang putuskan.
                if (inherited != null && !conflict) result[element.Id] = inherited;
            }

            return result;
        }
    }
}
