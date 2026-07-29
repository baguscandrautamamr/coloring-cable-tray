using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CableTrayColoring.Configuration;

namespace CableTrayColoring.UI
{
    /// <summary>
    /// Pilih nilai driver untuk Tag Selection / Paint Run. Combo editable supaya
    /// bisa pilih preset atau ketik nilai baru.
    /// </summary>
    internal sealed class ValuePromptWindow : Window
    {
        private readonly ComboBox _combo;

        internal string Value { get; private set; }
        internal bool Confirmed { get; private set; }
        internal bool IncludeConnectedRun { get; private set; }

        private readonly CheckBox _runCheck;

        internal ValuePromptWindow(
            string title,
            string prompt,
            ColoringConfig config,
            IEnumerable<string> usedValues,
            string initialValue,
            bool showRunOption)
        {
            Title = title;
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.White;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            StackPanel root = new StackPanel { Margin = new Thickness(16) };

            TextBlock promptBlock = UiHelpers.Label(prompt);
            promptBlock.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(promptBlock);

            List<string> values = new List<string>();
            if (config != null)
                foreach (PresetSpec preset in config.Presets)
                    if (!string.IsNullOrWhiteSpace(preset.Value) &&
                        !values.Contains(preset.Value, StringComparer.OrdinalIgnoreCase))
                        values.Add(preset.Value);

            if (usedValues != null)
                foreach (string v in usedValues)
                    if (!string.IsNullOrWhiteSpace(v) && !values.Contains(v, StringComparer.OrdinalIgnoreCase))
                        values.Add(v);

            root.Children.Add(UiHelpers.Label("Nilai " + (config != null ? config.DriverParameter : "driver") + ":", true));

            _combo = UiHelpers.Combo(values, null);
            _combo.IsEditable = true;
            _combo.Margin = new Thickness(0, 4, 0, 0);
            _combo.Text = string.IsNullOrWhiteSpace(initialValue)
                ? (values.Count > 0 ? values[0] : string.Empty)
                : initialValue;
            root.Children.Add(_combo);

            root.Children.Add(UiHelpers.Muted("Preset dari config muncul di dropdown; nilai bebas boleh diketik langsung."));

            if (showRunOption)
            {
                _runCheck = UiHelpers.Check("Ikutkan seluruh run yang tersambung (fitting ikut)", true);
                _runCheck.Margin = new Thickness(0, 12, 0, 0);
                root.Children.Add(_runCheck);
            }

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };

            Button ok = UiHelpers.Btn("OK", 90, true);
            ok.Click += delegate
            {
                Value = (_combo.Text ?? string.Empty).Trim();
                IncludeConnectedRun = _runCheck == null || _runCheck.IsChecked == true;
                Confirmed = !string.IsNullOrWhiteSpace(Value);
                if (!Confirmed)
                {
                    MessageBox.Show(this, "Nilai belum diisi.", "Cable Tray Coloring",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                Close();
            };
            buttons.Children.Add(ok);

            Button cancel = UiHelpers.Btn("Cancel", 90);
            cancel.IsCancel = true;
            cancel.Click += delegate { Confirmed = false; Close(); };
            buttons.Children.Add(cancel);

            root.Children.Add(buttons);
            Content = root;

            Loaded += delegate { _combo.Focus(); };
        }

        internal static ValuePromptWindow Ask(
            IntPtr owner,
            string title,
            string prompt,
            ColoringConfig config,
            IEnumerable<string> usedValues,
            string initialValue,
            bool showRunOption)
        {
            ValuePromptWindow window = new ValuePromptWindow(
                title, prompt, config, usedValues, initialValue, showRunOption);
            UiHelpers.ShowModal(window, owner);
            return window;
        }
    }
}
