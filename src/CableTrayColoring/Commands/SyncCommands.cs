using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;
using CableTrayColoring.UI;

namespace CableTrayColoring.Commands
{
    /// <summary>Pre-flight sebelum export. Bisa langsung lanjut ke bind parameter.</summary>
    [Transaction(TransactionMode.Manual)]
    public class PreflightCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            List<BuiltInCategory> categories = CommandSupport.TargetCategories(config);

            PreflightService.PreflightResult result =
                PreflightService.Run(doc, uidoc.ActiveView, config, categories);

            bool fix = ReportWindow.Show(
                CommandSupport.OwnerHandle(commandData),
                "Pre-flight",
                "Config: " + (string.IsNullOrEmpty(ConfigService.LoadedFrom) ? "(default bawaan)" : ConfigService.LoadedFrom),
                result.Report(),
                "Bind parameter sekarang");

            if (!fix) return Result.Succeeded;

            return BindParametersCommand.BindNow(commandData, doc, config, categories, ref message);
        }
    }

    /// <summary>
    /// Bind IfcSingleMaterialOverride (dan CT_Service kalau dipakai sebagai driver)
    /// sebagai parameter instance ke semua kategori target.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class BindParametersCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            ColoringConfig config = CommandSupport.Config;
            return BindNow(commandData, uidoc.Document, config, CommandSupport.TargetCategories(config), ref message);
        }

        internal static Result BindNow(
            ExternalCommandData commandData,
            Document doc,
            ColoringConfig config,
            List<BuiltInCategory> categories,
            ref string message)
        {
            Autodesk.Revit.ApplicationServices.Application app = commandData.Application.Application;

            List<string> parameters = new List<string> { config.IfcOverrideParameter };

            // Kalau driver bukan built-in Comments, dia juga perlu ada sebagai
            // shared parameter instance.
            if (!DriverService.IsCommentsParameter(config.DriverParameter) &&
                !string.IsNullOrWhiteSpace(config.DriverParameter))
                parameters.Add(config.DriverParameter);

            StringBuilder log = new StringBuilder();
            bool anyFailure = false;

            try
            {
                using (Transaction t = new Transaction(doc, "CT: bind shared parameters"))
                {
                    t.Start();

                    foreach (string parameterName in parameters)
                    {
                        string detail;
                        SharedParameterService.BindResult result = SharedParameterService.EnsureInstanceBinding(
                            doc, app, parameterName, config.SharedParameterGroup, categories,
                            config.SharedParameterFile, out detail);

                        log.AppendLine(parameterName + ": " + result);
                        if (!string.IsNullOrWhiteSpace(detail)) log.AppendLine("  " + detail);

                        if (result == SharedParameterService.BindResult.Failed ||
                            result == SharedParameterService.BindResult.BoundAsTypeParameter)
                            anyFailure = true;
                    }

                    t.Commit();
                }
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Bind parameter gagal.", ex.Message);
                return Result.Failed;
            }

            log.AppendLine();
            log.AppendLine("Shared parameter file:");
            log.AppendLine("  " + (string.IsNullOrWhiteSpace(config.SharedParameterFile)
                ? SharedParameterService.DefaultSharedParameterFile()
                : config.SharedParameterFile));
            log.AppendLine();
            log.AppendLine("Kategori:");
            foreach (BuiltInCategory bic in categories) log.AppendLine("  " + CategoryHelper.DisplayName(bic));

            ReportWindow.Show(
                CommandSupport.OwnerHandle(commandData),
                "Bind Parameter",
                anyFailure ? "Ada yang perlu ditangani manual." : "Binding selesai.",
                log.ToString());

            return Result.Succeeded;
        }
    }

    /// <summary>Driver parameter ke material + IfcSingleMaterialOverride.</summary>
    [Transaction(TransactionMode.Manual)]
    public class SyncIfcCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            List<BuiltInCategory> categories = CommandSupport.TargetCategories(config);

            TaskDialog confirm = new TaskDialog(CommandSupport.DialogTitle);
            confirm.MainInstruction = "Sync warna ke material?";
            confirm.MainContent =
                "Material di config akan dibuat/diselaraskan (shading color), lalu " +
                "'" + config.IfcOverrideParameter + "' diisi nama material di setiap elemen.\n\n" +
                "Elemen tanpa nilai driver akan dapat material fallback '" + config.Fallback.Material + "'.";
            confirm.AllowCancellation = true;
            confirm.CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No | TaskDialogCommonButtons.Cancel;
            confirm.DefaultButton = TaskDialogResult.Yes;
            confirm.FooterText = "Yes = pakai fallback   |   No = lewati elemen tanpa nilai driver";

            TaskDialogResult answer = confirm.Show();
            if (answer != TaskDialogResult.Yes && answer != TaskDialogResult.No) return Result.Cancelled;
            bool applyFallback = answer == TaskDialogResult.Yes;

            try
            {
                SyncIfcService.SyncSummary summary;
                using (Transaction t = new Transaction(doc, "CT: sync material + IFC override"))
                {
                    t.Start();
                    summary = SyncIfcService.Run(doc, config, categories, applyFallback);
                    t.Commit();
                }

                ReportWindow.Show(
                    CommandSupport.OwnerHandle(commandData),
                    "Sync IFC",
                    "Sync selesai.",
                    summary.Report());
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Sync IFC gagal.", ex.Message);
                return Result.Failed;
            }
        }
    }

    /// <summary>Generate Search Set XML + lembar contek Appearance Profiler.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class NavisSetsCommand : IExternalCommand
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

            if (config.Presets.Count == 0)
            {
                CommandSupport.Error("Config belum punya preset.", "Tidak ada search set yang bisa dibuat.");
                return Result.Cancelled;
            }

            string suggested = SafeFileName(
                string.IsNullOrWhiteSpace(doc.Title) ? "CT_SearchSets" : doc.Title + "_CT_SearchSets");

            Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Simpan Navisworks Search Set XML",
                FileName = suggested,
                DefaultExt = ".xml",
                Filter = "Navisworks search sets (*.xml)|*.xml",
                OverwritePrompt = true
            };

            if (dialog.ShowDialog() != true) return Result.Cancelled;

            try
            {
                string folder = Path.GetDirectoryName(dialog.FileName);
                string baseName = Path.GetFileNameWithoutExtension(dialog.FileName);

                NavisSetExporter.ExportResult result = NavisSetExporter.Write(
                    folder, baseName, config, categories, RuleOperators.Parse(config.DefaultOperator));

                StringBuilder content = new StringBuilder();
                content.AppendLine("Search set dibuat : " + result.SetCount);
                content.AppendLine();
                content.AppendLine("XML  : " + result.XmlPath);
                content.AppendLine("CSV  : " + result.CheatSheetPath);
                content.AppendLine();
                content.AppendLine("Cara pakai di Navisworks:");
                content.AppendLine("  1. Export NWC dengan Convert element parameters = All,");
                content.AppendLine("     dan 'Try and find missing materials' UNCHECKED.");
                content.AppendLine("  2. Navisworks Manage > Sets > Import Search Sets, pilih XML di atas.");
                content.AppendLine("  3. Appearance Profiler: buat selector per set, warnanya ikut CSV.");
                content.AppendLine("  4. Save profile sebagai .dat - reusable untuk proyek berikutnya.");
                content.AppendLine();
                content.AppendLine("Kalau set hasil import kosong:");
                content.AppendLine("  Simpan satu search set manual di Navisworks, export XML-nya, lalu");
                content.AppendLine("  salin nilai atribut internal= ke bagian \"navisworks\" di config.json.");
                content.AppendLine("  Nama internal property Revit berbeda antar versi Navisworks.");

                ReportWindow.Show(
                    CommandSupport.OwnerHandle(commandData),
                    "Navisworks Search Sets",
                    "File tersimpan.",
                    content.ToString());

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Gagal menulis search set.", ex.Message);
                return Result.Failed;
            }
        }

        private static string SafeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name;
        }
    }

    /// <summary>Audit tagging, dengan opsi mewariskan nilai ke fitting yang bolong.</summary>
    [Transaction(TransactionMode.Manual)]
    public class AuditCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            List<BuiltInCategory> categories = CommandSupport.TargetCategories(config);

            AuditService.AuditResult audit = AuditService.Run(doc, config, categories);

            string actionText = audit.Inheritable.Count > 0
                ? "Inherit ke " + audit.Inheritable.Count + " elemen"
                : null;

            bool inherit = ReportWindow.Show(
                CommandSupport.OwnerHandle(commandData),
                "Audit",
                doc.Title,
                audit.Report(config),
                actionText);

            if (!inherit) return Result.Succeeded;

            try
            {
                int written;
                using (Transaction t = new Transaction(doc, "CT: inherit nilai driver ke fitting"))
                {
                    t.Start();
                    written = AuditService.ApplyInheritance(doc, config, categories);
                    t.Commit();
                }

                AuditService.AuditResult after = AuditService.Run(doc, config, categories);
                ReportWindow.Show(
                    CommandSupport.OwnerHandle(commandData),
                    "Audit",
                    written + " elemen mewarisi nilai dari tetangganya.",
                    after.Report(config));

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Inherit gagal.", ex.Message);
                return Result.Failed;
            }
        }
    }
}
