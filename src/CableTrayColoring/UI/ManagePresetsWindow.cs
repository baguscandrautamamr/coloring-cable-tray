using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Editor preset di dalam add-in, supaya menambah warna baru tidak perlu
    /// membuka config.json di Notepad. Bekerja di atas salinan daftar preset;
    /// config asli baru ditimpa saat Save ditekan.
    ///
    /// Tidak mengimpor namespace Revit sama sekali - Autodesk.Revit.UI punya
    /// TextBox dan ComboBox sendiri, dan file UI yang mencampur keduanya sudah
    /// pernah bikin build gagal.
    /// </summary>
    internal sealed class ManagePresetsWindow : Window
    {
        private readonly ColoringConfig _config;
        private readonly List<PresetSpec> _presets;

        private readonly ListBox _list;
        private readonly TextBox _serviceBox;
        private readonly TextBox _valueBox;
        private readonly TextBox _materialBox;
        private readonly TextBox _transparencyBox;
        private readonly ComboBox _patternCombo;
        private readonly CheckBox _lineCheck;
        private readonly CheckBox _surfaceCheck;
        private readonly CheckBox _halftoneCheck;
        private readonly Border _lineSwatch;
        private readonly Border _surfaceSwatch;
        private readonly RadioButton _catDefaultRadio;
        private readonly RadioButton _catCustomRadio;
        private readonly WrapPanel _categoryPanel;
        private readonly Dictionary<string, CheckBox> _categoryChecks = new Dictionary<string, CheckBox>();
        private readonly TextBlock _namePreview;
        private readonly RadioButton _nameAutoRadio;
        private readonly RadioButton _nameCustomRadio;
        private readonly ComboBox _nameCombo;
        private readonly TextBlock _nameWarning;
        private readonly HashSet<string> _existingFilterNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly StackPanel _editor;

        private Color _lineColor = Colors.Gray;
        private Color _surfaceColor = Colors.Gray;
        private int _editingIndex = -1;
        private bool _loading;

        /// <summary>True kalau config sudah ditulis ke disk.</summary>
        internal bool Saved { get; private set; }

        internal ManagePresetsWindow(
            ColoringConfig config,
            IEnumerable<string> linePatternNames,
            IEnumerable<string> existingFilterNames)
        {
            _config = config;
            _presets = (config.Presets ?? new List<PresetSpec>()).Select(Clone).ToList();

            List<string> filterNames = (existingFilterNames ?? Enumerable.Empty<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList();
            foreach (string name in filterNames) _existingFilterNames.Add(name.Trim());

            Title = "Manage Presets";
            Width = 900;
            Height = 620;
            MinWidth = 760;
            MinHeight = 520;
            Background = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ---------- header ----------
            TextBlock header = UiHelpers.Muted(
                "Disimpan ke: " + ConfigService.ResolveConfigPath() + Environment.NewLine +
                "Urutan di daftar ini menentukan urutan tombol di pulldown Presets. " +
                "Slot ribbon tersedia " + CtApplication.PresetSlots + " buah.");
            header.Margin = new Thickness(0, 0, 0, 10);
            Grid.SetRow(header, 0);
            Grid.SetColumnSpan(header, 2);
            root.Children.Add(header);

            // ---------- daftar preset ----------
            _list = new ListBox
            {
                FontFamily = UiHelpers.UiFont,
                FontSize = 12,
                BorderBrush = UiHelpers.LineBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0)
            };
            _list.SelectionChanged += delegate { OnSelectionChanged(); };
            Grid.SetRow(_list, 1);
            Grid.SetColumn(_list, 0);
            root.Children.Add(_list);

            // ---------- editor ----------
            _editor = new StackPanel();
            ScrollViewer scroll = new ScrollViewer
            {
                Content = _editor,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid.SetRow(scroll, 1);
            Grid.SetColumn(scroll, 1);
            root.Children.Add(scroll);

            _editor.Children.Add(UiHelpers.SectionHeader("Identitas"));

            Grid identity = UiHelpers.GridWith(new GridLength(110), new GridLength(1, GridUnitType.Star));
            for (int i = 0; i < 3; i++) identity.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            UiHelpers.Place(identity, UiHelpers.Label("Service:"), 0, 0);
            _serviceBox = UiHelpers.Place(identity, UiHelpers.Text(string.Empty), 0, 1);
            _serviceBox.Margin = new Thickness(0, 2, 0, 2);
            _serviceBox.TextChanged += delegate { OnIdentityChanged(); };

            UiHelpers.Place(identity, UiHelpers.Label("Driver value:"), 1, 0);
            _valueBox = UiHelpers.Place(identity, UiHelpers.Text(string.Empty), 1, 1);
            _valueBox.Margin = new Thickness(0, 2, 0, 2);
            _valueBox.TextChanged += delegate { OnIdentityChanged(); };

            UiHelpers.Place(identity, UiHelpers.Label("Material:"), 2, 0);
            _materialBox = UiHelpers.Place(identity, UiHelpers.Text(string.Empty), 2, 1);
            _materialBox.Margin = new Thickness(0, 2, 0, 2);
            _editor.Children.Add(identity);

            _editor.Children.Add(UiHelpers.Muted(
                "Driver value adalah isi parameter '" + _config.DriverParameter +
                "' yang dicari filter. Nama material dipakai untuk IfcSingleMaterialOverride."));

            // ---------- grafis ----------
            _editor.Children.Add(UiHelpers.SectionHeader("Graphics"));

            StackPanel lineRow = UiHelpers.Row();
            _lineCheck = UiHelpers.Check("Line color", true);
            lineRow.Children.Add(_lineCheck);
            _lineSwatch = UiHelpers.Swatch(_lineColor);
            _lineSwatch.MouseLeftButtonUp += delegate { PickLineColor(); };
            lineRow.Children.Add(_lineSwatch);
            Button lineBtn = UiHelpers.SmallBtn("Color...", 66);
            lineBtn.Click += delegate { PickLineColor(); };
            lineRow.Children.Add(lineBtn);

            TextBlock patternLabel = UiHelpers.Label("Pattern:");
            patternLabel.Margin = new Thickness(14, 0, 6, 0);
            lineRow.Children.Add(patternLabel);
            _patternCombo = UiHelpers.Combo(BuildPatternList(linePatternNames), "Solid", 150);
            lineRow.Children.Add(_patternCombo);
            _editor.Children.Add(lineRow);

            StackPanel surfaceRow = UiHelpers.Row();
            surfaceRow.Margin = new Thickness(0, 6, 0, 0);
            _surfaceCheck = UiHelpers.Check("Surface color", true);
            surfaceRow.Children.Add(_surfaceCheck);
            _surfaceSwatch = UiHelpers.Swatch(_surfaceColor);
            _surfaceSwatch.MouseLeftButtonUp += delegate { PickSurfaceColor(); };
            surfaceRow.Children.Add(_surfaceSwatch);
            Button surfaceBtn = UiHelpers.SmallBtn("Color...", 66);
            surfaceBtn.Click += delegate { PickSurfaceColor(); };
            surfaceRow.Children.Add(surfaceBtn);

            TextBlock transparencyLabel = UiHelpers.Label("Transparency:");
            transparencyLabel.Margin = new Thickness(14, 0, 6, 0);
            surfaceRow.Children.Add(transparencyLabel);
            _transparencyBox = UiHelpers.Text("0", 48);
            surfaceRow.Children.Add(_transparencyBox);

            _halftoneCheck = UiHelpers.Check("Halftone", false);
            _halftoneCheck.Margin = new Thickness(14, 3, 0, 3);
            surfaceRow.Children.Add(_halftoneCheck);
            _editor.Children.Add(surfaceRow);

            _editor.Children.Add(UiHelpers.Muted(
                "Surface color juga jadi shading color material - itu yang dibaca IFC. " +
                "Kalau dikosongkan, line color yang dipakai."));

            // ---------- kategori ----------
            _editor.Children.Add(UiHelpers.SectionHeader("Categories"));

            _catDefaultRadio = UiHelpers.Radio(
                "Ikut kategori default config (" + string.Join(", ", _config.DefaultCategories) + ")",
                "presetCats", true);
            _catDefaultRadio.Checked += delegate { OnCategoryModeChanged(); };
            _editor.Children.Add(_catDefaultRadio);

            _catCustomRadio = UiHelpers.Radio("Kategori khusus preset ini:", "presetCats", false);
            _catCustomRadio.Checked += delegate { OnCategoryModeChanged(); };
            _editor.Children.Add(_catCustomRadio);

            _categoryPanel = new WrapPanel { Margin = new Thickness(18, 4, 0, 0) };
            foreach (CategoryHelper.CategoryOption option in CategoryHelper.Options)
            {
                CheckBox check = UiHelpers.Check(option.Display, false);
                check.Width = 178;
                check.Checked += delegate { OnIdentityChanged(); };
                check.Unchecked += delegate { OnIdentityChanged(); };
                _categoryChecks[option.Token] = check;
                _categoryPanel.Children.Add(check);
            }
            _editor.Children.Add(_categoryPanel);

            // ---------- nama filter ----------
            _editor.Children.Add(UiHelpers.SectionHeader("Nama filter"));

            _nameAutoRadio = UiHelpers.Radio("Otomatis dari pola config", "presetName", true);
            _nameAutoRadio.Checked += delegate { OnNameModeChanged(); };
            _editor.Children.Add(_nameAutoRadio);

            _namePreview = new TextBlock
            {
                FontFamily = UiHelpers.MonoFont,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(18, 0, 0, 4)
            };
            _editor.Children.Add(_namePreview);

            _nameCustomRadio = UiHelpers.Radio("Pakai nama ini (menempel ke filter yang sudah ada):", "presetName", false);
            _nameCustomRadio.Checked += delegate { OnNameModeChanged(); };
            _editor.Children.Add(_nameCustomRadio);

            _nameCombo = UiHelpers.Combo(filterNames, null, 460);
            _nameCombo.IsEditable = true;
            // Combo memilih item pertama saat dibuat; jangan sampai filter acak
            // tampak sudah terpilih sebelum preset dimuat.
            _nameCombo.SelectedIndex = -1;
            _nameCombo.Text = string.Empty;
            _nameCombo.IsEnabled = false;
            _nameCombo.Margin = new Thickness(18, 2, 0, 0);
            _nameCombo.HorizontalAlignment = HorizontalAlignment.Left;
            // Diketik maupun dipilih dari daftar sama-sama harus memicu peringatan.
            _nameCombo.SelectionChanged += delegate { OnIdentityChanged(); };
            _nameCombo.AddHandler(
                System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
                new TextChangedEventHandler(delegate { OnIdentityChanged(); }));
            _editor.Children.Add(_nameCombo);

            _nameWarning = UiHelpers.Label(string.Empty);
            _nameWarning.FontSize = 11;
            _nameWarning.Margin = new Thickness(18, 4, 0, 6);
            _editor.Children.Add(_nameWarning);

            // ---------- baris tombol ----------
            Grid footer = UiHelpers.GridWith(
                new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Auto));
            footer.Margin = new Thickness(0, 12, 0, 0);

            StackPanel leftButtons = UiHelpers.Row();
            AddFooterButton(leftButtons, "Add", 70, OnAdd);
            AddFooterButton(leftButtons, "Duplicate", 84, OnDuplicate);
            AddFooterButton(leftButtons, "Delete", 70, OnDelete);
            AddFooterButton(leftButtons, "Move Up", 80, delegate { Move(-1); });
            AddFooterButton(leftButtons, "Move Down", 92, delegate { Move(1); });
            UiHelpers.Place(footer, leftButtons, 0, 0);

            StackPanel rightButtons = UiHelpers.Row();
            Button saveButton = UiHelpers.Btn("Save", 90, true);
            saveButton.Click += delegate { OnSave(); };
            rightButtons.Children.Add(saveButton);
            Button cancelButton = UiHelpers.Btn("Cancel");
            cancelButton.IsCancel = true;
            cancelButton.Click += delegate { Close(); };
            rightButtons.Children.Add(cancelButton);
            UiHelpers.Place(footer, rightButtons, 0, 1);

            Grid.SetRow(footer, 2);
            Grid.SetColumnSpan(footer, 2);
            root.Children.Add(footer);

            Content = root;

            RebuildList(_presets.Count > 0 ? 0 : -1);
        }

        // ------------------------------------------------------------------
        // daftar
        // ------------------------------------------------------------------

        private void RebuildList(int selectIndex)
        {
            _loading = true;
            _list.Items.Clear();

            for (int i = 0; i < _presets.Count; i++)
            {
                PresetSpec preset = _presets[i];
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };

                Border swatch = UiHelpers.Swatch(
                    IconFactory.FromRgb(preset.LineColor ?? preset.SurfaceColor, Colors.Gray), 18, 14);
                swatch.Margin = new Thickness(0, 0, 8, 0);
                swatch.Cursor = null;
                row.Children.Add(swatch);

                TextBlock label = UiHelpers.Label(preset.Label);
                row.Children.Add(label);

                // Preset di luar kapasitas ribbon tetap dipakai Deploy Standard,
                // tapi tidak akan punya tombol - katakan langsung, jangan diam-diam.
                if (i >= CtApplication.PresetSlots)
                {
                    TextBlock note = UiHelpers.Label("  (tanpa tombol ribbon)");
                    note.Foreground = UiHelpers.WarnBrush;
                    note.FontSize = 11;
                    row.Children.Add(note);
                }

                _list.Items.Add(new ListBoxItem { Content = row, Tag = i });
            }

            _loading = false;

            if (selectIndex >= 0 && selectIndex < _list.Items.Count) _list.SelectedIndex = selectIndex;
            else if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            else { _editingIndex = -1; SetEditorEnabled(false); }
        }

        private void OnSelectionChanged()
        {
            if (_loading) return;

            CommitEditor();

            int index = _list.SelectedIndex;
            _editingIndex = index;

            if (index < 0 || index >= _presets.Count)
            {
                SetEditorEnabled(false);
                return;
            }

            SetEditorEnabled(true);
            LoadEditor(_presets[index]);
        }

        private void SetEditorEnabled(bool enabled)
        {
            _editor.IsEnabled = enabled;
            if (enabled) return;
            _namePreview.Text = string.Empty;
            _nameWarning.Text = string.Empty;
        }

        // ------------------------------------------------------------------
        // editor
        // ------------------------------------------------------------------

        private void LoadEditor(PresetSpec preset)
        {
            _loading = true;
            try
            {
                _serviceBox.Text = preset.Service ?? string.Empty;
                _valueBox.Text = preset.Value ?? string.Empty;
                _materialBox.Text = preset.Material ?? string.Empty;

                _lineCheck.IsChecked = preset.LineColor != null;
                _lineColor = IconFactory.FromRgb(preset.LineColor, Colors.Gray);
                UiHelpers.SetSwatchColor(_lineSwatch, _lineColor);

                _surfaceCheck.IsChecked = preset.SurfaceColor != null;
                _surfaceColor = IconFactory.FromRgb(preset.SurfaceColor ?? preset.LineColor, Colors.Gray);
                UiHelpers.SetSwatchColor(_surfaceSwatch, _surfaceColor);

                SelectPattern(preset.LinePattern);
                _transparencyBox.Text = (preset.Transparency ?? 0).ToString();
                _halftoneCheck.IsChecked = preset.Halftone;

                bool customName = !string.IsNullOrWhiteSpace(preset.FilterName);
                _nameCustomRadio.IsChecked = customName;
                _nameAutoRadio.IsChecked = !customName;
                _nameCombo.Text = customName ? preset.FilterName.Trim() : string.Empty;
                _nameCombo.IsEnabled = customName;

                bool custom = preset.Categories != null && preset.Categories.Count > 0;
                _catCustomRadio.IsChecked = custom;
                _catDefaultRadio.IsChecked = !custom;

                List<string> tokens = custom ? preset.Categories : _config.DefaultCategories;
                foreach (KeyValuePair<string, CheckBox> kv in _categoryChecks)
                    kv.Value.IsChecked = tokens.Any(t => string.Equals(t, kv.Key, StringComparison.OrdinalIgnoreCase));

                _categoryPanel.IsEnabled = custom;
            }
            finally
            {
                _loading = false;
            }

            UpdateNamePreview();
        }

        /// <summary>Tulis isi form kembali ke preset yang sedang diedit.</summary>
        private void CommitEditor()
        {
            if (_editingIndex < 0 || _editingIndex >= _presets.Count) return;

            PresetSpec preset = _presets[_editingIndex];

            preset.Service = _serviceBox.Text.Trim();
            preset.Value = _valueBox.Text.Trim();
            preset.Material = _materialBox.Text.Trim();

            string customName = CustomFilterName();
            preset.FilterName = _nameCustomRadio.IsChecked == true && customName.Length > 0 ? customName : null;

            preset.LineColor = _lineCheck.IsChecked == true ? ToRgb(_lineColor) : null;
            preset.SurfaceColor = _surfaceCheck.IsChecked == true ? ToRgb(_surfaceColor) : null;
            preset.LinePattern = _patternCombo.SelectedItem as string ?? "Solid";
            preset.Halftone = _halftoneCheck.IsChecked == true;

            int transparency;
            preset.Transparency = UiHelpers.TryParseInt(_transparencyBox.Text, out transparency)
                ? Math.Max(0, Math.Min(100, transparency))
                : 0;

            if (_catCustomRadio.IsChecked == true)
            {
                List<string> tokens = _categoryChecks
                    .Where(kv => kv.Value.IsChecked == true)
                    .Select(kv => kv.Key)
                    .ToList();
                preset.Categories = tokens.Count > 0 ? tokens : null;
            }
            else
            {
                preset.Categories = null;
            }
        }

        private void OnIdentityChanged()
        {
            if (_loading) return;
            UpdateNamePreview();
        }

        private void OnCategoryModeChanged()
        {
            if (_loading) return;
            bool custom = _catCustomRadio.IsChecked == true;
            _categoryPanel.IsEnabled = custom;

            if (custom)
            {
                // Titik awal yang masuk akal: kategori default, tinggal disesuaikan.
                bool anyChecked = _categoryChecks.Values.Any(c => c.IsChecked == true);
                if (!anyChecked)
                    foreach (KeyValuePair<string, CheckBox> kv in _categoryChecks)
                        kv.Value.IsChecked = _config.DefaultCategories.Any(
                            t => string.Equals(t, kv.Key, StringComparison.OrdinalIgnoreCase));
            }

            UpdateNamePreview();
        }

        private void OnNameModeChanged()
        {
            if (_loading) return;
            bool custom = _nameCustomRadio.IsChecked == true;
            _nameCombo.IsEnabled = custom;

            // Titik awal yang masuk akal: nama otomatis, tinggal diganti ke filter
            // yang sudah ada lewat daftar.
            if (custom && CustomFilterName().Length == 0)
                _nameCombo.Text = _namePreview.Text;

            UpdateNamePreview();
        }

        private string CustomFilterName()
        {
            return (_nameCombo.Text ?? string.Empty).Trim();
        }

        private void UpdateNamePreview()
        {
            PresetSpec probe = new PresetSpec
            {
                Service = _serviceBox.Text.Trim(),
                Value = _valueBox.Text.Trim()
            };

            List<string> tokens = _catCustomRadio.IsChecked == true
                ? _categoryChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList()
                : _config.DefaultCategories;

            if (tokens.Count == 0)
            {
                _namePreview.Text = "(pilih minimal satu kategori)";
                _namePreview.Foreground = UiHelpers.WarnBrush;
            }
            else
            {
                _namePreview.Text = FilterService.BuildAutoFilterName(_config, probe, tokens);
                _namePreview.Foreground = Brushes.Black;
            }

            UpdateNameWarning();
        }

        private void UpdateNameWarning()
        {
            if (_nameCustomRadio.IsChecked != true)
            {
                _nameWarning.Text = string.Empty;
                return;
            }

            string name = CustomFilterName();
            if (name.Length == 0)
            {
                _nameWarning.Text = "Nama masih kosong.";
                _nameWarning.Foreground = UiHelpers.WarnBrush;
                return;
            }

            if (_existingFilterNames.Contains(name))
            {
                // Ini memang yang diminta, tapi konsekuensinya harus terlihat: filter
                // dicari by name lalu di-set ulang, jadi rule dan kategori lamanya hilang.
                _nameWarning.Text =
                    "Filter '" + name + "' sudah ada di model. Rule, kategori, dan override-nya " +
                    "akan ditimpa oleh preset ini, dan view template yang sudah memakainya " +
                    "langsung ikut berubah.";
                _nameWarning.Foreground = UiHelpers.WarnBrush;
                return;
            }

            _nameWarning.Text = "Belum ada filter bernama ini - akan dibuat baru.";
            _nameWarning.Foreground = UiHelpers.MutedBrush;
        }

        // ------------------------------------------------------------------
        // aksi daftar
        // ------------------------------------------------------------------

        private void OnAdd()
        {
            CommitEditor();
            _presets.Add(new PresetSpec
            {
                Service = "NewService",
                Value = "NEW VALUE",
                Material = "CT_NEW",
                LineColor = new[] { 128, 128, 128 },
                SurfaceColor = new[] { 128, 128, 128 },
                LinePattern = "Solid",
                Transparency = 0
            });
            RebuildList(_presets.Count - 1);
        }

        private void OnDuplicate()
        {
            CommitEditor();
            if (_editingIndex < 0 || _editingIndex >= _presets.Count) return;

            PresetSpec copy = Clone(_presets[_editingIndex]);
            copy.Service = (copy.Service ?? "Preset") + "Copy";
            copy.Value = (copy.Value ?? "VALUE") + " COPY";
            // Salinan tidak boleh ikut menunjuk filter yang sama - kalau tidak, dua
            // preset akan berebut satu filter.
            copy.FilterName = null;
            _presets.Insert(_editingIndex + 1, copy);
            RebuildList(_editingIndex + 1);
        }

        private void OnDelete()
        {
            if (_editingIndex < 0 || _editingIndex >= _presets.Count) return;

            PresetSpec preset = _presets[_editingIndex];
            MessageBoxResult answer = MessageBox.Show(
                this,
                "Hapus preset '" + preset.Label + "' dari config?" + Environment.NewLine + Environment.NewLine +
                "Filter yang sudah terlanjur dibuat di model tidak ikut terhapus - " +
                "pakai Manage untuk itu.",
                "Manage Presets",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.OK) return;

            int index = _editingIndex;
            _editingIndex = -1;
            _presets.RemoveAt(index);
            RebuildList(Math.Min(index, _presets.Count - 1));
        }

        private void Move(int delta)
        {
            CommitEditor();
            int index = _editingIndex;
            int target = index + delta;
            if (index < 0 || target < 0 || target >= _presets.Count) return;

            PresetSpec preset = _presets[index];
            _presets.RemoveAt(index);
            _presets.Insert(target, preset);
            _editingIndex = -1;
            RebuildList(target);
        }

        private void OnSave()
        {
            // Dicek sebelum commit: commit mengubah nama kosong jadi null (kembali ke
            // pola), jadi setelah itu tidak ada bedanya dengan mode otomatis.
            if (_editingIndex >= 0 && _nameCustomRadio.IsChecked == true && CustomFilterName().Length == 0)
            {
                Complain("Preset #" + (_editingIndex + 1) + " memilih nama filter sendiri " +
                         "tapi namanya masih kosong. Isi namanya, atau pilih 'Otomatis dari pola config'.");
                return;
            }

            CommitEditor();

            for (int i = 0; i < _presets.Count; i++)
            {
                PresetSpec preset = _presets[i];
                if (string.IsNullOrWhiteSpace(preset.Value))
                {
                    Complain("Preset #" + (i + 1) + " belum punya driver value. " +
                             "Tanpa itu filter tidak punya yang dicari.");
                    RebuildList(i);
                    return;
                }
                if (string.IsNullOrWhiteSpace(preset.Service))
                {
                    Complain("Preset #" + (i + 1) + " belum punya service. " +
                             "Service dipakai untuk token {service} di nama filter.");
                    RebuildList(i);
                    return;
                }
            }

            // Dua preset yang berakhir di nama filter yang sama akan saling menimpa:
            // yang terakhir dijalankan menang, dan yang pertama tampak "tidak berfungsi".
            List<string> duplicateNames = _presets
                .Select(p => FilterService.BuildFilterName(
                    _config, p, p.Categories ?? _config.DefaultCategories))
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicateNames.Count > 0)
            {
                Complain("Nama filter ini dipakai lebih dari satu preset: " +
                         string.Join(", ", duplicateNames) + Environment.NewLine + Environment.NewLine +
                         "Filter dicari by name, jadi preset-preset itu akan saling menimpa " +
                         "dan hanya yang terakhir dijalankan yang bertahan.");
                return;
            }

            List<string> duplicates = _presets
                .GroupBy(p => (p.Value ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Count > 0)
            {
                Complain("Driver value ini dipakai lebih dari satu preset: " +
                         string.Join(", ", duplicates) + Environment.NewLine + Environment.NewLine +
                         "Satu nilai driver hanya boleh punya satu warna, kalau tidak " +
                         "Sync IFC akan memilih salah satunya secara sembarang.");
                return;
            }

            try
            {
                _config.Presets = _presets;
                ConfigService.Save(_config);
                Saved = true;
                Close();
            }
            catch (Exception ex)
            {
                Complain("Gagal menyimpan config." + Environment.NewLine +
                         ConfigService.ResolveConfigPath() + Environment.NewLine + ex.Message);
            }
        }

        private void Complain(string text)
        {
            MessageBox.Show(this, text, "Manage Presets", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // ------------------------------------------------------------------
        // util
        // ------------------------------------------------------------------

        private void AddFooterButton(Panel parent, string text, double width, Action action)
        {
            Button button = UiHelpers.Btn(text, width);
            button.Click += delegate { action(); };
            parent.Children.Add(button);
        }

        private void PickLineColor()
        {
            Color? picked = ColorPickerWindow.Pick(this, _lineColor);
            if (picked == null) return;
            _lineColor = picked.Value;
            UiHelpers.SetSwatchColor(_lineSwatch, _lineColor);
            _lineCheck.IsChecked = true;
        }

        private void PickSurfaceColor()
        {
            Color? picked = ColorPickerWindow.Pick(this, _surfaceColor);
            if (picked == null) return;
            _surfaceColor = picked.Value;
            UiHelpers.SetSwatchColor(_surfaceSwatch, _surfaceColor);
            _surfaceCheck.IsChecked = true;
        }

        private void SelectPattern(string name)
        {
            string wanted = string.IsNullOrWhiteSpace(name) ? "Solid" : name.Trim();
            int index = -1;
            for (int i = 0; i < _patternCombo.Items.Count; i++)
            {
                string item = _patternCombo.Items[i] as string;
                if (string.Equals(item, wanted, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            }

            // Pattern dari config yang tidak ada di model tetap harus bisa dipilih,
            // kalau tidak diam-diam berubah jadi Solid saat disimpan ulang.
            if (index < 0)
            {
                _patternCombo.Items.Add(wanted);
                index = _patternCombo.Items.Count - 1;
            }
            _patternCombo.SelectedIndex = index;
        }

        private static List<string> BuildPatternList(IEnumerable<string> names)
        {
            List<string> list = new List<string> { "Solid" };
            foreach (string name in names ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (!list.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) list.Add(name);
            }
            return list;
        }

        private static int[] ToRgb(Color color)
        {
            return new int[] { color.R, color.G, color.B };
        }

        private static PresetSpec Clone(PresetSpec source)
        {
            return new PresetSpec
            {
                Service = source.Service,
                Value = source.Value,
                FilterName = source.FilterName,
                Material = source.Material,
                LineColor = source.LineColor == null ? null : (int[])source.LineColor.Clone(),
                SurfaceColor = source.SurfaceColor == null ? null : (int[])source.SurfaceColor.Clone(),
                LinePattern = source.LinePattern,
                Transparency = source.Transparency,
                Halftone = source.Halftone,
                Categories = source.Categories == null ? null : new List<string>(source.Categories)
            };
        }
    }
}
