using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.DB;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;
using Color = System.Windows.Media.Color;
using Grid = System.Windows.Controls.Grid;
using Orientation = System.Windows.Controls.Orientation;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Dialog utama. Tiga hal yang membuatnya lebih cepat dari dialog native Revit:
    /// target langsung ke view template, nama filter auto-generate dari pola config,
    /// dan tombol "Create &amp; New" yang tidak menutup dialog.
    /// </summary>
    internal sealed class NewFilterWindow : Window
    {
        private readonly Document _doc;
        private readonly ColoringConfig _config;
        private readonly View _activeView;
        private readonly int _selectionCount;
        private readonly List<View> _templates;

        // Preset
        private readonly ComboBox _presetCombo;

        // Rules
        private readonly StackPanel _rulesPanel;
        private readonly List<RuleRowControls> _ruleRows = new List<RuleRowControls>();
        private readonly RadioButton _logicAnd;

        // Categories
        private readonly Dictionary<string, CheckBox> _categoryChecks = new Dictionary<string, CheckBox>();

        // Graphics
        private readonly CheckBox _lineCheck;
        private readonly Border _lineSwatch;
        private readonly ComboBox _linePatternCombo;
        private readonly CheckBox _surfaceCheck;
        private readonly Border _surfaceSwatch;
        private readonly TextBox _transparencyBox;
        private readonly CheckBox _halftoneCheck;
        private Color _lineColor = Colors.Blue;
        private Color _surfaceColor = Colors.Blue;

        // Target
        private readonly RadioButton _targetTemplateRadio;
        private readonly ComboBox _templateCombo;
        private readonly CheckBox _otherTemplatesCheck;
        private readonly ListBox _otherTemplatesList;
        private readonly TextBlock _templateWarning;

        // Name
        private readonly TextBlock _autoNameBlock;
        private readonly CheckBox _overrideNameCheck;
        private readonly TextBox _overrideNameBox;

        // Selection tagging
        private readonly CheckBox _tagSelectionCheck;

        private readonly CheckBox _savePresetCheck;
        private readonly TextBox _presetServiceBox;

        /// <summary>Request yang sudah dikonfirmasi user; null kalau dibatalkan.</summary>
        internal FilterRequest Result { get; private set; }

        /// <summary>True kalau user menekan "Create &amp; New" - dialog dibuka ulang oleh command.</summary>
        internal bool CreateAnother { get; private set; }

        internal NewFilterWindow(Document doc, View activeView, ColoringConfig config, int selectionCount)
        {
            _doc = doc;
            _config = config;
            _activeView = activeView;
            _selectionCount = selectionCount;
            _templates = FilterService.ListViewTemplates(doc);

            Title = "New Cable Tray Filter";
            Width = 660;
            Height = 800;
            MinWidth = 560;
            MinHeight = 560;
            Background = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            Grid root = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel body = new StackPanel();
            ScrollViewer scroll = new ScrollViewer
            {
                Content = body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 8, 0)
            };
            Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            // ---------- Preset ----------
            StackPanel presetRow = new StackPanel { Orientation = Orientation.Horizontal };
            presetRow.Children.Add(UiHelpers.Label("Preset:", true));
            _presetCombo = UiHelpers.Combo(BuildPresetLabels(), null, 300);
            _presetCombo.Margin = new Thickness(8, 0, 8, 0);
            _presetCombo.SelectionChanged += delegate { LoadSelectedPreset(); };
            presetRow.Children.Add(_presetCombo);
            body.Children.Add(presetRow);

            // ---------- Rules ----------
            body.Children.Add(UiHelpers.SectionHeader("Rule"));
            _rulesPanel = new StackPanel();
            body.Children.Add(_rulesPanel);

            StackPanel ruleActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            Button addRule = UiHelpers.SmallBtn("+ Add Rule", 90);
            addRule.Margin = new Thickness(0, 0, 16, 0);
            addRule.Click += delegate { AddRuleRow(null); };
            ruleActions.Children.Add(addRule);

            ruleActions.Children.Add(UiHelpers.Label("Logic:"));
            _logicAnd = UiHelpers.Radio("AND", "logic", true);
            _logicAnd.Margin = new Thickness(8, 3, 8, 3);
            ruleActions.Children.Add(_logicAnd);
            ruleActions.Children.Add(UiHelpers.Radio("OR", "logic", false));
            body.Children.Add(ruleActions);

            // ---------- Categories ----------
            body.Children.Add(UiHelpers.SectionHeader("Categories"));
            UniformGridLike categoryGrid = new UniformGridLike();
            foreach (CategoryHelper.CategoryOption option in CategoryHelper.Options)
            {
                bool isDefault = _config.DefaultCategories.Any(
                    t => string.Equals(t, option.Token, StringComparison.OrdinalIgnoreCase));
                CheckBox check = UiHelpers.Check(option.Display, isDefault);
                check.Checked += delegate { OnCategoriesChanged(); };
                check.Unchecked += delegate { OnCategoriesChanged(); };
                _categoryChecks[option.Token] = check;
                categoryGrid.Add(check);
            }
            body.Children.Add(categoryGrid.Panel);

            // ---------- Graphics ----------
            body.Children.Add(UiHelpers.SectionHeader("Graphics"));

            StackPanel lineRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
            _lineCheck = UiHelpers.Check("Lines", true);
            _lineCheck.Width = 90;
            lineRow.Children.Add(_lineCheck);
            _lineSwatch = UiHelpers.Swatch(_lineColor);
            _lineSwatch.MouseLeftButtonUp += delegate { PickLineColor(); };
            lineRow.Children.Add(_lineSwatch);
            Button lineColorBtn = UiHelpers.SmallBtn("Color...", 66);
            lineColorBtn.Click += delegate { PickLineColor(); };
            lineRow.Children.Add(lineColorBtn);
            TextBlock patternLabel = UiHelpers.Label("Pattern:");
            patternLabel.Margin = new Thickness(14, 0, 6, 0);
            lineRow.Children.Add(patternLabel);
            _linePatternCombo = UiHelpers.Combo(GraphicsHelper.ListLinePatternNames(doc), "Solid", 150);
            lineRow.Children.Add(_linePatternCombo);
            body.Children.Add(lineRow);

            StackPanel surfaceRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
            _surfaceCheck = UiHelpers.Check("Surface", false);
            _surfaceCheck.Width = 90;
            surfaceRow.Children.Add(_surfaceCheck);
            _surfaceSwatch = UiHelpers.Swatch(_surfaceColor);
            _surfaceSwatch.MouseLeftButtonUp += delegate { PickSurfaceColor(); };
            surfaceRow.Children.Add(_surfaceSwatch);
            Button surfaceColorBtn = UiHelpers.SmallBtn("Color...", 66);
            surfaceColorBtn.Click += delegate { PickSurfaceColor(); };
            surfaceRow.Children.Add(surfaceColorBtn);
            body.Children.Add(surfaceRow);

            StackPanel extraRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            extraRow.Children.Add(UiHelpers.Label("Transparency:"));
            _transparencyBox = UiHelpers.Text("0", 46);
            _transparencyBox.Margin = new Thickness(6, 0, 4, 0);
            extraRow.Children.Add(_transparencyBox);
            extraRow.Children.Add(UiHelpers.Label("%"));
            _halftoneCheck = UiHelpers.Check("Halftone", false);
            _halftoneCheck.Margin = new Thickness(20, 3, 0, 3);
            extraRow.Children.Add(_halftoneCheck);
            body.Children.Add(extraRow);

            body.Children.Add(UiHelpers.Muted(
                "Warna di sini hanya untuk tampilan Revit - tidak ikut ke IFC/NWC. " +
                "Untuk export, pakai Sync IFC di panel SYNC EXPORT."));

            // ---------- Target ----------
            body.Children.Add(UiHelpers.SectionHeader("Target"));

            View resolvedTemplate = FilterService.ResolveTargetView(activeView);
            bool activeHasTemplate = resolvedTemplate != null && resolvedTemplate.IsTemplate;

            _targetTemplateRadio = UiHelpers.Radio("View Template", "target", activeHasTemplate || _templates.Count > 0);
            StackPanel templateRow = new StackPanel { Orientation = Orientation.Horizontal };
            templateRow.Children.Add(_targetTemplateRadio);
            _templateCombo = UiHelpers.Combo(
                _templates.Select(v => v.Name).ToList(),
                activeHasTemplate ? resolvedTemplate.Name : null,
                300);
            _templateCombo.Margin = new Thickness(8, 0, 0, 0);
            _templateCombo.SelectionChanged += delegate { UpdateTemplateWarning(); };
            templateRow.Children.Add(_templateCombo);
            body.Children.Add(templateRow);

            RadioButton activeViewRadio = UiHelpers.Radio(
                "Active view only  (" + (activeView != null ? activeView.Name : "-") + ")",
                "target",
                !(activeHasTemplate || _templates.Count > 0));
            body.Children.Add(activeViewRadio);

            _templateWarning = UiHelpers.Label(string.Empty);
            _templateWarning.Foreground = UiHelpers.WarnBrush;
            _templateWarning.FontSize = 11;
            _templateWarning.Margin = new Thickness(0, 2, 0, 0);
            body.Children.Add(_templateWarning);

            _otherTemplatesCheck = UiHelpers.Check("Also apply to other templates", false);
            _otherTemplatesCheck.Margin = new Thickness(0, 8, 0, 2);
            _otherTemplatesCheck.Checked += delegate { _otherTemplatesList.IsEnabled = true; };
            _otherTemplatesCheck.Unchecked += delegate { _otherTemplatesList.IsEnabled = false; };
            body.Children.Add(_otherTemplatesCheck);

            _otherTemplatesList = new ListBox
            {
                SelectionMode = SelectionMode.Extended,
                Height = 104,
                FontFamily = UiHelpers.UiFont,
                FontSize = 12,
                IsEnabled = false,
                BorderBrush = UiHelpers.LineBrush,
                BorderThickness = new Thickness(1)
            };
            foreach (View template in _templates) _otherTemplatesList.Items.Add(template.Name);
            body.Children.Add(_otherTemplatesList);

            // ---------- Name ----------
            body.Children.Add(UiHelpers.SectionHeader("Name"));
            _autoNameBlock = UiHelpers.Label(string.Empty);
            _autoNameBlock.FontFamily = UiHelpers.MonoFont;
            _autoNameBlock.FontSize = 11.5;
            _autoNameBlock.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(_autoNameBlock);

            StackPanel overrideRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            _overrideNameCheck = UiHelpers.Check("Override name:", false);
            _overrideNameCheck.Checked += delegate { _overrideNameBox.IsEnabled = true; };
            _overrideNameCheck.Unchecked += delegate { _overrideNameBox.IsEnabled = false; };
            overrideRow.Children.Add(_overrideNameCheck);
            _overrideNameBox = UiHelpers.Text(string.Empty, 340);
            _overrideNameBox.IsEnabled = false;
            overrideRow.Children.Add(_overrideNameBox);
            body.Children.Add(overrideRow);

            // ---------- Extras ----------
            _tagSelectionCheck = UiHelpers.Check(
                "Tag current selection with this value  (" + _selectionCount + " el.)",
                _selectionCount > 0);
            _tagSelectionCheck.IsEnabled = _selectionCount > 0;
            _tagSelectionCheck.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(_tagSelectionCheck);

            StackPanel savePresetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            _savePresetCheck = UiHelpers.Check("Save as preset, service name:", false);
            savePresetRow.Children.Add(_savePresetCheck);
            _presetServiceBox = UiHelpers.Text(string.Empty, 180);
            savePresetRow.Children.Add(_presetServiceBox);
            body.Children.Add(savePresetRow);

            // ---------- Buttons ----------
            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            Button create = UiHelpers.Btn("Create", 100, true);
            create.Click += delegate { Submit(false); };
            buttons.Children.Add(create);
            Button createNew = UiHelpers.Btn("Create & New", 120);
            createNew.Click += delegate { Submit(true); };
            buttons.Children.Add(createNew);
            Button cancel = UiHelpers.Btn("Cancel", 90);
            cancel.IsCancel = true;
            cancel.Click += delegate { Result = null; Close(); };
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 1);
            root.Children.Add(buttons);

            Content = root;

            // Isi baris rule pertama dan sinkronkan nama otomatis.
            AddRuleRow(null);
            // SelectedIndex sudah 0 dari factory, jadi SelectionChanged tidak akan
            // menyala sendiri - panggil langsung.
            if (_config.Presets.Count > 0) LoadSelectedPreset();
            else RefreshAutoName();

            UpdateTemplateWarning();
        }

        // ------------------------------------------------------------------
        // Rule rows
        // ------------------------------------------------------------------

        private sealed class RuleRowControls
        {
            internal Grid Row;
            internal ComboBox Parameter;
            internal ComboBox Operator;
            internal TextBox Value;
        }

        private void AddRuleRow(RuleSpec initial)
        {
            List<string> parameterNames = FilterService.ListFilterableParameterNames(_doc, CurrentCategoryIds());
            if (parameterNames.Count == 0) parameterNames.Add(_config.DriverParameter);

            string wantedParameter = initial != null && !string.IsNullOrWhiteSpace(initial.ParameterName)
                ? initial.ParameterName
                : _config.DriverParameter;

            if (!parameterNames.Contains(wantedParameter, StringComparer.OrdinalIgnoreCase))
                parameterNames.Insert(0, wantedParameter);

            Grid row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

            ComboBox parameterCombo = UiHelpers.Combo(parameterNames, wantedParameter);
            parameterCombo.Margin = new Thickness(0, 0, 6, 0);
            UiHelpers.Place(row, parameterCombo, 0, 0);

            List<string> operatorLabels = RuleOperators.AllOperators.Select(RuleOperators.Label).ToList();
            string operatorLabel = RuleOperators.Label(
                initial != null ? initial.Operator : RuleOperators.Parse(_config.DefaultOperator));
            ComboBox operatorCombo = UiHelpers.Combo(operatorLabels, operatorLabel);
            operatorCombo.Margin = new Thickness(0, 0, 6, 0);
            UiHelpers.Place(row, operatorCombo, 0, 1);

            TextBox valueBox = UiHelpers.Text(initial != null ? initial.Value : string.Empty);
            UiHelpers.Place(row, valueBox, 0, 2);

            valueBox.IsEnabled = RuleOperators.NeedsValue(
                initial != null ? initial.Operator : RuleOperators.Parse(_config.DefaultOperator));
            operatorCombo.SelectionChanged += delegate
            {
                RuleOperator op = RuleOperators.Parse(operatorCombo.SelectedItem as string);
                valueBox.IsEnabled = RuleOperators.NeedsValue(op);
            };

            RuleRowControls controls = new RuleRowControls
            {
                Row = row,
                Parameter = parameterCombo,
                Operator = operatorCombo,
                Value = valueBox
            };

            Button remove = UiHelpers.SmallBtn("x", 22);
            remove.ToolTip = "Hapus rule ini";
            remove.Click += delegate
            {
                if (_ruleRows.Count <= 1) return;
                _ruleRows.Remove(controls);
                _rulesPanel.Children.Remove(row);
                RefreshAutoName();
            };
            UiHelpers.Place(row, remove, 0, 3);

            valueBox.TextChanged += delegate { RefreshAutoName(); };

            _ruleRows.Add(controls);
            _rulesPanel.Children.Add(row);
        }

        // ------------------------------------------------------------------
        // Preset
        // ------------------------------------------------------------------

        private List<string> BuildPresetLabels()
        {
            List<string> labels = new List<string>();
            foreach (PresetSpec preset in _config.Presets) labels.Add(preset.Label);
            if (labels.Count == 0) labels.Add("(config belum punya preset)");
            return labels;
        }

        private void LoadSelectedPreset()
        {
            int index = _presetCombo.SelectedIndex;
            if (index < 0 || index >= _config.Presets.Count) return;

            PresetSpec preset = _config.Presets[index];

            // Rule pertama mengikuti preset; rule tambahan dibiarkan apa adanya.
            if (_ruleRows.Count > 0)
            {
                RuleRowControls first = _ruleRows[0];
                SelectComboItem(first.Parameter, _config.DriverParameter);
                SelectComboItem(first.Operator, RuleOperators.Label(RuleOperators.Parse(_config.DefaultOperator)));
                first.Value.Text = preset.Value ?? string.Empty;
            }

            List<string> categories = preset.Categories ?? _config.DefaultCategories;
            foreach (KeyValuePair<string, CheckBox> kv in _categoryChecks)
                kv.Value.IsChecked = categories.Any(t => string.Equals(t, kv.Key, StringComparison.OrdinalIgnoreCase));

            if (preset.LineColor != null)
            {
                _lineColor = GraphicsHelper.ToMediaColor(preset.LineColor);
                UiHelpers.SetSwatchColor(_lineSwatch, _lineColor);
                _lineCheck.IsChecked = true;
            }

            if (preset.SurfaceColor != null)
            {
                _surfaceColor = GraphicsHelper.ToMediaColor(preset.SurfaceColor);
                UiHelpers.SetSwatchColor(_surfaceSwatch, _surfaceColor);
                _surfaceCheck.IsChecked = true;
            }
            else
            {
                _surfaceCheck.IsChecked = false;
            }

            SelectComboItem(_linePatternCombo, string.IsNullOrWhiteSpace(preset.LinePattern) ? "Solid" : preset.LinePattern);
            _transparencyBox.Text = (preset.Transparency ?? 0).ToString();
            _halftoneCheck.IsChecked = preset.Halftone;
            _presetServiceBox.Text = preset.Service ?? string.Empty;

            RefreshAutoName();
        }

        private static void SelectComboItem(ComboBox combo, string value)
        {
            if (combo == null || value == null) return;
            int index = combo.Items.IndexOf(value);
            if (index >= 0) combo.SelectedIndex = index;
        }

        // ------------------------------------------------------------------
        // Reactions
        // ------------------------------------------------------------------

        private void OnCategoriesChanged()
        {
            RefreshAutoName();
        }

        private List<string> CurrentCategoryTokens()
        {
            return _categoryChecks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToList();
        }

        private List<ElementId> CurrentCategoryIds()
        {
            return CategoryHelper.ToCategoryIds(CurrentCategoryTokens());
        }

        private void RefreshAutoName()
        {
            string value = _ruleRows.Count > 0 ? (_ruleRows[0].Value.Text ?? string.Empty).Trim() : string.Empty;
            string service = !string.IsNullOrWhiteSpace(_presetServiceBox.Text)
                ? _presetServiceBox.Text.Trim()
                : LookupServiceForValue(value);

            PresetSpec pseudo = new PresetSpec { Service = service, Value = value };
            string name = FilterService.BuildFilterName(_config, pseudo, CurrentCategoryTokens());

            _autoNameBlock.Text = "Auto:  " + name;
            if (_overrideNameCheck.IsChecked != true)
                _overrideNameBox.Text = name;
        }

        private string LookupServiceForValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            PresetSpec match = _config.Presets.FirstOrDefault(
                p => string.Equals(p.Value, value, StringComparison.OrdinalIgnoreCase));
            return match != null ? match.Service : value;
        }

        private void UpdateTemplateWarning()
        {
            View selected = SelectedTemplate();
            if (selected == null)
            {
                _templateWarning.Text = _templates.Count == 0
                    ? "Model ini belum punya view template. Filter hanya akan berlaku di view aktif."
                    : string.Empty;
                return;
            }

            _templateWarning.Text = FilterService.FiltersControlledByTemplate(selected)
                ? string.Empty
                : "Filters di-uncheck di template '" + selected.Name + "'. Filter tetap dibuat, " +
                  "tapi tidak akan menyebar ke view sampai Filters dicentang di Manage View Templates.";
        }

        private View SelectedTemplate()
        {
            string name = _templateCombo.SelectedItem as string;
            if (string.IsNullOrEmpty(name)) return null;
            return _templates.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.Ordinal));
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

        // ------------------------------------------------------------------
        // Submit
        // ------------------------------------------------------------------

        private void Submit(bool another)
        {
            List<string> categoryTokens = CurrentCategoryTokens();
            if (categoryTokens.Count == 0)
            {
                Warn("Pilih minimal satu kategori.");
                return;
            }

            List<RuleSpec> rules = new List<RuleSpec>();
            foreach (RuleRowControls controls in _ruleRows)
            {
                string parameterName = controls.Parameter.SelectedItem as string ?? controls.Parameter.Text;
                RuleOperator op = RuleOperators.Parse(controls.Operator.SelectedItem as string);
                string value = (controls.Value.Text ?? string.Empty).Trim();

                if (string.IsNullOrWhiteSpace(parameterName))
                {
                    Warn("Parameter di salah satu rule belum dipilih.");
                    return;
                }
                if (RuleOperators.NeedsValue(op) && string.IsNullOrWhiteSpace(value))
                {
                    Warn("Nilai rule '" + parameterName + "' belum diisi.");
                    return;
                }

                rules.Add(new RuleSpec { ParameterName = parameterName, Operator = op, Value = value });
            }

            if (rules.Count == 0)
            {
                Warn("Belum ada rule.");
                return;
            }

            // Parameter harus benar-benar filterable untuk kombinasi kategori ini,
            // kalau tidak Revit menolak saat transaction dan pesannya tidak jelas.
            List<ElementId> categoryIds = CategoryHelper.ToCategoryIds(categoryTokens);
            foreach (RuleSpec rule in rules)
            {
                if (FilterService.ResolveFilterableParameterId(_doc, categoryIds, rule.ParameterName) ==
                    ElementId.InvalidElementId)
                {
                    Warn("Parameter '" + rule.ParameterName + "' tidak bisa dipakai sebagai filter untuk " +
                         "kombinasi kategori yang dipilih. Pilih parameter lain, atau kurangi kategori.");
                    return;
                }
            }

            int transparency;
            if (!UiHelpers.TryParseInt(_transparencyBox.Text, out transparency)) transparency = 0;
            if (transparency < 0 || transparency > 100)
            {
                Warn("Transparency harus 0-100.");
                return;
            }

            List<ElementId> targets = CollectTargetViewIds();
            if (targets.Count == 0)
            {
                Warn("Tidak ada view/template target yang valid.");
                return;
            }

            string filterName = _overrideNameCheck.IsChecked == true
                ? (_overrideNameBox.Text ?? string.Empty).Trim()
                : StripAutoPrefix(_autoNameBlock.Text);

            if (string.IsNullOrWhiteSpace(filterName))
            {
                Warn("Nama filter kosong.");
                return;
            }

            FilterRequest request = new FilterRequest
            {
                FilterName = filterName,
                CategoryTokens = categoryTokens,
                Rules = rules,
                Logic = _logicAnd.IsChecked == true ? RuleLogic.And : RuleLogic.Or,
                UseLineColor = _lineCheck.IsChecked == true,
                LineColor = GraphicsHelper.ToRgb(_lineColor),
                LinePattern = _linePatternCombo.SelectedItem as string ?? "Solid",
                UseSurfaceColor = _surfaceCheck.IsChecked == true,
                SurfaceColor = GraphicsHelper.ToRgb(_surfaceColor),
                Transparency = transparency,
                Halftone = _halftoneCheck.IsChecked == true,
                TargetViewIds = targets,
                TagSelection = _tagSelectionCheck.IsChecked == true && _selectionCount > 0,
                SaveAsPreset = _savePresetCheck.IsChecked == true,
                PresetService = (_presetServiceBox.Text ?? string.Empty).Trim()
            };

            Result = request;
            CreateAnother = another;
            Close();
        }

        private static string StripAutoPrefix(string autoLabel)
        {
            string text = autoLabel ?? string.Empty;
            const string prefix = "Auto:";
            int index = text.IndexOf(prefix, StringComparison.Ordinal);
            return (index >= 0 ? text.Substring(index + prefix.Length) : text).Trim();
        }

        private List<ElementId> CollectTargetViewIds()
        {
            List<ElementId> ids = new List<ElementId>();

            if (_targetTemplateRadio.IsChecked == true)
            {
                View template = SelectedTemplate();
                if (template != null) ids.Add(template.Id);
            }
            else if (_activeView != null && _activeView.AreGraphicsOverridesAllowed())
            {
                ids.Add(_activeView.Id);
            }

            if (_otherTemplatesCheck.IsChecked == true)
            {
                foreach (object item in _otherTemplatesList.SelectedItems)
                {
                    string name = item as string;
                    View template = _templates.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.Ordinal));
                    if (template != null && !ids.Any(id => id == template.Id)) ids.Add(template.Id);
                }
            }

            return ids;
        }

        private void Warn(string message)
        {
            MessageBox.Show(this, message, "New Cable Tray Filter", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        /// <summary>Panel wrap sederhana untuk checkbox kategori dua kolom.</summary>
        private sealed class UniformGridLike
        {
            internal readonly WrapPanel Panel = new WrapPanel();

            internal void Add(UIElement element)
            {
                FrameworkElement fe = element as FrameworkElement;
                if (fe != null) fe.Width = 180;
                Panel.Children.Add(element);
            }
        }
    }
}
