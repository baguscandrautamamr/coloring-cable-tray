using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Autodesk.Revit.DB;
using Grid = System.Windows.Controls.Grid;
using Orientation = System.Windows.Controls.Orientation;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Pilih view template tujuan untuk Deploy Standard. Template yang dipakai
    /// view aktif dicentang otomatis, karena itu yang 90% dimaksud user.
    /// </summary>
    internal sealed class TemplatePickerWindow : Window
    {
        private readonly List<View> _templates;
        private readonly ListBox _list;
        private readonly CheckBox _includeActiveView;
        private readonly View _activeView;

        internal bool Confirmed { get; private set; }
        internal List<ElementId> SelectedViewIds { get; private set; }

        internal TemplatePickerWindow(Document doc, View activeView, string title, string prompt)
        {
            _activeView = activeView;
            _templates = Core.FilterService.ListViewTemplates(doc);
            SelectedViewIds = new List<ElementId>();

            Title = title;
            Width = 520;
            Height = 520;
            MinWidth = 400;
            MinHeight = 340;
            Background = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock promptBlock = UiHelpers.Label(prompt);
            promptBlock.Margin = new Thickness(0, 0, 0, 8);
            Grid.SetRow(promptBlock, 0);
            root.Children.Add(promptBlock);

            _list = new ListBox
            {
                SelectionMode = SelectionMode.Extended,
                FontFamily = UiHelpers.UiFont,
                FontSize = 12,
                BorderBrush = UiHelpers.LineBrush,
                BorderThickness = new Thickness(1)
            };
            foreach (View template in _templates) _list.Items.Add(template.Name);
            Grid.SetRow(_list, 1);
            root.Children.Add(_list);

            // Pra-pilih template view aktif.
            View resolved = Core.FilterService.ResolveTargetView(activeView);
            if (resolved != null && resolved.IsTemplate)
            {
                int index = _list.Items.IndexOf(resolved.Name);
                if (index >= 0) _list.SelectedIndex = index;
            }
            else if (_list.Items.Count > 0)
            {
                _list.SelectAll();
            }

            StackPanel footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };

            _includeActiveView = UiHelpers.Check(
                "Ikutkan view aktif juga  (" + (activeView != null ? activeView.Name : "-") + ")",
                _templates.Count == 0);
            _includeActiveView.IsEnabled = activeView != null && activeView.AreGraphicsOverridesAllowed();
            footer.Children.Add(_includeActiveView);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0)
            };

            Button selectAll = UiHelpers.Btn("Select all", 90);
            selectAll.Click += delegate { _list.SelectAll(); };
            buttons.Children.Add(selectAll);

            Button ok = UiHelpers.Btn("OK", 90, true);
            ok.Click += delegate { Submit(); };
            buttons.Children.Add(ok);

            Button cancel = UiHelpers.Btn("Cancel", 90);
            cancel.IsCancel = true;
            cancel.Click += delegate { Confirmed = false; Close(); };
            buttons.Children.Add(cancel);

            footer.Children.Add(buttons);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Content = root;
        }

        private void Submit()
        {
            List<ElementId> ids = new List<ElementId>();

            foreach (object item in _list.SelectedItems)
            {
                string name = item as string;
                View template = _templates.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.Ordinal));
                if (template != null && !ids.Any(id => id == template.Id)) ids.Add(template.Id);
            }

            if (_includeActiveView.IsChecked == true && _activeView != null &&
                _activeView.AreGraphicsOverridesAllowed() && !ids.Any(id => id == _activeView.Id))
                ids.Add(_activeView.Id);

            if (ids.Count == 0)
            {
                MessageBox.Show(this, "Pilih minimal satu template, atau centang view aktif.",
                    Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SelectedViewIds = ids;
            Confirmed = true;
            Close();
        }

        internal static TemplatePickerWindow Ask(IntPtr owner, Document doc, View activeView, string title, string prompt)
        {
            TemplatePickerWindow window = new TemplatePickerWindow(doc, activeView, title, prompt);
            UiHelpers.ShowModal(window, owner);
            return window;
        }
    }
}
