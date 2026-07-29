using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CableTrayColoring
{
    /// <summary>
    /// Ikon ribbon digambar saat runtime, bukan di-embed sebagai PNG. Satu file
    /// DLL tanpa resource gambar lebih mudah di-deploy, dan warnanya bisa
    /// mengikuti warna preset dari config.
    /// </summary>
    internal static class IconFactory
    {
        /// <summary>
        /// Kotak berwarna dengan satu / dua huruf di tengahnya.
        /// Semua kegagalan dikembalikan sebagai null - tombol tanpa ikon tetap jalan.
        /// </summary>
        internal static ImageSource Create(string glyph, Color background, int size = 32)
        {
            try
            {
                DrawingVisual visual = new DrawingVisual();
                using (DrawingContext dc = visual.RenderOpen())
                {
                    double inset = size * 0.09;
                    Rect bounds = new Rect(inset, inset, size - 2 * inset, size - 2 * inset);

                    Color darker = Darken(background, 0.72);
                    dc.DrawRoundedRectangle(
                        new SolidColorBrush(background),
                        new Pen(new SolidColorBrush(darker), Math.Max(1.0, size / 24.0)),
                        bounds,
                        size * 0.16,
                        size * 0.16);

                    if (!string.IsNullOrEmpty(glyph))
                    {
                        FormattedText text = new FormattedText(
                            glyph,
                            CultureInfo.InvariantCulture,
                            FlowDirection.LeftToRight,
                            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                            size * (glyph.Length > 1 ? 0.42 : 0.58),
                            new SolidColorBrush(Contrast(background)),
                            96.0);

                        dc.DrawText(text, new Point(
                            bounds.Left + (bounds.Width - text.Width) / 2.0,
                            bounds.Top + (bounds.Height - text.Height) / 2.0));
                    }
                }

                RenderTargetBitmap bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception)
            {
                // Ikon bukan hal kritis; jangan sampai ribbon gagal dibuat karenanya.
                return null;
            }
        }

        internal static Color FromRgb(int[] rgb, Color fallback)
        {
            if (rgb == null || rgb.Length < 3) return fallback;
            return Color.FromRgb(Clamp(rgb[0]), Clamp(rgb[1]), Clamp(rgb[2]));
        }

        private static byte Clamp(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static Color Darken(Color c, double factor)
        {
            return Color.FromRgb(
                (byte)(c.R * factor),
                (byte)(c.G * factor),
                (byte)(c.B * factor));
        }

        /// <summary>Putih atau hitam, mana pun yang lebih terbaca di atas warna itu.</summary>
        private static Color Contrast(Color c)
        {
            double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
            return luminance > 0.6 ? Colors.Black : Colors.White;
        }
    }
}
