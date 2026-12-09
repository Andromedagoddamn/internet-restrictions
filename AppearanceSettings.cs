using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

public sealed class AppearanceSettings
{
    private sealed class Setting
    {
        public readonly string Key;
        public readonly string Label;
        public readonly int DefaultValue;
        public readonly string[] Brushes;

        public Setting(string key, string label, int defaultValue, params string[] brushes)
        {
            Key = key;
            Label = label;
            DefaultValue = defaultValue;
            Brushes = brushes;
        }
    }

    private static readonly Setting[] Settings =
    {
        new Setting("window", "Window background", 0, "WindowTint"),
        new Setting("table", "Table background", 100, "TableSurface"),
        new Setting("search", "Search background", 0, "SearchSurface"),
        new Setting("header", "Table header", 50, "HeaderSurface"),
        new Setting("rows", "Rows", 80, "RowSurface"),
        new Setting("selection", "Selected / hovered row", 70, "SelectedRowSurface", "HoverRowSurface"),
        new Setting("buttons", "Button backgrounds", 100, "ButtonSurface", "PrimaryButtonSurface"),
        new Setting("badges", "Status badges", 50, "AllowedSurface", "BlockedSurface"),
        new Setting("scrollbar", "Scrollbar", 50, "ScrollTrackSurface", "ScrollThumbSurface"),
        new Setting("borders", "Borders", 10, "ButtonBorder", "PrimaryButtonBorder", "TableBorder", "SearchBorder",
            "HeaderBorder", "RowBorder", "FocusBorder", "HoverBorder"),
        new Setting("text", "Text and icons", 0, "TextPrimary", "TextSecondary", "TextFooter", "TextPlaceholder",
            "TextPrimaryButton", "TextAllowed", "TextBlocked", "IconBrush"),
        new Setting("disabled", "Disabled buttons", 15)
    };

    private readonly Window mainWindow;
    private readonly string markupPath;
    private readonly string settingsPath;
    private readonly Dictionary<string, int> values;
    private Window dialog;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

    private AppearanceSettings(Window mainWindow, string markupPath, string settingsPath)
    {
        this.mainWindow = mainWindow;
        this.markupPath = markupPath;
        this.settingsPath = settingsPath;
        values = DefaultValues();

        ApplyAll();

    }

    public static void Attach(Window mainWindow, string markupPath)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InternetRestrictions");
        new AppearanceSettings(mainWindow, markupPath, Path.Combine(folder, "appearance.txt"));
    }

    private static Dictionary<string, int> DefaultValues()
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in Settings)
            result[setting.Key] = setting.DefaultValue;
        return result;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(settingsPath)) return;
            foreach (string line in File.ReadAllLines(settingsPath, Encoding.UTF8))
            {
                int separator = line.IndexOf('=');
                if (separator <= 0) continue;
                string key = line.Substring(0, separator).Trim();
                int percent;
                if (values.ContainsKey(key) && Int32.TryParse(line.Substring(separator + 1).Trim(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out percent) && percent >= 0 && percent <= 100)
                    values[key] = percent;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void ApplyAll()
    {
        foreach (var setting in Settings)
            Apply(setting);
    }

    private void Apply(Setting setting)
    {
        double opacity = (100 - values[setting.Key]) / 100.0;
        if (setting.Key == "disabled")
        {
            mainWindow.Resources["DisabledButtonOpacity"] = opacity;
            return;
        }

        foreach (string key in setting.Brushes)
        {
            var previous = (SolidColorBrush)mainWindow.Resources[key];
            var brush = previous.Clone();
            brush.Opacity = opacity;
            mainWindow.Resources[key] = brush;
        }
        if (setting.Key == "buttons")
        {
            var text = ((SolidColorBrush)mainWindow.Resources["TextPrimaryButton"]).Clone();
            text.Color = values["buttons"] > 50 ? Colors.White : Color.FromRgb(16, 16, 16);
            mainWindow.Resources["TextPrimaryButton"] = text;
        }
    }

    private void ShowDialog()
    {
        if (dialog != null) return;

        Stream markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppearanceWindow.xaml");
        if (markup == null && !String.IsNullOrEmpty(markupPath))
            markup = File.OpenRead(markupPath);
        if (markup == null)
            throw new InvalidOperationException("AppearanceWindow.xaml was not found.");

        using (markup)
            dialog = (Window)XamlReader.Load(markup);
        dialog.Owner = mainWindow;
        dialog.Icon = mainWindow.Icon;
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Width > 0 && workArea.Height > 0)
        {
            double availableWidth = Math.Max(1, workArea.Width - 16);
            double availableHeight = Math.Max(1, workArea.Height - 16);
            dialog.MinWidth = Math.Min(dialog.MinWidth, availableWidth);
            dialog.MinHeight = Math.Min(dialog.MinHeight, availableHeight);
            dialog.Width = Math.Min(dialog.Width, availableWidth);
            dialog.Height = Math.Min(dialog.Height, availableHeight);
        }
        dialog.SourceInitialized += delegate { SetDarkCaption(dialog); };

        var originalValues = new Dictionary<string, int>(values, StringComparer.OrdinalIgnoreCase);
        var sliders = new Dictionary<string, Slider>(StringComparer.OrdinalIgnoreCase);
        var list = (StackPanel)dialog.FindName("SettingsList");
        var feedback = (TextBlock)dialog.FindName("FeedbackText");
        bool saved = false;

        foreach (var definition in Settings)
        {
            Setting setting = definition;
            var row = new Grid { Height = 42 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });

            var label = new TextBlock { Text = setting.Label, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
            var slider = new Slider { Style = (Style)dialog.FindResource("SettingSlider"), Value = values[setting.Key] };
            slider.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, setting.Label + " transparency");
            var percent = new TextBlock { Text = values[setting.Key] + "%", VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right, Foreground = Brushes.White };
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(percent, 2);
            row.Children.Add(label);
            row.Children.Add(slider);
            row.Children.Add(percent);
            list.Children.Add(row);
            sliders[setting.Key] = slider;
            dialog.RegisterName("Setting_" + setting.Key, slider);

            slider.ValueChanged += delegate
            {
                int value = (int)Math.Round(slider.Value);
                values[setting.Key] = value;
                percent.Text = value + "%";
                feedback.Text = "";
                Apply(setting);
            };
        }

        ((Button)dialog.FindName("ResetButton")).Click += delegate
        {
            foreach (var setting in Settings)
                sliders[setting.Key].Value = setting.DefaultValue;
            feedback.Text = "Default values restored.";
        };
        ((Button)dialog.FindName("CopyButton")).Click += delegate
        {
            try
            {
                Clipboard.SetText(Export());
                feedback.Text = "Copied to clipboard.";
            }
            catch (Exception ex) { feedback.Text = "Could not copy settings: " + ex.Message; }
        };
        ((Button)dialog.FindName("SaveButton")).Click += delegate
        {
            try
            {
                Save();
                saved = true;
                dialog.Close();
            }
            catch (Exception ex) { feedback.Text = "Could not save settings: " + ex.Message; }
        };
        ((Button)dialog.FindName("CancelButton")).Click += delegate { dialog.Close(); };
        dialog.Closed += delegate
        {
            if (!saved)
            {
                foreach (var setting in Settings)
                    values[setting.Key] = originalValues[setting.Key];
                ApplyAll();
            }
        };

        try { dialog.ShowDialog(); }
        finally { dialog = null; }
    }

    private string Export()
    {
        var output = new StringBuilder("Internet Restrictions transparency settings");
        foreach (var setting in Settings)
            output.AppendLine().Append(setting.Label).Append(": ").Append(values[setting.Key]).Append('%');
        return output.ToString();
    }

    private void Save()
    {
        string folder = Path.GetDirectoryName(settingsPath);
        Directory.CreateDirectory(folder);
        string temporaryPath = Path.Combine(folder, ".appearance-" + Guid.NewGuid().ToString("N") + ".tmp");
        var data = new StringBuilder();
        foreach (var setting in Settings)
            data.Append(setting.Key).Append('=').Append(values[setting.Key].ToString(CultureInfo.InvariantCulture)).AppendLine();

        try
        {
            File.WriteAllText(temporaryPath, data.ToString(), new UTF8Encoding(false));
            if (File.Exists(settingsPath))
                File.Replace(temporaryPath, settingsPath, null);
            else
                File.Move(temporaryPath, settingsPath);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static void SetDarkCaption(Window window)
    {
        try
        {
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            int enabled = 1;
            if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
            int black = 0;
            DwmSetWindowAttribute(handle, 35, ref black, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
}
