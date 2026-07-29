using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Pabrik kontrol WPF. UI dibangun dari kode, bukan XAML, supaya semua
    /// referensi kontrol dicek compiler - bukan baru meledak saat runtime di Revit.
    /// </summary>
    internal static class UiHelpers
    {
        internal static readonly FontFamily UiFont = new FontFamily("Segoe UI");
        internal static readonly FontFamily MonoFont = new FontFamily("Consolas");

        internal static readonly Brush SectionBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x5A, 0x60));
        internal static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x70, 0x76, 0x7C));
        internal static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(0xD5, 0xD8, 0xDC));
        internal static readonly Brush WarnBrush = new SolidColorBrush(Color.FromRgb(0xB0, 0x4A, 0x10));

        internal static void ShowModal(Window window, IntPtr ownerHandle)
        {
            if (window == null) return;
            if (ownerHandle != IntPtr.Zero)
            {
                WindowInteropHelper helper = new WindowInteropHelper(window);
                helper.Owner = ownerHandle;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            window.ShowDialog();
        }

        internal static TextBlock Label(string text, bool bold = false)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontFamily = UiFont,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            if (bold) tb.FontWeight = FontWeights.SemiBold;
            return tb;
        }

        internal static TextBlock Muted(string text)
        {
            TextBlock tb = Label(text);
            tb.Foreground = MutedBrush;
            tb.FontSize = 11;
            return tb;
        }

        /// <summary>Judul seksi dengan garis bawah, seperti "-- RULE ----" di rancangan.</summary>
        internal static FrameworkElement SectionHeader(string text)
        {
            DockPanel panel = new DockPanel { Margin = new Thickness(0, 14, 0, 6) };

            TextBlock title = new TextBlock
            {
                Text = text.ToUpperInvariant(),
                FontFamily = UiFont,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = SectionBrush,
                Margin = new Thickness(0, 0, 8, 0)
            };
            DockPanel.SetDock(title, Dock.Left);
            panel.Children.Add(title);

            Border rule = new Border
            {
                Height = 1,
                Background = LineBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            panel.Children.Add(rule);

            return panel;
        }

        internal static TextBox Text(string value, double width = double.NaN)
        {
            TextBox tb = new TextBox
            {
                Text = value ?? string.Empty,
                FontFamily = UiFont,
                FontSize = 12,
                Padding = new Thickness(4, 3, 4, 3),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            if (!double.IsNaN(width)) tb.Width = width;
            return tb;
        }

        internal static ComboBox Combo(IEnumerable<string> items, string selected, double width = double.NaN)
        {
            ComboBox cb = new ComboBox
            {
                FontFamily = UiFont,
                FontSize = 12,
                Padding = new Thickness(4, 3, 4, 3)
            };
            if (!double.IsNaN(width)) cb.Width = width;

            if (items != null)
                foreach (string item in items) cb.Items.Add(item);

            if (selected != null)
            {
                int index = cb.Items.IndexOf(selected);
                if (index >= 0) cb.SelectedIndex = index;
                else if (cb.Items.Count > 0) cb.SelectedIndex = 0;
            }
            else if (cb.Items.Count > 0)
            {
                cb.SelectedIndex = 0;
            }

            return cb;
        }

        internal static CheckBox Check(string text, bool isChecked)
        {
            return new CheckBox
            {
                Content = text,
                IsChecked = isChecked,
                FontFamily = UiFont,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 12, 3)
            };
        }

        internal static RadioButton Radio(string text, string group, bool isChecked)
        {
            return new RadioButton
            {
                Content = text,
                GroupName = group,
                IsChecked = isChecked,
                FontFamily = UiFont,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 12, 3)
            };
        }

        internal static Button Btn(string text, double width = 90, bool isDefault = false)
        {
            return new Button
            {
                Content = text,
                Width = width,
                Height = 26,
                FontFamily = UiFont,
                FontSize = 12,
                Margin = new Thickness(6, 0, 0, 0),
                IsDefault = isDefault
            };
        }

        internal static Button SmallBtn(string text, double width = 26)
        {
            return new Button
            {
                Content = text,
                Width = width,
                Height = 22,
                FontFamily = UiFont,
                FontSize = 11,
                Margin = new Thickness(4, 0, 0, 0)
            };
        }

        /// <summary>Kotak warna yang bisa diklik.</summary>
        internal static Border Swatch(Color color, double width = 34, double height = 20)
        {
            return new Border
            {
                Width = width,
                Height = height,
                Background = new SolidColorBrush(color),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x95)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        internal static void SetSwatchColor(Border swatch, Color color)
        {
            if (swatch != null) swatch.Background = new SolidColorBrush(color);
        }

        internal static Grid GridWith(params GridLength[] columns)
        {
            Grid grid = new Grid();
            foreach (GridLength length in columns)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = length });
            return grid;
        }

        internal static T Place<T>(Grid grid, T element, int row, int column, int columnSpan = 1)
            where T : FrameworkElement
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            if (columnSpan > 1) Grid.SetColumnSpan(element, columnSpan);
            grid.Children.Add(element);
            return element;
        }

        internal static StackPanel Row(params UIElement[] children)
        {
            StackPanel panel = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (UIElement child in children) panel.Children.Add(child);
            return panel;
        }

        internal static bool TryParseInt(string text, out int value)
        {
            return int.TryParse((text ?? string.Empty).Trim(), out value);
        }
    }
}
