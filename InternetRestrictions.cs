using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

public sealed class AppRow
{
    public string Name { get; set; }
    public string PID { get; set; }
    public string Path { get; set; }
    public bool Blocked { get; set; }
}

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var application = new Application();
        var mainWindow = new MainWindow();
        application.Run(mainWindow.Window);
    }

    private sealed class MainWindow
    {
        private readonly DataGrid grid;
        private readonly TextBox search;
        private readonly TextBlock placeholder;
        private readonly TextBlock status;
        private readonly Button allow;
        private readonly Button block;
        private ICollectionView itemsView;

        [StructLayout(LayoutKind.Sequential)]
        private struct Margins
        {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr handle, ref Margins margins);

        public Window Window { get; private set; }

        public MainWindow()
        {
            using (var markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
                Window = (Window)XamlReader.Load(markup);

            grid = (DataGrid)Window.FindName("ApplicationsGrid");
            SmoothScroll.Attach(grid);
            grid.SizeChanged += delegate
            {
                grid.Clip = new RectangleGeometry(new Rect(0, 0, grid.ActualWidth, grid.ActualHeight), 13, 13);
            };
            search = (TextBox)Window.FindName("SearchBox");
            placeholder = (TextBlock)Window.FindName("SearchPlaceholder");
            status = (TextBlock)Window.FindName("StatusText");
            allow = (Button)Window.FindName("AllowButton");
            block = (Button)Window.FindName("BlockButton");
            var refresh = (Button)Window.FindName("RefreshButton");
            RefreshAnimation.Attach(Window);

            Window.SourceInitialized += (sender, e) => ConfigureBackdrop();
            Window.Loaded += (sender, e) => RefreshApps();
            refresh.Click += (sender, e) => RefreshApps();
            allow.Click += (sender, e) => ChangeSelected(false);
            block.Click += (sender, e) => ChangeSelected(true);
            search.TextChanged += (sender, e) => ApplySearch();
            grid.SelectionChanged += (sender, e) => UpdateActions();
            UpdateActions();
            AppearanceSettings.Attach(Window, null);
        }

        private void ConfigureBackdrop()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(Window).Handle;
                int enabled = 1;
                if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
                    DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
                int captionColor = 0x00000000;
                DwmSetWindowAttribute(handle, 35, ref captionColor, sizeof(int));

                if (SystemParameters.HighContrast || !TransparencyEnabled())
                    return;

                var source = HwndSource.FromHwnd(handle);
                if (source == null || source.CompositionTarget == null)
                    return;

                int acrylic = 3;
                if (DwmSetWindowAttribute(handle, 38, ref acrylic, sizeof(int)) != 0)
                    return;

                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                if (DwmExtendFrameIntoClientArea(handle, ref margins) != 0)
                {
                    int noBackdrop = 1;
                    DwmSetWindowAttribute(handle, 38, ref noBackdrop, sizeof(int));
                    return;
                }

                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                Window.Background = Brushes.Transparent;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        private static bool TransparencyEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                object value = key == null ? null : key.GetValue("EnableTransparency");
                return !(value is int) || (int)value != 0;
            }
        }

        private bool RefreshApps()
        {
            var selected = grid.SelectedItem as AppRow;
            string selectedPath = selected == null ? null : selected.Path;

            try
            {
                status.Text = "Loading applications...";
                Window.Cursor = System.Windows.Input.Cursors.Wait;
                var blocked = FirewallRules.GetBlockedPaths();
                var uniqueRows = AppCatalog.GetRows(blocked);
                itemsView = CollectionViewSource.GetDefaultView(uniqueRows);
                itemsView.Filter = MatchesSearch;
                grid.ItemsSource = itemsView;

                if (selectedPath != null)
                    grid.SelectedItem = uniqueRows.FirstOrDefault(row => String.Equals(row.Path, selectedPath, StringComparison.OrdinalIgnoreCase));
                if (grid.SelectedItem == null && grid.Items.Count > 0)
                    grid.SelectedIndex = 0;

                UpdateStatus();
                UpdateActions();
                return true;
            }
            catch (Exception ex)
            {
                status.Text = "Could not load applications";
                ShowError(ex);
                return false;
            }
            finally { Window.Cursor = null; }
        }

        private bool MatchesSearch(object item)
        {
            var row = item as AppRow;
            if (row == null) return false;
            string query = search.Text.Trim();
            return query.Length == 0
                || row.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || row.Path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || row.PID.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ApplySearch()
        {
            placeholder.Visibility = String.IsNullOrEmpty(search.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (itemsView == null) return;

            itemsView.Refresh();
            if (grid.SelectedItem == null && grid.Items.Count > 0)
                grid.SelectedIndex = 0;
            UpdateStatus();
            UpdateActions();
        }

        private void UpdateStatus()
        {
            status.Text = grid.Items.Count == 0 && !String.IsNullOrWhiteSpace(search.Text)
                ? "No applications match your search"
                : "Applications found: " + grid.Items.Count;
        }

        private void UpdateActions()
        {
            var selected = grid.SelectedItem as AppRow;
            bool hasSelection = selected != null;
            allow.IsEnabled = hasSelection;
            block.IsEnabled = hasSelection;
            bool showAllowAsPrimary = hasSelection && selected.Blocked;
            allow.Style = (Style)Window.FindResource(showAllowAsPrimary ? "PrimaryButton" : "ButtonBase");
            block.Style = (Style)Window.FindResource(showAllowAsPrimary ? "ButtonBase" : "PrimaryButton");
        }

        private void ChangeSelected(bool shouldBlock)
        {
            var row = grid.SelectedItem as AppRow;
            if (row == null) return;

            try
            {
                FirewallRules.SetBlocked(row.Path, shouldBlock);
                if (RefreshApps())
                    status.Text = shouldBlock ? "Internet access blocked" : "Internet access allowed";
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private static void ShowError(Exception ex)
        {
            MessageBox.Show(ex.Message, "Internet Restrictions", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

}

internal static class AppCatalog
{
    public static List<AppRow> GetRows(HashSet<string> blockedPaths)
    {
        var running = new List<AppRow>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                running.Add(new AppRow
                {
                    Name = process.ProcessName,
                    PID = process.Id.ToString(),
                    Path = process.MainModule.FileName
                });
            }
            catch { }
            finally { process.Dispose(); }
        }
        return BuildRows(running, blockedPaths);
    }

    internal static List<AppRow> BuildRows(IEnumerable<AppRow> running, HashSet<string> blockedPaths)
    {
        var rows = new List<AppRow>();
        var runningPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in running)
        {
            row.Blocked = blockedPaths.Contains(row.Path);
            rows.Add(row);
            runningPaths.Add(row.Path);
        }

        foreach (string path in blockedPaths)
        {
            if (!runningPaths.Contains(path))
                rows.Add(new AppRow { Name = Path.GetFileNameWithoutExtension(path), PID = "", Path = path, Blocked = true });
        }

        return rows
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .GroupBy(row => row.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }
}

internal static class FirewallRules
{
    private const string Prefix = "InternetRestrictions - ";

    public static HashSet<string> GetBlockedPaths()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
        foreach (dynamic rule in policy.Rules)
        {
            string name = rule.Name as string;
            string path = rule.ApplicationName as string;
            if (name != null && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && !String.IsNullOrWhiteSpace(path) && (int)rule.Action == 0)
                result.Add(path);
        }
        return result;
    }

    public static void SetBlocked(string path, bool block)
    {
        dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
        string baseName = RuleName(path);
        TryRemove(policy, baseName);
        TryRemove(policy, baseName + " (Inbound)");
        string legacy = Prefix + Path.GetFileNameWithoutExtension(path);
        TryRemove(policy, legacy);
        TryRemove(policy, legacy + " (Inbound)");
        if (!block) return;
        AddRule(policy, baseName, path, 2);
        AddRule(policy, baseName + " (Inbound)", path, 1);
    }

    private static void AddRule(dynamic policy, string name, string path, int direction)
    {
        dynamic rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule"));
        rule.Name = name;
        rule.Description = "Created by Internet Restrictions";
        rule.ApplicationName = path;
        rule.Protocol = 256;
        rule.Direction = direction;
        rule.Enabled = true;
        rule.Profiles = 0x7FFFFFFF;
        rule.Action = 0;
        policy.Rules.Add(rule);
    }

    private static void TryRemove(dynamic policy, string name)
    {
        try { policy.Rules.Remove(name); } catch { }
    }

    private static string RuleName(string path)
    {
        using (var sha = SHA256.Create())
        {
            var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant()))).Replace("-", "").Substring(0, 12);
            return Prefix + Path.GetFileNameWithoutExtension(path) + " - " + hash;
        }
    }
}
