using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Pemilih warna sederhana: palet swatch + input RGB. Dibuat sendiri supaya
    /// project tidak perlu ikut menarik WinForms hanya untuk ColorDialog.
    /// </summary>
    internal sealed class ColorPickerWindow : Window
    {
        private static readonly string[] Palette =
        {
            "000000", "404040", "808080", "C0C0C0", "FFFFFF", "8B4513",
            "FF0000", "FF4500", "FF8C00", "FFC000", "FFFF00", "C0FF00",
            "00FF00", "00C000", "008000", "00FFC0", "00FFFF", "00C0FF",
            "0080FF", "0000FF", "0000A0", "4000C0", "8000FF", "C000FF",
            "FF00FF", "FF0080", "C00060", "804000", "A0522D", "556B2F",
            "2F4F4F", "1E90FF", "20B2AA", "9ACD32", "DAA520", "CD5C5C"
        };

        private readonly TextBox _rgbBox;
        private readonly Border _preview;

        internal Color SelectedColor { get; private set; }
        internal bool Confirmed { get; private set; }

        internal ColorPickerWindow(Color initial)
        {
            SelectedColor = initial;

            Title = "Pilih Warna";
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brushes.White;

            StackPanel root = new StackPanel { Margin = new Thickness(14) };

            UniformGrid grid = new UniformGrid { Columns = 6, Rows = 6, Width = 6 * 34 };
            foreach (string hex in Palette)
            {
                Color color = FromHex(hex);
                Border cell = new Border
                {
                    Width = 30,
                    Height = 24,
                    Margin = new Thickness(2),
                    Background = new SolidColorBrush(color),
                    BorderBrush = UiHelpers.LineBrush,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = hex
                };
                Color captured = color;
                cell.MouseLeftButtonUp += delegate { ApplyColor(captured); };
                grid.Children.Add(cell);
            }
            root.Children.Add(grid);

            StackPanel rgbRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 12, 0, 0)
            };
            rgbRow.Children.Add(UiHelpers.Label("RGB:"));
            _rgbBox = UiHelpers.Text(Format(initial), 110);
            _rgbBox.Margin = new Thickness(6, 0, 8, 0);
            _rgbBox.TextChanged += delegate { OnRgbTextChanged(); };
            rgbRow.Children.Add(_rgbBox);

            _preview = UiHelpers.Swatch(initial, 46, 22);
            rgbRow.Children.Add(_preview);
            root.Children.Add(rgbRow);

            root.Children.Add(UiHelpers.Muted("Format: R,G,B  (0-255)"));

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            Button ok = UiHelpers.Btn("OK", 80, true);
            ok.Click += delegate { Confirmed = true; Close(); };
            Button cancel = UiHelpers.Btn("Cancel", 80);
            cancel.IsCancel = true;
            cancel.Click += delegate { Confirmed = false; Close(); };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            root.Children.Add(buttons);

            Content = root;
        }

        private void ApplyColor(Color color)
        {
            SelectedColor = color;
            _rgbBox.Text = Format(color);
            UiHelpers.SetSwatchColor(_preview, color);
        }

        private void OnRgbTextChanged()
        {
            Color parsed;
            if (TryParse(_rgbBox.Text, out parsed))
            {
                SelectedColor = parsed;
                UiHelpers.SetSwatchColor(_preview, parsed);
            }
        }

        internal static string Format(Color c)
        {
            return c.R.ToString(CultureInfo.InvariantCulture) + "," +
                   c.G.ToString(CultureInfo.InvariantCulture) + "," +
                   c.B.ToString(CultureInfo.InvariantCulture);
        }

        internal static bool TryParse(string text, out Color color)
        {
            color = Colors.Black;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] parts = text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return false;

            int r, g, b;
            if (!int.TryParse(parts[0], out r)) return false;
            if (!int.TryParse(parts[1], out g)) return false;
            if (!int.TryParse(parts[2], out b)) return false;

            color = Color.FromRgb(Clamp(r), Clamp(g), Clamp(b));
            return true;
        }

        private static byte Clamp(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static Color FromHex(string hex)
        {
            return Color.FromRgb(
                byte.Parse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        /// <summary>Buka picker, kembalikan warna baru atau null kalau dibatalkan.</summary>
        internal static Color? Pick(Window owner, Color initial)
        {
            ColorPickerWindow window = new ColorPickerWindow(initial);
            if (owner != null) window.Owner = owner;
            window.ShowDialog();
            return window.Confirmed ? window.SelectedColor : (Color?)null;
        }
    }
}
