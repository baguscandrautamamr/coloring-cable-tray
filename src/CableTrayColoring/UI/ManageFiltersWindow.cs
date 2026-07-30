using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CableTrayColoring.Configuration;
using CableTrayColoring.Core;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using Grid = System.Windows.Controls.Grid;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Lihat / pasang / lepas / hapus filter yang dikelola add-in. Transaction
    /// dijalankan langsung dari sini - dialog modal yang dibuka dari
    /// IExternalCommand masih berada dalam konteks API Revit.
    /// </summary>
    internal sealed class ManageFiltersWindow : Window
    {
        private readonly UIDocument _uidoc;
        private readonly Document _doc;
        private readonly ColoringConfig _config;
        private readonly ListBox _list;
        private readonly TextBox _details;
        private readonly ComboBox _templateCombo;
        private List<ParameterFilterElement> _filters = new List<ParameterFilterElement>();
        private List<View> _templates = new List<View>();

        internal ManageFiltersWindow(UIDocument uidoc, ColoringConfig config)
        {
            _uidoc = uidoc;
            _doc = uidoc.Document;
            _config = config;

            Title = "Manage Cable Tray Filters";
            Width = 880;
            Height = 560;
            MinWidth = 640;
            MinHeight = 400;
            Background = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock header = UiHelpers.Label(
                "Filter dengan prefix '" + config.Prefix + "'. Kalau tidak ada yang cocok, semua filter ditampilkan.", false);
            header.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(header, 0);
            Grid.SetColumnSpan(header, 2);
            root.Children.Add(header);

            _list = new ListBox
            {
                FontFamily = UiHelpers.UiFont,
                FontSize = 12,
                BorderBrush = UiHelpers.LineBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0)
            };
            _list.SelectionChanged += delegate { RefreshDetails(); };
            Grid.SetRow(_list, 1);
            Grid.SetColumn(_list, 0);
            root.Children.Add(_list);

            _details = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = UiHelpers.MonoFont,
                FontSize = 11.5,
                Padding = new Thickness(8),
                BorderBrush = UiHelpers.LineBrush,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFB))
            };
            Grid.SetRow(_details, 1);
            Grid.SetColumn(_details, 1);
            root.Children.Add(_details);

            StackPanel footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };

            StackPanel templateRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            templateRow.Children.Add(UiHelpers.Label("Target template / view:", true));
            _templateCombo = UiHelpers.Combo(new List<string>(), null, 320);
            _templateCombo.Margin = new Thickness(8, 0, 0, 0);
            templateRow.Children.Add(_templateCombo);
            footer.Children.Add(templateRow);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            Button apply = UiHelpers.Btn("Pasang ke target", 130);
            apply.Click += delegate { ApplySelectedToTarget(); };
            buttons.Children.Add(apply);

            Button remove = UiHelpers.Btn("Lepas dari target", 130);
            remove.Click += delegate { RemoveSelectedFromTarget(); };
            buttons.Children.Add(remove);

            Button select = UiHelpers.Btn("Pilih elemen", 110);
            select.ToolTip = "Pilih elemen di model yang cocok dengan filter ini";
            select.Click += delegate { SelectMatchingElements(); };
            buttons.Children.Add(select);

            Button delete = UiHelpers.Btn("Hapus filter", 110);
            delete.Click += delegate { DeleteSelected(); };
            buttons.Children.Add(delete);

            Button close = UiHelpers.Btn("Close", 90, true);
            close.IsCancel = true;
            close.Click += delegate { Close(); };
            buttons.Children.Add(close);

            footer.Children.Add(buttons);
            Grid.SetRow(footer, 2);
            Grid.SetColumnSpan(footer, 2);
            root.Children.Add(footer);

            Content = root;

            ReloadAll();
        }

        private void ReloadAll()
        {
            _filters = FilterService.ListManagedFilters(_doc, _config);
            _templates = FilterService.ListViewTemplates(_doc);

            _list.Items.Clear();
            foreach (ParameterFilterElement filter in _filters) _list.Items.Add(filter.Name);
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;

            _templateCombo.Items.Clear();
            View active = _uidoc.ActiveView;
            View resolved = FilterService.ResolveTargetView(active);
            foreach (View template in _templates) _templateCombo.Items.Add(TemplateLabel(template));
            if (active != null && active.AreGraphicsOverridesAllowed())
                _templateCombo.Items.Add(ActiveViewLabel(active));

            if (_templateCombo.Items.Count > 0)
            {
                string preferred = resolved != null && resolved.IsTemplate
                    ? TemplateLabel(resolved)
                    : (active != null ? ActiveViewLabel(active) : null);
                int index = preferred != null ? _templateCombo.Items.IndexOf(preferred) : -1;
                _templateCombo.SelectedIndex = index >= 0 ? index : 0;
            }

            RefreshDetails();
        }

        private static string TemplateLabel(View template)
        {
            return "[Template] " + template.Name;
        }

        private static string ActiveViewLabel(View view)
        {
            return "[View] " + view.Name;
        }

        private ParameterFilterElement SelectedFilter()
        {
            int index = _list.SelectedIndex;
            return index >= 0 && index < _filters.Count ? _filters[index] : null;
        }

        private View SelectedTargetView()
        {
            string label = _templateCombo.SelectedItem as string;
            if (string.IsNullOrEmpty(label)) return null;

            if (label.StartsWith("[Template] ", StringComparison.Ordinal))
            {
                string name = label.Substring("[Template] ".Length);
                return _templates.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.Ordinal));
            }

            View active = _uidoc.ActiveView;
            return active != null && active.AreGraphicsOverridesAllowed() ? active : null;
        }

        private void RefreshDetails()
        {
            ParameterFilterElement filter = SelectedFilter();
            if (filter == null)
            {
                _details.Text = _filters.Count == 0
                    ? "Belum ada filter di model ini.\r\n\r\nPakai New Filter atau Deploy Standard untuk membuatnya."
                    : string.Empty;
                return;
            }

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine(filter.Name);
            sb.AppendLine(new string('-', Math.Min(filter.Name.Length, 60)));
            sb.AppendLine();

            sb.AppendLine("Kategori:");
            foreach (ElementId categoryId in filter.GetCategories())
            {
                Category category = Category.GetCategory(_doc, categoryId);
                sb.AppendLine("  " + (category != null ? category.Name : categoryId.ToString()));
            }

            sb.AppendLine();
            List<View> users = FilterService.FindViewsUsingFilter(_doc, filter.Id);
            List<View> templates = users.Where(v => v.IsTemplate).ToList();
            List<View> plainViews = users.Where(v => !v.IsTemplate).ToList();

            sb.AppendLine("Dipakai di " + templates.Count + " template, " + plainViews.Count + " view langsung.");
            foreach (View v in templates.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase))
            {
                string flag = FilterService.FiltersControlledByTemplate(v) ? "" : "   !! Filters di-uncheck";
                sb.AppendLine("  [T] " + v.Name + flag);
            }
            foreach (View v in plainViews.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).Take(25))
                sb.AppendLine("  [V] " + v.Name);
            if (plainViews.Count > 25) sb.AppendLine("  ... dan " + (plainViews.Count - 25) + " lagi");

            _details.Text = sb.ToString();
        }

        private void ApplySelectedToTarget()
        {
            ParameterFilterElement filter = SelectedFilter();
            View target = SelectedTargetView();
            if (filter == null || target == null) { Warn("Pilih filter dan target dulu."); return; }

            PresetSpec matching = _config.Presets.FirstOrDefault(
                p => string.Equals(FilterService.BuildFilterName(_config, p, p.Categories ?? _config.DefaultCategories),
                                   filter.Name, StringComparison.OrdinalIgnoreCase));

            try
            {
                using (Transaction t = new Transaction(_doc, "CT: pasang filter ke view"))
                {
                    t.Start();
                    OverrideGraphicSettings ogs = matching != null
                        ? GraphicsHelper.Build(_doc, matching)
                        : new OverrideGraphicSettings();
                    FilterService.ApplyToView(target, filter, ogs);
                    t.Commit();
                }

                string note = matching == null
                    ? "\r\n\r\nFilter ini tidak cocok dengan preset mana pun di config, jadi override-nya dikosongkan. " +
                      "Set warnanya lewat New Filter atau Deploy Standard."
                    : string.Empty;

                Info("Filter dipasang ke '" + target.Name + "'." + note);
                RefreshDetails();
            }
            catch (Exception ex)
            {
                Warn("Gagal memasang filter: " + ex.Message);
            }
        }

        private void RemoveSelectedFromTarget()
        {
            ParameterFilterElement filter = SelectedFilter();
            View target = SelectedTargetView();
            if (filter == null || target == null) { Warn("Pilih filter dan target dulu."); return; }

            try
            {
                using (Transaction t = new Transaction(_doc, "CT: lepas filter dari view"))
                {
                    t.Start();
                    FilterService.RemoveFromView(target, filter);
                    t.Commit();
                }
                RefreshDetails();
            }
            catch (Exception ex)
            {
                Warn("Gagal melepas filter: " + ex.Message);
            }
        }

        private void DeleteSelected()
        {
            ParameterFilterElement filter = SelectedFilter();
            if (filter == null) { Warn("Pilih filter dulu."); return; }

            int usedBy = FilterService.FindViewsUsingFilter(_doc, filter.Id).Count;
            MessageBoxResult answer = MessageBox.Show(
                this,
                "Hapus filter '" + filter.Name + "'?\r\n\r\n" +
                "Filter ini dipakai di " + usedBy + " view/template. Menghapusnya akan " +
                "menghilangkan override warna di semua view tersebut.",
                "Hapus filter",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes) return;

            try
            {
                using (Transaction t = new Transaction(_doc, "CT: hapus filter"))
                {
                    t.Start();
                    _doc.Delete(filter.Id);
                    t.Commit();
                }
                ReloadAll();
            }
            catch (Exception ex)
            {
                Warn("Gagal menghapus filter: " + ex.Message);
            }
        }

        private void SelectMatchingElements()
        {
            ParameterFilterElement filter = SelectedFilter();
            if (filter == null) { Warn("Pilih filter dulu."); return; }

            try
            {
                ElementFilter elementFilter = filter.GetElementFilter();
                ICollection<ElementId> categories = filter.GetCategories();

                List<ElementId> matched = new List<ElementId>();
                foreach (ElementId categoryId in categories)
                {
                    FilteredElementCollector collector = new FilteredElementCollector(_doc)
                        .WhereElementIsNotElementType()
                        .OfCategoryId(categoryId);

                    if (elementFilter != null) collector = collector.WherePasses(elementFilter);
                    matched.AddRange(collector.ToElementIds());
                }

                _uidoc.Selection.SetElementIds(matched);
                Info(matched.Count + " elemen terpilih di model.");
            }
            catch (Exception ex)
            {
                Warn("Gagal memilih elemen: " + ex.Message);
            }
        }

        private void Warn(string message)
        {
            MessageBox.Show(this, message, "Manage Filters", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void Info(string message)
        {
            MessageBox.Show(this, message, "Manage Filters", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
