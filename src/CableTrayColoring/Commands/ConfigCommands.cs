using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CableTrayColoring.Configuration;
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

    /// <summary>Muat ulang config dari disk dan tampilkan ringkasannya.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class ReloadConfigCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            ColoringConfig config = ConfigService.Reload();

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
            content.AppendLine("Catatan: jumlah tombol di pulldown Presets ditentukan saat Revit start.");
            content.AppendLine("Kalau kamu menambah preset baru, restart Revit supaya tombolnya muncul.");
            content.AppendLine("Deploy Standard dan New Filter selalu memakai config terbaru.");

            ReportWindow.Show(
                CommandSupport.OwnerHandle(commandData),
                "Config",
                string.IsNullOrEmpty(ConfigService.LastError) ? "Config dimuat ulang." : "Config dimuat dengan peringatan.",
                content.ToString());

            return Result.Succeeded;
        }
    }
}
