using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;

namespace CableTrayColoring.Commands
{
    /// <summary>Hal-hal yang dibutuhkan hampir semua command.</summary>
    internal static class CommandSupport
    {
        internal const string DialogTitle = "Cable Tray Coloring";

        internal static ColoringConfig Config
        {
            get { return ConfigService.Current; }
        }

        internal static List<BuiltInCategory> TargetCategories(ColoringConfig config)
        {
            List<BuiltInCategory> cats = CategoryHelper.ToBuiltInCategories(config.DefaultCategories);
            if (cats.Count == 0)
            {
                cats.Add(BuiltInCategory.OST_CableTray);
                cats.Add(BuiltInCategory.OST_CableTrayFitting);
            }
            return cats;
        }

        internal static void Info(string mainInstruction, string content = null)
        {
            TaskDialog dialog = new TaskDialog(DialogTitle);
            dialog.MainInstruction = mainInstruction;
            if (!string.IsNullOrWhiteSpace(content)) dialog.MainContent = content;
            dialog.Show();
        }

        internal static void Error(string mainInstruction, string content = null)
        {
            TaskDialog dialog = new TaskDialog(DialogTitle);
            dialog.MainInstruction = mainInstruction;
            if (!string.IsNullOrWhiteSpace(content)) dialog.MainContent = content;
            dialog.MainIcon = TaskDialogIcon.TaskDialogIconWarning;
            dialog.Show();
        }

        /// <summary>
        /// True kalau dokumen bisa dimodifikasi. Family editor dan dokumen
        /// read-only tidak didukung.
        /// </summary>
        internal static bool CheckDocument(UIDocument uidoc)
        {
            if (uidoc == null || uidoc.Document == null)
            {
                Error("Tidak ada dokumen aktif.");
                return false;
            }

            if (uidoc.Document.IsFamilyDocument)
            {
                Error("Add-in ini bekerja di project document, bukan family editor.");
                return false;
            }

            if (uidoc.Document.IsReadOnly)
            {
                Error("Dokumen ini read-only.");
                return false;
            }

            return true;
        }

        internal static IntPtr OwnerHandle(ExternalCommandData commandData)
        {
            try
            {
                return commandData.Application.MainWindowHandle;
            }
            catch (Exception)
            {
                return IntPtr.Zero;
            }
        }

        /// <summary>Ringkas warning jadi satu blok teks, atau string kosong.</summary>
        internal static string JoinWarnings(IEnumerable<string> warnings)
        {
            if (warnings == null) return string.Empty;
            List<string> list = new List<string>(warnings);
            if (list.Count == 0) return string.Empty;
            return Environment.NewLine + Environment.NewLine + "Catatan:" + Environment.NewLine +
                   "- " + string.Join(Environment.NewLine + "- ", list);
        }
    }
}
