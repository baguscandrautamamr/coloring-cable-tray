using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Media;
using Autodesk.Revit.UI;
using CableTrayColoring.Configuration;

namespace CableTrayColoring
{
    /// <summary>
    /// Entry point add-in: bangun tab CT TOOLS dengan tiga panel sesuai rancangan.
    /// </summary>
    public class CtApplication : IExternalApplication
    {
        private const string TabName = "CT TOOLS";

        /// <summary>
        /// Revit tidak mengizinkan menambah item ribbon setelah startup, jadi slotnya
        /// dibuat semua di depan dan yang belum terpakai disembunyikan. Teks, ikon, dan
        /// visibilitas PushButton masih boleh diubah runtime - itu yang dipakai
        /// <see cref="RefreshPresetButtons"/> supaya preset baru tidak butuh restart.
        /// </summary>
        public const int PresetSlots = 24;

        private static readonly string AssemblyPath = Assembly.GetExecutingAssembly().Location;
        private static readonly List<PushButton> PresetButtons = new List<PushButton>();

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                try
                {
                    application.CreateRibbonTab(TabName);
                }
                catch (Exception)
                {
                    // Tab sudah ada (mis. add-in di-load dua kali) - lanjut saja.
                }

                ColoringConfig config = ConfigService.Current;

                BuildFilterPanel(application, config);
                BuildTagPanel(application);
                BuildSyncPanel(application);
                BuildConfigPanel(application);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                // Add-in yang gagal load memblokir startup Revit dengan pesan yang
                // tidak informatif; tampilkan penyebabnya sendiri.
                TaskDialog dialog = new TaskDialog("Cable Tray Coloring");
                dialog.MainInstruction = "Add-in gagal dimuat.";
                dialog.MainContent = ex.ToString();
                dialog.Show();
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        // ------------------------------------------------------------------

        private void BuildFilterPanel(UIControlledApplication application, ColoringConfig config)
        {
            RibbonPanel panel = application.CreateRibbonPanel(TabName, "FILTER");

            AddButton(panel,
                "CtNewFilter", "New\nFilter",
                "CableTrayColoring.Commands.NewFilterCommand",
                "Dialog satu form: rule, kategori, warna, target view template, nama otomatis.",
                "Nama filter dibuat dari pola di config. 'Create & New' tidak menutup dialog, " +
                "jadi bisa bikin beberapa filter berturut-turut.",
                IconFactory.Create("F", Color.FromRgb(0x1E, 0x6F, 0xD9)));

            AddPresetPulldown(panel, config);

            AddButton(panel,
                "CtDeployStandard", "Deploy\nStandard",
                "CableTrayColoring.Commands.DeployStandardCommand",
                "Buat SEMUA filter dari config sekaligus, pasang ke template terpilih.",
                "Idempotent - aman dijalankan berulang, tidak menghasilkan filter duplikat.",
                IconFactory.Create("D", Color.FromRgb(0x0E, 0x8A, 0x5F)));

            AddButton(panel,
                "CtManageFilters", "Manage",
                "CableTrayColoring.Commands.ManageFiltersCommand",
                "Lihat, pasang, lepas, atau hapus filter cable tray.",
                "Juga menandai template yang 'Filters'-nya di-uncheck - penyebab klasik " +
                "filter sudah dibuat tapi view tidak berubah.",
                IconFactory.Create("M", Color.FromRgb(0x5B, 0x62, 0x6B)));
        }

        private void AddPresetPulldown(RibbonPanel panel, ColoringConfig config)
        {
            PulldownButtonData pulldownData = new PulldownButtonData("CtPresets", "Presets");
            pulldownData.ToolTip = "Terapkan satu preset dari config ke view template aktif.";
            pulldownData.LargeImage = IconFactory.Create("P", Color.FromRgb(0x8A, 0x3F, 0xC9));

            PulldownButton pulldown = panel.AddItem(pulldownData) as PulldownButton;
            if (pulldown == null) return;

            PresetButtons.Clear();

            for (int i = 0; i < PresetSlots; i++)
            {
                PushButtonData buttonData = new PushButtonData(
                    "CtPreset" + i,
                    "(slot " + (i + 1) + ")",
                    AssemblyPath,
                    "CableTrayColoring.Commands.ApplyPreset" + i + "Command");

                PushButton button = pulldown.AddPushButton(buttonData);
                PresetButtons.Add(button);
            }

            RefreshPresetButtons(config);
        }

        /// <summary>
        /// Selaraskan tombol pulldown Presets dengan config yang sedang aktif. Dipanggil
        /// saat startup dan setiap kali config disimpan / dimuat ulang, supaya preset baru
        /// langsung punya tombol tanpa restart Revit.
        /// </summary>
        public static void RefreshPresetButtons(ColoringConfig config)
        {
            if (config == null || PresetButtons.Count == 0) return;

            for (int i = 0; i < PresetButtons.Count; i++)
            {
                PushButton button = PresetButtons[i];
                if (button == null) continue;

                bool exists = i < config.Presets.Count;
                PresetSpec preset = exists ? config.Presets[i] : null;

                try
                {
                    button.Visible = exists;
                    if (!exists) continue;

                    button.ItemText = preset.Label;
                    button.ToolTip = "Buat/perbarui filter '" +
                        Core.FilterService.BuildFilterName(config, preset, preset.Categories ?? config.DefaultCategories) +
                        "' dan pasang ke view template aktif.";

                    Color swatch = IconFactory.FromRgb(preset.LineColor ?? preset.SurfaceColor, Colors.Gray);
                    button.Image = IconFactory.Create("", swatch, 16);
                    button.LargeImage = IconFactory.Create("", swatch);
                }
                catch (Exception)
                {
                    // Ribbon yang menolak diubah tidak boleh menggagalkan Save config -
                    // paling buruk tombolnya baru menyesuaikan setelah restart.
                }
            }
        }

        /// <summary>Jumlah preset yang melebihi kapasitas pulldown, kalau ada.</summary>
        public static int PresetOverflow(ColoringConfig config)
        {
            if (config == null || config.Presets == null) return 0;
            int overflow = config.Presets.Count - PresetSlots;
            return overflow > 0 ? overflow : 0;
        }

        private void BuildTagPanel(UIControlledApplication application)
        {
            RibbonPanel panel = application.CreateRibbonPanel(TabName, "TAG");

            AddButton(panel,
                "CtPaintRun", "Paint\nRun",
                "CableTrayColoring.Commands.PaintRunCommand",
                "Klik satu tray, seluruh run yang tersambung ikut ter-tag (fitting termasuk).",
                "Mode brush: klik terus untuk run berikutnya, Esc untuk berhenti. " +
                "Penelusuran lewat connector, jadi elbow dan tee tidak lagi tertinggal abu-abu.",
                IconFactory.Create("R", Color.FromRgb(0xD9, 0x6F, 0x1E)));

            AddButton(panel,
                "CtTagSelection", "Tag\nSelection",
                "CableTrayColoring.Commands.TagSelectionCommand",
                "Isi nilai driver di semua elemen target yang sedang terpilih.",
                null,
                IconFactory.Create("T", Color.FromRgb(0xC9, 0x9A, 0x1E)));

            AddButton(panel,
                "CtEyedropper", "Eye\ndropper",
                "CableTrayColoring.Commands.EyedropperCommand",
                "Ambil nilai driver dari satu elemen, jadikan default untuk Paint Run.",
                null,
                IconFactory.Create("E", Color.FromRgb(0x1E, 0xA0, 0xA0)));
        }

        private void BuildSyncPanel(UIControlledApplication application)
        {
            RibbonPanel panel = application.CreateRibbonPanel(TabName, "SYNC EXPORT");

            AddButton(panel,
                "CtPreflight", "Pre\nflight",
                "CableTrayColoring.Commands.PreflightCommand",
                "Cek semua yang bisa membuat hasil export jadi abu-abu - sebelum export.",
                "Memeriksa binding parameter, shading color material, elemen tanpa nilai driver, " +
                "fitting yang tertinggal, dan apakah Filters dikontrol view template.",
                IconFactory.Create("!", Color.FromRgb(0xB0, 0x4A, 0x10)));

            AddButton(panel,
                "CtBindParameters", "Bind\nParameter",
                "CableTrayColoring.Commands.BindParametersCommand",
                "Bind IfcSingleMaterialOverride sebagai parameter INSTANCE ke kategori target.",
                "Instance itu wajib: kalau ter-bind sebagai type parameter, satu perubahan " +
                "akan mengenai semua elemen bertipe sama.",
                IconFactory.Create("B", Color.FromRgb(0x45, 0x5A, 0x8A)));

            AddButton(panel,
                "CtSyncIfc", "Sync\nIFC",
                "CableTrayColoring.Commands.SyncIfcCommand",
                "Driver parameter ke material (shading color) + IfcSingleMaterialOverride.",
                "View override tidak pernah ikut export. Ini jalur yang membuat warna " +
                "sampai ke IFC dan NWC.",
                IconFactory.Create("IFC", Color.FromRgb(0x0E, 0x6E, 0x8A)));

            AddButton(panel,
                "CtNavisSets", "Navis\nSets",
                "CableTrayColoring.Commands.NavisSetsCommand",
                "Generate Search Set XML + daftar warna untuk Appearance Profiler.",
                null,
                IconFactory.Create("NW", Color.FromRgb(0x6E, 0x2E, 0x8A)));

            AddButton(panel,
                "CtAudit", "Audit",
                "CableTrayColoring.Commands.AuditCommand",
                "Hitung elemen per nilai driver, temukan yang belum ter-tag.",
                "Bisa langsung mewariskan nilai dari tetangga ke fitting yang bolong.",
                IconFactory.Create("A", Color.FromRgb(0x2E, 0x7D, 0x32)));
        }

        private void BuildConfigPanel(UIControlledApplication application)
        {
            RibbonPanel panel = application.CreateRibbonPanel(TabName, "CONFIG");

            AddButton(panel,
                "CtManagePresets", "Manage\nPresets",
                "CableTrayColoring.Commands.ManagePresetsCommand",
                "Tambah, ubah, urutkan, atau hapus preset warna tanpa membuka config.json.",
                "Tombol di pulldown Presets langsung menyesuaikan setelah Save - tidak perlu " +
                "restart Revit. Kategori bisa diatur per preset, jadi satu config bisa " +
                "menampung standar tray sekaligus device dan fixture.",
                IconFactory.Create("P+", Color.FromRgb(0x8A, 0x3F, 0xC9)));

            AddButton(panel,
                "CtEditConfig", "Edit\nConfig",
                "CableTrayColoring.Commands.EditConfigCommand",
                "Buka config.json - satu sumber kebenaran untuk warna, nama filter, dan material.",
                "Untuk satu standar se-tim, taruh config.json di folder jaringan dan set " +
                "environment variable CT_COLORING_CONFIG ke path itu.",
                IconFactory.Create("C", Color.FromRgb(0x70, 0x76, 0x7C)));

            AddButton(panel,
                "CtReloadConfig", "Reload\nConfig",
                "CableTrayColoring.Commands.ReloadConfigCommand",
                "Muat ulang config dari disk tanpa restart Revit.",
                null,
                IconFactory.Create("RL", Color.FromRgb(0x45, 0x8A, 0x5A)));
        }

        // ------------------------------------------------------------------

        private static void AddButton(
            RibbonPanel panel,
            string name,
            string text,
            string className,
            string tooltip,
            string longDescription,
            ImageSource icon)
        {
            PushButtonData data = new PushButtonData(name, text, AssemblyPath, className);
            data.ToolTip = tooltip;
            if (!string.IsNullOrWhiteSpace(longDescription)) data.LongDescription = longDescription;
            if (icon != null) data.LargeImage = icon;

            panel.AddItem(data);
        }
    }
}
