using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Jendela laporan teks monospace untuk Audit / Pre-flight / hasil Sync.
    /// TaskDialog Revit memotong teks panjang, jadi laporan panjang tampil di sini.
    /// Bisa diberi satu tombol aksi, mis. "Perbaiki sekarang".
    /// </summary>
    internal sealed class ReportWindow : Window
    {
        internal bool ActionRequested { get; private set; }

        internal ReportWindow(string title, string header, string body, string actionButtonText = null)
        {
            Title = title;
            Width = 760;
            Height = 620;
            MinWidth = 480;
            MinHeight = 320;
            Background = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            if (!string.IsNullOrWhiteSpace(header))
            {
                TextBlock headerBlock = UiHelpers.Label(header, true);
                headerBlock.FontSize = 13;
                headerBlock.Margin = new Thickness(0, 0, 0, 8);
                Grid.SetRow(headerBlock, 0);
                root.Children.Add(headerBlock);
            }

            TextBox text = new TextBox
            {
                Text = body ?? string.Empty,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = UiHelpers.MonoFont,
                FontSize = 12,
                Padding = new Thickness(8),
                BorderBrush = UiHelpers.LineBrush,
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFB))
            };
            Grid.SetRow(text, 1);
            root.Children.Add(text);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };

            Button copy = UiHelpers.Btn("Copy", 90);
            copy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(body ?? string.Empty);
                }
                catch (Exception)
                {
                    // Clipboard bisa dipegang proses lain; tidak perlu ganggu user.
                }
            };
            buttons.Children.Add(copy);

            if (!string.IsNullOrWhiteSpace(actionButtonText))
            {
                Button action = UiHelpers.Btn(actionButtonText, 160);
                action.Click += delegate
                {
                    ActionRequested = true;
                    Close();
                };
                buttons.Children.Add(action);
            }

            Button close = UiHelpers.Btn("Close", 90, true);
            close.IsCancel = true;
            close.Click += delegate { Close(); };
            buttons.Children.Add(close);

            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);

            Content = root;
        }

        /// <summary>Tampilkan laporan; true kalau user menekan tombol aksi.</summary>
        internal static bool Show(IntPtr owner, string title, string header, string body, string actionButtonText = null)
        {
            ReportWindow window = new ReportWindow(title, header, body, actionButtonText);
            UiHelpers.ShowModal(window, owner);
            return window.ActionRequested;
        }
    }
}
