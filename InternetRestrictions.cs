using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

public sealed class AppRow
{
    public string Name { get; set; }
    public string PID { get; set; }
    public string Path { get; set; }
    public bool Blocked { get; set; }
}

public static class InternetRestrictionsApp
{
    [STAThread]
    private static void Main()
    {
        var application = new Application();
        var mainWindow = new MainWindow(null);
        application.Run(mainWindow.Window);
    }

    public static void RunFromSource(string directory)
    {
        new MainWindow(directory).Window.ShowDialog();
    }

    private sealed class MainWindow
    {
        private readonly DataGrid grid;
        private readonly TextBox search;
        private readonly TextBlock placeholder;
        private readonly TextBlock status;
        private readonly Button allow;
        private readonly Button block;
        private readonly Button refresh;
        private readonly AppCatalog catalog = new AppCatalog();
        private Task<Tuple<List<AppRow>, HashSet<string>>> initialSnapshot;
        private List<AppRow> running;
        private ICollectionView itemsView;
        private string query = "";
        private bool busy;
        private bool closed;
        private bool writingRules;
        private bool closeAfterWrite;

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

        public MainWindow(string directory)
        {
            initialSnapshot = ReadSnapshotAsync();
            using (var markup = directory == null
                ? Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml")
                : File.OpenRead(Path.Combine(directory, "MainWindow.xaml")))
                Window = (Window)XamlReader.Load(markup);

            grid = (DataGrid)Window.FindName("ApplicationsGrid");
            SmoothScroll.Attach(grid);
            HoverTextScroll.Attach(grid);
            grid.SizeChanged += delegate
            {
                grid.Clip = new RectangleGeometry(new Rect(0, 0, grid.ActualWidth, grid.ActualHeight), 13, 13);
            };
            search = (TextBox)Window.FindName("SearchBox");
            placeholder = (TextBlock)Window.FindName("SearchPlaceholder");
            status = (TextBlock)Window.FindName("StatusText");
            allow = (Button)Window.FindName("AllowButton");
            block = (Button)Window.FindName("BlockButton");
            refresh = (Button)Window.FindName("RefreshButton");
            RefreshAnimation.Attach(Window);

            Window.SourceInitialized += (sender, e) => ConfigureBackdrop();
            Window.Loaded += async (sender, e) => await RefreshApps();
            Window.Closing += (sender, e) =>
            {
                if (!writingRules) return;
                e.Cancel = true;
                closeAfterWrite = true;
            };
            Window.Closed += (sender, e) => closed = true;
            refresh.Click += async (sender, e) => await RefreshApps();
            allow.Click += async (sender, e) => await ChangeSelected(false);
            block.Click += async (sender, e) => await ChangeSelected(true);
            search.TextChanged += (sender, e) => ApplySearch();
            grid.SelectionChanged += (sender, e) => UpdateActions();
            UpdateActions();
            AppearanceSettings.Attach(Window, directory == null ? null : Path.Combine(directory, "AppearanceWindow.xaml"));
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

        private Task<Tuple<List<AppRow>, HashSet<string>>> ReadSnapshotAsync()
        {
            return Task.Run(() => Tuple.Create(catalog.GetRunning(), FirewallRules.GetBlockedPaths()));
        }

        private async Task RefreshApps()
        {
            if (busy) return;
            StartOperation("Loading applications...");

            try
            {
                var pending = initialSnapshot ?? ReadSnapshotAsync();
                initialSnapshot = null;
                var snapshot = await pending;
                if (closed) return;
                running = snapshot.Item1;
                ReplaceRows(snapshot.Item2);
            }
            catch (Exception ex)
            {
                if (closed) return;
                status.Text = "Could not load applications";
                ShowError(ex);
            }
            finally { FinishOperation(); }
        }

        private void ReplaceRows(HashSet<string> blocked)
        {
            var selected = grid.SelectedItem as AppRow;
            var rows = AppCatalog.BuildRows(running, blocked);
            itemsView = CollectionViewSource.GetDefaultView(rows);
            itemsView.Filter = MatchesSearch;
            grid.ItemsSource = itemsView;

            if (selected != null)
                grid.SelectedItem = rows.FirstOrDefault(row => String.Equals(row.Path, selected.Path, StringComparison.OrdinalIgnoreCase));
            SelectFirstIfEmpty();
            UpdateStatus();
        }

        private bool MatchesSearch(object item)
        {
            var row = item as AppRow;
            if (row == null) return false;
            return query.Length == 0
                || row.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || row.Path.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || row.PID.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ApplySearch()
        {
            placeholder.Visibility = String.IsNullOrEmpty(search.Text) ? Visibility.Visible : Visibility.Collapsed;
            query = search.Text.Trim();
            if (itemsView == null) return;

            itemsView.Refresh();
            SelectFirstIfEmpty();
            if (!busy) UpdateStatus();
            UpdateActions();
        }

        private void SelectFirstIfEmpty()
        {
            if (grid.SelectedItem == null && grid.Items.Count > 0)
                grid.SelectedIndex = 0;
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
            allow.IsEnabled = !busy && selected != null;
            block.IsEnabled = allow.IsEnabled;
            refresh.IsEnabled = !busy;
            bool showAllowAsPrimary = selected != null && selected.Blocked;
            allow.Style = (Style)Window.FindResource(showAllowAsPrimary ? "PrimaryButton" : "ButtonBase");
            block.Style = (Style)Window.FindResource(showAllowAsPrimary ? "ButtonBase" : "PrimaryButton");
        }

        private async Task ChangeSelected(bool shouldBlock)
        {
            var row = grid.SelectedItem as AppRow;
            if (busy || row == null) return;
            writingRules = true;
            StartOperation(shouldBlock ? "Blocking internet access..." : "Allowing internet access...");

            try
            {
                var blocked = await Task.Run(() =>
                {
                    FirewallRules.SetBlocked(row.Path, shouldBlock);
                    return FirewallRules.GetBlockedPaths();
                });
                ReplaceRows(blocked);
                if (blocked.Contains(row.Path) == shouldBlock)
                    status.Text = shouldBlock ? "Internet access blocked" : "Internet access allowed";
                else
                    status.Text = "Could not update internet access";
            }
            catch (Exception ex)
            {
                if (closed) return;
                status.Text = "Could not update internet access";
                ShowError(ex);
            }
            finally
            {
                writingRules = false;
                FinishOperation();
                if (closeAfterWrite) Window.Close();
            }
        }

        private void StartOperation(string message)
        {
            busy = true;
            status.Text = message;
            UpdateActions();
        }

        private void FinishOperation()
        {
            busy = false;
            if (!closed) UpdateActions();
        }

        private static void ShowError(Exception ex)
        {
            MessageBox.Show(ex.Message, "Internet Restrictions", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

}

internal sealed class AppCatalog
{
    private const int QueryInformationAndReadMemory = 0x0410;
    private const int QueryLimitedInformation = 0x1000;
    private const int InsufficientBuffer = 122;
    private const int MaxPathCapacity = 32768;
    private const int ListModulesAll = 3;
    private Dictionary<int, CachedProcess> previous = new Dictionary<int, CachedProcess>();

    private sealed class CachedProcess
    {
        public readonly long CreationTime;
        public readonly AppRow Row;

        public CachedProcess(long creationTime, AppRow row)
        {
            CreationTime = creationTime;
            Row = row;
        }
    }

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumProcesses([Out] int[] ids, int bufferBytes, out int returnedBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int id);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit,
        out long kernel, out long user);

    [DllImport("psapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumProcessModulesEx(SafeProcessHandle process, out IntPtr module,
        int bufferBytes, out int returnedBytes, int filter);

    [DllImport("psapi.dll", CharSet = CharSet.Unicode)]
    private static extern int GetModuleFileNameEx(SafeProcessHandle process, IntPtr module, StringBuilder path, int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int length);

    public List<AppRow> GetRunning()
    {
        var ids = new int[512];
        int bytes;
        while (true)
        {
            int capacity = ids.Length * sizeof(int);
            if (!EnumProcesses(ids, capacity, out bytes))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (bytes < capacity) break;
            ids = new int[ids.Length * 2];
        }

        var rows = new List<AppRow>();
        var next = new Dictionary<int, CachedProcess>(previous.Count);
        var buffer = new StringBuilder(512);
        for (int i = 0; i < bytes / sizeof(int); i++)
        {
            int id = ids[i];
            if (id == 0) continue;

            bool canReadModules;
            using (var process = OpenForCatalog(id, out canReadModules))
            {
                if (process.IsInvalid) continue;

                long creation, exit, kernel, user;
                bool hasCreationTime = GetProcessTimes(process, out creation, out exit, out kernel, out user);
                CachedProcess cached;
                if (hasCreationTime && previous.TryGetValue(id, out cached) && cached.CreationTime == creation)
                {
                    next.Add(id, cached);
                    rows.Add(cached.Row);
                    continue;
                }

                // The module name retains the launch path when the executable is behind a junction.
                string modulePath = canReadModules ? ReadModulePath(process, buffer) : null;
                string path = modulePath ?? ReadImagePath(process, buffer);
                if (path == null) continue;
                var row = new AppRow { Name = Path.GetFileNameWithoutExtension(path), PID = id.ToString(), Path = path };
                rows.Add(row);
                if (hasCreationTime && modulePath != null)
                    next.Add(id, new CachedProcess(creation, row));
            }
        }
        previous = next;
        return rows;
    }

    private static SafeProcessHandle OpenForCatalog(int id, out bool canReadModules)
    {
        var process = OpenProcess(QueryInformationAndReadMemory, false, id);
        canReadModules = !process.IsInvalid;
        if (canReadModules) return process;
        process.Dispose();
        return OpenProcess(QueryLimitedInformation, false, id);
    }

    private static string ReadModulePath(SafeProcessHandle process, StringBuilder buffer)
    {
        IntPtr module;
        int bytes;
        // Only the first module is needed, even when Windows reports more modules.
        if (!EnumProcessModulesEx(process, out module, IntPtr.Size, out bytes, ListModulesAll) ||
            bytes < IntPtr.Size || module == IntPtr.Zero)
            return null;

        while (true)
        {
            int capacity = buffer.Capacity;
            int length = GetModuleFileNameEx(process, module, buffer, capacity);
            if (length == 0) return null;
            if (length < capacity - 1) return buffer.ToString();
            if (capacity >= MaxPathCapacity) return null;
            buffer.Capacity = Math.Min(MaxPathCapacity, capacity * 2);
        }
    }

    private static string ReadImagePath(SafeProcessHandle process, StringBuilder buffer)
    {
        while (true)
        {
            int length = buffer.Capacity;
            if (QueryFullProcessImageName(process, 0, buffer, ref length))
                return buffer.ToString();

            if (Marshal.GetLastWin32Error() != InsufficientBuffer || buffer.Capacity >= MaxPathCapacity)
                return null;
            buffer.Capacity = Math.Min(MaxPathCapacity, buffer.Capacity * 2);
        }
    }

    internal static List<AppRow> BuildRows(IEnumerable<AppRow> running, HashSet<string> blockedPaths)
    {
        var rows = new List<AppRow>();
        var runningPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in running)
        {
            rows.Add(new AppRow { Name = row.Name, PID = row.PID, Path = row.Path, Blocked = blockedPaths.Contains(row.Path) });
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
            if (name == null || !name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string path = rule.ApplicationName as string;
            if (!String.IsNullOrWhiteSpace(path) && (int)rule.Action == 0)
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
