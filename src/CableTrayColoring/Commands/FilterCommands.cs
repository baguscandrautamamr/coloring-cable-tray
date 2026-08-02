using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;
using CableTrayColoring.UI;

namespace CableTrayColoring.Commands
{
    /// <summary>Dialog New Filter: buat filter dan pasang ke view template.</summary>
    [Transaction(TransactionMode.Manual)]
    public class NewFilterCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;
            IntPtr owner = CommandSupport.OwnerHandle(commandData);

            bool again = true;
            while (again)
            {
                again = false;

                ICollection<ElementId> selection = uidoc.Selection.GetElementIds();
                NewFilterWindow window = new NewFilterWindow(doc, uidoc.ActiveView, config, selection.Count);
                UiHelpers.ShowModal(window, owner);

                FilterRequest request = window.Result;
                if (request == null) return Result.Cancelled;

                try
                {
                    FilterExecutor.ExecutionResult result;
                    TaggingService.TagSummary tagSummary = null;

                    using (Transaction t = new Transaction(doc, "CT: buat filter " + request.FilterName))
                    {
                        t.Start();
                        result = FilterExecutor.Execute(doc, request);

                        if (request.TagSelection && request.Rules.Count > 0)
                            tagSummary = TaggingService.Apply(
                                doc, selection, config.DriverParameter, request.Rules[0].Value);

                        t.Commit();
                    }

                    if (request.SaveAsPreset) SavePreset(config, request);

                    StringBuilder content = new StringBuilder();
                    content.AppendLine(request.FilterName);
                    content.AppendLine();
                    content.AppendLine("Dipasang ke " + result.ViewsTouched + " view/template.");
                    if (tagSummary != null) content.AppendLine("Tag selection: " + tagSummary);
                    content.Append(CommandSupport.JoinWarnings(result.Warnings));

                    if (window.CreateAnother)
                    {
                        again = true;
                    }
                    else
                    {
                        CommandSupport.Info(
                            result.FiltersCreated > 0 ? "Filter dibuat." : "Filter diperbarui.",
                            content.ToString());
                    }
                }
                catch (Exception ex)
                {
                    message = ex.Message;
                    CommandSupport.Error("Gagal membuat filter.", ex.Message);
                    return Result.Failed;
                }
            }

            return Result.Succeeded;
        }

        private static void SavePreset(ColoringConfig config, FilterRequest request)
        {
            string value = request.Rules.Count > 0 ? request.Rules[0].Value : null;
            if (string.IsNullOrWhiteSpace(value)) return;

            PresetSpec existing = config.Presets.FirstOrDefault(
                p => string.Equals(p.Value, value, StringComparison.OrdinalIgnoreCase));

            PresetSpec preset = existing ?? new PresetSpec();
            preset.Service = string.IsNullOrWhiteSpace(request.PresetService) ? value : request.PresetService;
            preset.Value = value;
            preset.LineColor = request.UseLineColor ? request.LineColor : null;
            preset.SurfaceColor = request.UseSurfaceColor ? request.SurfaceColor : null;
            preset.LinePattern = request.LinePattern;
            preset.Transparency = request.Transparency;
            preset.Halftone = request.Halftone;
            preset.Categories = new List<string>(request.CategoryTokens);

            // Nama hasil override disimpan supaya preset tetap menunjuk filter yang
            // barusan dibuat. Kalau namanya memang sama dengan hasil pola, jangan
            // dibekukan - biarkan ikut kalau namePattern berubah nanti.
            string autoName = FilterService.BuildAutoFilterName(config, preset, preset.Categories);
            preset.FilterName = string.Equals(autoName, request.FilterName, StringComparison.Ordinal)
                ? null
                : request.FilterName;

            if (string.IsNullOrWhiteSpace(preset.Material))
                preset.Material = SyncIfcService.Normalize("CT_" + preset.Service, config);

            if (existing == null) config.Presets.Add(preset);

            try
            {
                ConfigService.Save(config);
            }
            catch (Exception ex)
            {
                CommandSupport.Error("Preset tidak bisa disimpan ke config.", ex.Message);
            }
        }
    }

    /// <summary>Deploy semua preset config ke template terpilih. Setup proyek baru = 1 klik.</summary>
    [Transaction(TransactionMode.Manual)]
    public class DeployStandardCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;

            if (config.Presets.Count == 0)
            {
                CommandSupport.Error("Config belum punya preset.",
                    "Tambahkan preset di config.json, atau simpan satu dari dialog New Filter.");
                return Result.Cancelled;
            }

            TemplatePickerWindow picker = TemplatePickerWindow.Ask(
                CommandSupport.OwnerHandle(commandData),
                doc,
                uidoc.ActiveView,
                "Deploy Standard",
                "Semua " + config.Presets.Count + " preset dari config akan dibuat dan dipasang ke " +
                "template yang dipilih. Operasi ini idempotent - aman dijalankan berulang.");

            if (!picker.Confirmed) return Result.Cancelled;

            int created = 0, updated = 0, views = 0;
            List<string> warnings = new List<string>();
            List<string> failures = new List<string>();

            try
            {
                using (Transaction t = new Transaction(doc, "CT: deploy standard filters"))
                {
                    t.Start();

                    foreach (PresetSpec preset in config.Presets)
                    {
                        if (string.IsNullOrWhiteSpace(preset.Value)) continue;

                        FilterRequest request = FilterExecutor.BuildRequest(config, preset, picker.SelectedViewIds);
                        try
                        {
                            FilterExecutor.ExecutionResult result = FilterExecutor.Execute(doc, request);
                            created += result.FiltersCreated;
                            updated += result.FiltersUpdated;
                            views += result.ViewsTouched;
                            warnings.AddRange(result.Warnings);
                        }
                        catch (Exception ex)
                        {
                            failures.Add(request.FilterName + ": " + ex.Message);
                        }
                    }

                    t.Commit();
                }
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Deploy gagal.", ex.Message);
                return Result.Failed;
            }

            StringBuilder content = new StringBuilder();
            content.AppendLine("Filter baru      : " + created);
            content.AppendLine("Filter diperbarui: " + updated);
            content.AppendLine("Pemasangan ke view: " + views);
            if (failures.Count > 0)
            {
                content.AppendLine();
                content.AppendLine("Gagal:");
                foreach (string f in failures) content.AppendLine("- " + f);
            }
            content.Append(CommandSupport.JoinWarnings(warnings.Distinct()));

            CommandSupport.Info("Deploy standard selesai.", content.ToString());
            return Result.Succeeded;
        }
    }

    /// <summary>Manage: lihat, pasang, lepas, hapus filter.</summary>
    [Transaction(TransactionMode.Manual)]
    public class ManageFiltersCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            ManageFiltersWindow window = new ManageFiltersWindow(uidoc, CommandSupport.Config);
            UiHelpers.ShowModal(window, CommandSupport.OwnerHandle(commandData));
            return Result.Succeeded;
        }
    }

    /// <summary>
    /// Terapkan satu preset. Slot tombol di pulldown "Presets" masing-masing
    /// punya kelas turunan supaya Revit bisa mengikatnya ke PushButton.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public abstract class ApplyPresetCommandBase : IExternalCommand
    {
        protected abstract int PresetIndex { get; }

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (!CommandSupport.CheckDocument(uidoc)) return Result.Cancelled;

            Document doc = uidoc.Document;
            ColoringConfig config = CommandSupport.Config;

            if (PresetIndex < 0 || PresetIndex >= config.Presets.Count)
            {
                CommandSupport.Error("Preset ini tidak ada lagi di config.",
                    "Config sekarang punya " + config.Presets.Count + " preset. " +
                    "Klik Reload Config supaya tombol ribbon ikut menyesuaikan.");
                return Result.Cancelled;
            }

            PresetSpec preset = config.Presets[PresetIndex];
            View target = FilterService.ResolveTargetView(uidoc.ActiveView);
            if (target == null || !target.AreGraphicsOverridesAllowed())
            {
                CommandSupport.Error("View aktif tidak bisa menerima graphic override.");
                return Result.Cancelled;
            }

            try
            {
                FilterExecutor.ExecutionResult result;
                using (Transaction t = new Transaction(doc, "CT: preset " + preset.Service))
                {
                    t.Start();
                    FilterRequest request = FilterExecutor.BuildRequest(
                        config, preset, new List<ElementId> { target.Id });
                    result = FilterExecutor.Execute(doc, request);
                    t.Commit();
                }

                CommandSupport.Info(
                    preset.Label + " dipasang.",
                    "Target: " + (target.IsTemplate ? "template '" : "view '") + target.Name + "'" +
                    CommandSupport.JoinWarnings(result.Warnings));
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Gagal menerapkan preset.", ex.Message);
                return Result.Failed;
            }
        }
    }

    [Transaction(TransactionMode.Manual)] public class ApplyPreset0Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 0; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset1Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 1; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset2Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 2; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset3Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 3; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset4Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 4; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset5Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 5; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset6Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 6; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset7Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 7; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset8Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 8; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset9Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 9; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset10Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 10; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset11Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 11; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset12Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 12; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset13Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 13; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset14Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 14; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset15Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 15; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset16Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 16; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset17Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 17; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset18Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 18; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset19Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 19; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset20Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 20; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset21Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 21; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset22Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 22; } } }
    [Transaction(TransactionMode.Manual)] public class ApplyPreset23Command : ApplyPresetCommandBase { protected override int PresetIndex { get { return 23; } } }
}
