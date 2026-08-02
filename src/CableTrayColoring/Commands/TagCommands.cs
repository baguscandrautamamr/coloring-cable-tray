using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;
using CableTrayColoring.UI;
using RvtCanceled = Autodesk.Revit.Exceptions.OperationCanceledException;

namespace CableTrayColoring.Commands
{
    /// <summary>Batasi pick ke kategori target saja.</summary>
    internal sealed class CategorySelectionFilter : ISelectionFilter
    {
        private readonly List<BuiltInCategory> _categories;

        internal CategorySelectionFilter(IEnumerable<BuiltInCategory> categories)
        {
            _categories = new List<BuiltInCategory>(categories);
        }

        public bool AllowElement(Element elem)
        {
            return CategoryHelper.IsTargetCategory(elem, _categories);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return false;
        }
    }

    /// <summary>Nilai terakhir yang diambil Eyedropper, dipakai sebagai default brush.</summary>
    internal static class BrushState
    {
        internal static string LastValue;
    }

    /// <summary>
    /// Paint Run: klik satu tray, seluruh run yang tersambung (termasuk fitting)
    /// ikut ter-tag. Mode brush - dialog tidak muncul lagi tiap klik, tekan Esc
    /// untuk keluar.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class PaintRunCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            List<BuiltInCategory> categories = CommandSupport.TargetCategories(config);

            ValuePromptWindow prompt = ValuePromptWindow.Ask(
                CommandSupport.OwnerHandle(commandData),
                "Paint Run",
                "Klik satu cable tray; seluruh run yang tersambung akan diisi nilai ini. " +
                "Klik terus untuk run berikutnya, tekan Esc untuk berhenti. " +
                "Device, fixture, dan equipment tidak membentuk run - yang itu di-tag satu per satu.",
                config,
                DriverService.CollectUsedValues(doc, categories, config.DriverParameter).Keys,
                BrushState.LastValue,
                true);

            if (!prompt.Confirmed) return Result.Cancelled;

            string value = prompt.Value;
            bool wholeRun = prompt.IncludeConnectedRun;
            BrushState.LastValue = value;

            CategorySelectionFilter selectionFilter = new CategorySelectionFilter(categories);

            int runs = 0;
            int singles = 0;
            int written = 0;
            int unchanged = 0;
            List<string> notes = new List<string>();

            while (true)
            {
                Reference reference;
                try
                {
                    reference = uidoc.Selection.PickObject(
                        ObjectType.Element,
                        selectionFilter,
                        "Paint '" + value + "' - klik tray (Esc untuk selesai)");
                }
                catch (RvtCanceled)
                {
                    break;
                }
                catch (Exception ex)
                {
                    message = ex.Message;
                    CommandSupport.Error("Pemilihan gagal.", ex.Message);
                    return Result.Failed;
                }

                if (reference == null) break;

                Element seed = doc.GetElement(reference);
                if (seed == null) continue;

                // Device / fixture tidak tersambung jadi run; klik di sana selalu
                // nge-tag satu elemen, apa pun pilihan "seluruh run" di prompt.
                bool traversable = CategoryHelper.SupportsRunTraversal(seed);

                List<ElementId> ids = wholeRun && traversable
                    ? RunTraversal.CollectConnectedRun(doc, seed.Id, categories)
                    : new List<ElementId> { seed.Id };

                try
                {
                    using (Transaction t = new Transaction(doc, "CT: paint run"))
                    {
                        t.Start();
                        TaggingService.TagSummary summary =
                            TaggingService.Apply(doc, ids, config.DriverParameter, value);
                        t.Commit();

                        if (traversable) runs++; else singles++;
                        written += summary.Written;
                        unchanged += summary.Unchanged;
                        foreach (string note in summary.Notes)
                            if (!notes.Contains(note)) notes.Add(note);
                    }
                }
                catch (Exception ex)
                {
                    CommandSupport.Error("Gagal menulis nilai driver.", ex.Message);
                    return Result.Failed;
                }
            }

            if (runs == 0 && singles == 0) return Result.Cancelled;

            StringBuilder content = new StringBuilder();
            content.AppendLine("Nilai       : " + value);
            content.AppendLine("Run diwarnai: " + runs);
            if (singles > 0)
                content.AppendLine("Device/fixture di-tag satuan: " + singles);
            content.AppendLine("Elemen baru : " + written);
            content.AppendLine("Sudah benar : " + unchanged);
            content.Append(CommandSupport.JoinWarnings(notes));

            CommandSupport.Info("Paint Run selesai.", content.ToString());
            return Result.Succeeded;
        }
    }

    /// <summary>Isi nilai driver di elemen yang sudah terpilih.</summary>
    [Transaction(TransactionMode.Manual)]
    public class TagSelectionCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            List<BuiltInCategory> categories = CommandSupport.TargetCategories(config);

            ICollection<ElementId> selection = uidoc.Selection.GetElementIds();
            List<ElementId> targets = new List<ElementId>();
            foreach (ElementId id in selection)
            {
                Element element = doc.GetElement(id);
                if (CategoryHelper.IsTargetCategory(element, categories)) targets.Add(id);
            }

            if (targets.Count == 0)
            {
                CommandSupport.Error("Belum ada elemen target yang terpilih.",
                    "Pilih cable tray / fitting dulu, lalu jalankan Tag Selection. " +
                    "Kalau ingin klik satu-satu, pakai Paint Run.");
                return Result.Cancelled;
            }

            ValuePromptWindow prompt = ValuePromptWindow.Ask(
                CommandSupport.OwnerHandle(commandData),
                "Tag Selection",
                targets.Count + " elemen target terpilih (dari " + selection.Count + " elemen).",
                config,
                DriverService.CollectUsedValues(doc, categories, config.DriverParameter).Keys,
                BrushState.LastValue,
                false);

            if (!prompt.Confirmed) return Result.Cancelled;
            BrushState.LastValue = prompt.Value;

            try
            {
                TaggingService.TagSummary summary;
                using (Transaction t = new Transaction(doc, "CT: tag selection"))
                {
                    t.Start();
                    summary = TaggingService.Apply(doc, targets, config.DriverParameter, prompt.Value);
                    t.Commit();
                }

                CommandSupport.Info(
                    "Tag selection: " + summary,
                    "Nilai: " + prompt.Value + CommandSupport.JoinWarnings(summary.Notes));
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Gagal menulis nilai driver.", ex.Message);
                return Result.Failed;
            }
        }
    }

    /// <summary>Ambil nilai driver dari satu elemen, jadikan default brush.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class EyedropperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null)
            {
                CommandSupport.Error("Tidak ada dokumen aktif.");
                return Result.Cancelled;
            }

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            List<BuiltInCategory> categories = CommandSupport.TargetCategories(config);

            Reference reference;
            try
            {
                reference = uidoc.Selection.PickObject(
                    ObjectType.Element,
                    new CategorySelectionFilter(categories),
                    "Klik elemen untuk mengambil nilai " + config.DriverParameter);
            }
            catch (RvtCanceled)
            {
                return Result.Cancelled;
            }

            Element element = reference != null ? doc.GetElement(reference) : null;
            if (element == null) return Result.Cancelled;

            string value = DriverService.Read(element, config.DriverParameter);
            if (string.IsNullOrWhiteSpace(value))
            {
                CommandSupport.Error(
                    "Elemen ini belum punya nilai " + config.DriverParameter + ".",
                    "Element Id: " + element.Id);
                return Result.Succeeded;
            }

            BrushState.LastValue = value;
            CommandSupport.Info(
                config.DriverParameter + " = " + value,
                "Nilai ini otomatis jadi default di Paint Run dan Tag Selection.");
            return Result.Succeeded;
        }
    }
}
