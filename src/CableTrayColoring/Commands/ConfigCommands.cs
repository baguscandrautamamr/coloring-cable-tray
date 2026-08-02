using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// <summary>Buka config.json di editor default Windows.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class EditConfigCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string path = ConfigService.ResolveConfigPath();

            try
            {
                if (!File.Exists(path))
                {
                    // Belum ada file: tulis config yang sedang aktif supaya user
                    // punya titik awal, bukan file kosong.
                    ConfigService.Save(ConfigService.Current, path);
                }

                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

                CommandSupport.Info(
                    "Config dibuka di editor.",
                    path + Environment.NewLine + Environment.NewLine +
                    "Setelah disimpan, klik Reload Config supaya perubahan terpakai " +
                    "tanpa restart Revit.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                CommandSupport.Error("Tidak bisa membuka config.", path + Environment.NewLine + ex.Message);
                return Result.Failed;
            }
        }
    }

    /// <summary>
    /// Editor preset di dalam add-in. Setelah Save, tombol di pulldown Presets
    /// langsung disesuaikan - tidak perlu restart Revit lagi.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class ManagePresetsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            ColoringConfig config = CommandSupport.Config;

            // Line pattern dan daftar filter diambil dari model kalau ada; tanpa dokumen
            // terbuka editor tetap bisa dipakai, cuma pilihannya tinggal "Solid" dan
            // nama filter harus diketik manual.
            List<string> patterns = new List<string>();
            List<string> filterNames = new List<string>();
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc != null && uidoc.Document != null)
            {
                patterns = GraphicsHelper.ListLinePatternNames(uidoc.Document);
                filterNames = FilterService.ListAllFilterNames(uidoc.Document);
            }

            ManagePresetsWindow window = new ManagePresetsWindow(config, patterns, filterNames);
            UiHelpers.ShowModal(window, CommandSupport.OwnerHandle(commandData));

            if (!window.Saved) return Result.Cancelled;

            CtApplication.RefreshPresetButtons(config);

            StringBuilder content = new StringBuilder();
            content.AppendLine("Disimpan ke : " + ConfigService.ResolveConfigPath());
            content.AppendLine("Jumlah preset: " + config.Presets.Count);
            content.AppendLine();
            content.AppendLine("Tombol di pulldown Presets sudah disesuaikan.");

            int overflow = CtApplication.PresetOverflow(config);
            if (overflow > 0)
            {
                content.AppendLine();
                content.AppendLine("PERINGATAN: " + overflow + " preset terakhir melebihi " +
                                   CtApplication.PresetSlots + " slot ribbon, jadi tidak punya tombol.");
                content.AppendLine("Preset itu tetap dipakai Deploy Standard, Sync IFC, dan Navis Sets.");
            }

            CommandSupport.Info("Preset disimpan.", content.ToString());
            return Result.Succeeded;
        }
    }

    /// <summary>Muat ulang config dari disk dan tampilkan ringkasannya.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class ReloadConfigCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            ColoringConfig config = ConfigService.Reload();
            CtApplication.RefreshPresetButtons(config);

            StringBuilder content = new StringBuilder();
            content.AppendLine("Sumber           : " +
                (string.IsNullOrEmpty(ConfigService.LoadedFrom) ? "(default bawaan add-in)" : ConfigService.LoadedFrom));
            content.AppendLine("Driver parameter : " + config.DriverParameter);
            content.AppendLine("Prefix           : " + config.Prefix);
            content.AppendLine("Pola nama        : " + config.NamePattern);
            content.AppendLine("Kategori default : " + string.Join(", ", config.DefaultCategories));
            content.AppendLine("Param IFC        : " + config.IfcOverrideParameter);
            content.AppendLine();
            content.AppendLine("Preset (" + config.Presets.Count + "):");
            foreach (PresetSpec preset in config.Presets)
            {
                string rgb = preset.LineColor != null
                    ? string.Join(",", preset.LineColor)
                    : (preset.SurfaceColor != null ? string.Join(",", preset.SurfaceColor) : "-");
                content.AppendLine("  " + (preset.Service ?? "-").PadRight(18) +
                                   (preset.Value ?? "-").PadRight(18) +
                                   "RGB " + rgb.PadRight(14) +
                                   "mat " + (preset.Material ?? "-"));
            }

            if (!string.IsNullOrEmpty(ConfigService.LastError))
            {
                content.AppendLine();
                content.AppendLine("PERINGATAN:");
                content.AppendLine(ConfigService.LastError);
            }

            content.AppendLine();
            content.AppendLine("Tombol di pulldown Presets sudah ikut disesuaikan.");

            int overflow = CtApplication.PresetOverflow(config);
            if (overflow > 0)
            {
                content.AppendLine(overflow + " preset terakhir melebihi " + CtApplication.PresetSlots +
                                   " slot ribbon, jadi tidak punya tombol - tapi tetap dipakai " +
                                   "Deploy Standard, Sync IFC, dan Navis Sets.");
            }

            ReportWindow.Show(
                CommandSupport.OwnerHandle(commandData),
                "Config",
                string.IsNullOrEmpty(ConfigService.LastError) ? "Config dimuat ulang." : "Config dimuat dengan peringatan.",
                content.ToString());

            return Result.Succeeded;
        }
    }
}
