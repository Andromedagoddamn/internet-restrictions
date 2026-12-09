Add-Type -AssemblyName PresentationFramework

if (-not ('InternetRestrictionsBackdrop' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class InternetRestrictionsBackdrop
{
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

    public static void SetDarkCaption(IntPtr handle)
    {
        int enabled = 1;
        if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
        int captionColor = 0x00000000;
        DwmSetWindowAttribute(handle, 35, ref captionColor, sizeof(int));
    }

    public static bool EnableAcrylic(IntPtr handle)
    {
        int acrylic = 3;
        if (DwmSetWindowAttribute(handle, 38, ref acrylic, sizeof(int)) != 0)
            return false;

        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        if (DwmExtendFrameIntoClientArea(handle, ref margins) == 0)
            return true;

        int noBackdrop = 1;
        DwmSetWindowAttribute(handle, 38, ref noBackdrop, sizeof(int));
        return false;
    }
}
'@
}

$rulePrefix = 'InternetRestrictions - '

function Assert-Admin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        [System.Windows.MessageBox]::Show('Please run the program as Administrator.','Administrator Privileges Required','OK','Warning') | Out-Null
        exit
    }
}

function Get-ExecutableProcesses {
    Get-Process | ForEach-Object {
        try {
            if ($_.Path) {
                [PSCustomObject]@{ Name = $_.ProcessName; PID = $_.Id; Path = $_.Path }
            }
        } catch {}
    } | Sort-Object Name, Path -Unique
}

function Get-BlockedPaths {
    $paths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    Get-NetFirewallRule -DisplayName "$rulePrefix*" -ErrorAction SilentlyContinue |
        Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue |
        ForEach-Object {
            if ($_.Program -and $_.Program -ne 'Any') {
                [void]$paths.Add($_.Program)
            }
        }
    return ,$paths
}

function Set-Blocked($path, $block) {
    $name = [IO.Path]::GetFileNameWithoutExtension($path)
    $display = "$rulePrefix$name"
    if ($block) {
        Get-NetFirewallRule -DisplayName $display -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
        New-NetFirewallRule -DisplayName $display -Direction Outbound -Program $path -Action Block -Profile Any -Protocol Any | Out-Null
        New-NetFirewallRule -DisplayName "$display (Inbound)" -Direction Inbound -Program $path -Action Block -Profile Any -Protocol Any | Out-Null
    } else {
        Get-NetFirewallRule -DisplayName "$display*" -ErrorAction SilentlyContinue | Remove-NetFirewallRule -ErrorAction SilentlyContinue
    }
}

Assert-Admin

$xamlPath = Join-Path $PSScriptRoot 'MainWindow.xaml'
$markup = [System.IO.File]::OpenRead($xamlPath)
try {
    $window = [Windows.Markup.XamlReader]::Load($markup)
} finally {
    $markup.Dispose()
}

$apps = $window.FindName('ApplicationsGrid')
$apps.Add_SizeChanged({
    $bounds = New-Object Windows.Rect 0, 0, $apps.ActualWidth, $apps.ActualHeight
    $apps.Clip = New-Object Windows.Media.RectangleGeometry $bounds, 13, 13
})
if (-not ('SmoothScroll' -as [type])) {
    $framework = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    Add-Type -Path (Join-Path $PSScriptRoot 'SmoothScroll.cs') -ReferencedAssemblies @(
        (Join-Path $framework 'WPF\PresentationFramework.dll'),
        (Join-Path $framework 'WPF\PresentationCore.dll'),
        (Join-Path $framework 'WPF\WindowsBase.dll'),
        (Join-Path $framework 'System.Xaml.dll')
    )
}
[SmoothScroll]::Attach($apps)
if (-not ('AppearanceSettings' -as [type])) {
    $framework = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    Add-Type -Path (Join-Path $PSScriptRoot 'AppearanceSettings.cs') -ReferencedAssemblies @(
        (Join-Path $framework 'WPF\PresentationFramework.dll'),
        (Join-Path $framework 'WPF\PresentationCore.dll'),
        (Join-Path $framework 'WPF\WindowsBase.dll'),
        (Join-Path $framework 'System.Xaml.dll'),
        (Join-Path $framework 'System.Xml.dll')
    )
}
$search = $window.FindName('SearchBox')
$placeholder = $window.FindName('SearchPlaceholder')
$refresh = $window.FindName('RefreshButton')
if (-not ('RefreshAnimation' -as [type])) {
    $framework = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    Add-Type -Path (Join-Path $PSScriptRoot 'RefreshAnimation.cs') -ReferencedAssemblies @(
        (Join-Path $framework 'WPF\PresentationFramework.dll'),
        (Join-Path $framework 'WPF\PresentationCore.dll'),
        (Join-Path $framework 'WPF\WindowsBase.dll'),
        (Join-Path $framework 'System.Xaml.dll')
    )
}
[RefreshAnimation]::Attach($window)
$block = $window.FindName('BlockButton')
$unblock = $window.FindName('AllowButton')
$status = $window.FindName('StatusText')
$script:itemsView = $null

function Set-WindowBackdrop {
    try {
        $handle = (New-Object Windows.Interop.WindowInteropHelper $window).Handle
        [InternetRestrictionsBackdrop]::SetDarkCaption($handle)

        $personalization = Get-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name EnableTransparency -ErrorAction SilentlyContinue
        if ([System.Windows.SystemParameters]::HighContrast -or ($null -ne $personalization -and $personalization.EnableTransparency -eq 0)) {
            return
        }

        $source = [Windows.Interop.HwndSource]::FromHwnd($handle)
        if ($null -ne $source -and $null -ne $source.CompositionTarget -and [InternetRestrictionsBackdrop]::EnableAcrylic($handle)) {
            $source.CompositionTarget.BackgroundColor = [Windows.Media.Colors]::Transparent
            $window.Background = [Windows.Media.Brushes]::Transparent
        }
    } catch {
        # The XAML background remains opaque when desktop effects are unavailable.
    }
}

function Update-Status {
    if ($apps.Items.Count -eq 0 -and -not [string]::IsNullOrWhiteSpace($search.Text)) {
        $status.Text = 'No applications match your search'
    } else {
        $status.Text = "Applications found: $($apps.Items.Count)"
    }
}

function Update-Actions {
    $selected = $apps.SelectedItem
    $hasSelection = $null -ne $selected
    $block.IsEnabled = $hasSelection
    $unblock.IsEnabled = $hasSelection
    if ($hasSelection -and $selected.Blocked) {
        $unblock.Style = $window.FindResource('PrimaryButton')
        $block.Style = $window.FindResource('ButtonBase')
    } else {
        $unblock.Style = $window.FindResource('ButtonBase')
        $block.Style = $window.FindResource('PrimaryButton')
    }
}

function Apply-Search {
    $placeholder.Visibility = if ([string]::IsNullOrEmpty($search.Text)) { 'Visible' } else { 'Collapsed' }
    if ($null -eq $script:itemsView) { return }

    $script:itemsView.Refresh()
    if ($null -eq $apps.SelectedItem -and $apps.Items.Count -gt 0) {
        $apps.SelectedIndex = 0
    }
    Update-Status
    Update-Actions
}

function Refresh-Apps {
    $selectedPath = if ($null -ne $apps.SelectedItem) { $apps.SelectedItem.Path } else { $null }

    try {
        $status.Text = 'Loading applications...'
        $window.Cursor = [Windows.Input.Cursors]::Wait
        $blockedPaths = Get-BlockedPaths
        $rows = New-Object 'System.Collections.Generic.List[object]'
        $runningPaths = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($app in @(Get-ExecutableProcesses)) {
            [void]$runningPaths.Add($app.Path)
            $app | Add-Member -NotePropertyName Blocked -NotePropertyValue ($blockedPaths.Contains($app.Path))
            $rows.Add($app)
        }

        foreach ($path in $blockedPaths) {
            if (-not $runningPaths.Contains($path)) {
                $rows.Add([PSCustomObject]@{ Name = [IO.Path]::GetFileNameWithoutExtension($path); PID = ''; Path = $path; Blocked = $true })
            }
        }
        $script:itemsView = [Windows.Data.CollectionViewSource]::GetDefaultView($rows)
        $script:itemsView.Filter = [Predicate[object]]{
            param($item)
            $query = $search.Text.Trim()
            return $query.Length -eq 0 -or
                $item.Name.IndexOf($query, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $item.Path.IndexOf($query, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $item.PID.ToString().IndexOf($query, [StringComparison]::OrdinalIgnoreCase) -ge 0
        }
        $apps.ItemsSource = $script:itemsView

        if ($null -ne $selectedPath) {
            foreach ($item in $apps.Items) {
                if ([string]::Equals($item.Path, $selectedPath, [StringComparison]::OrdinalIgnoreCase)) {
                    $apps.SelectedItem = $item
                    break
                }
            }
        }
        if ($null -eq $apps.SelectedItem -and $apps.Items.Count -gt 0) {
            $apps.SelectedIndex = 0
        }

        Update-Status
        Update-Actions
        return $true
    } catch {
        $status.Text = 'Could not load applications'
        [Windows.MessageBox]::Show($_.Exception.Message, 'Internet Restrictions', 'OK', 'Error') | Out-Null
        return $false
    } finally {
        $window.Cursor = $null
    }
}

function Change-Selected([bool]$shouldBlock) {
    if ($null -eq $apps.SelectedItem) { return }
    try {
        Set-Blocked $apps.SelectedItem.Path $shouldBlock
        if (Refresh-Apps) {
            $status.Text = if ($shouldBlock) { 'Internet access blocked' } else { 'Internet access allowed' }
        }
    } catch {
        [Windows.MessageBox]::Show($_.Exception.Message, 'Internet Restrictions', 'OK', 'Error') | Out-Null
    }
}

$window.Add_SourceInitialized({ Set-WindowBackdrop })
$window.Add_Loaded({ Refresh-Apps | Out-Null })
$refresh.Add_Click({ Refresh-Apps | Out-Null })
$block.Add_Click({ Change-Selected $true })
$unblock.Add_Click({ Change-Selected $false })
$search.Add_TextChanged({ Apply-Search })
$apps.Add_SelectionChanged({ Update-Actions })
Update-Actions
[AppearanceSettings]::Attach($window, (Join-Path $PSScriptRoot 'AppearanceWindow.xaml'))
$window.ShowDialog() | Out-Null
