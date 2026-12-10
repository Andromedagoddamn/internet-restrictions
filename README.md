# Internet Restrictions

A lightweight Windows utility that lets you block or restore network access for any running application with a single click, using the built-in Windows Firewall.

On Windows 11 22H2 or later, the window uses the system's acrylic backdrop when transparency effects are enabled. Other configurations use a solid dark background.

**[Download for Windows](https://github.com/Andromedagoddamn/internet-restrictions/releases/latest/download/InternetRestrictions.exe)**

![Main window showing the application list and access control buttons](docs/screenshots/applications.png)

## How to Use

1. Run **InternetRestrictions.exe** (or the latest build from `builds/`) and approve the administrator elevation prompt.
2. Select an application by its process name and executable path. Use the search field to find a process by name, path, or PID. If you just launched it, click the **Refresh applications** button beside the search field.
3. Click **Block Internet**. The last column shows whether the application has a block rule created by Internet Restrictions.
4. To restore access, select the same application and click **Allow Internet**.

Rules apply to both inbound and outbound traffic (including local network) and persist after closing the window. Blocking is tied to the `.exe` file path and applies to all instances of the application. If an app updates and its executable path changes, create a new rule for the updated file.

Saved blocked applications remain in the list even when they are not running; their PID is blank. The status reflects rules created by Internet Restrictions. Other firewall rules may also affect an application's network access.

<details>
<summary>View window after blocking an app</summary>

![The mspaint application with the Blocked status](docs/screenshots/blocked.png)

Both screenshots show the interface with a sample list of processes.

</details>

## Running the PowerShell Version

Keep both XAML files and all four C# files alongside the script. The script runs the same application code as the executable. Open Windows PowerShell as Administrator in the project directory and run:

```powershell
powershell -ExecutionPolicy Bypass -File .\InternetRestrictions.ps1
```

## Building from Source

The command selects the next build number automatically.

```powershell
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force builds | Out-Null
$buildNumbers = @(Get-ChildItem builds -Filter 'InternetRestrictions*.exe' | ForEach-Object {
  if ($_.BaseName -match '^InternetRestrictions(\d+)$') { [int]$Matches[1] }
})
$buildNumber = if ($buildNumbers.Count) { ($buildNumbers | Measure-Object -Maximum).Maximum + 1 } else { 1 }
if (Test-Path "builds\InternetRestrictions$buildNumber.exe") { throw "Build already exists" }
& "$framework\csc.exe" /nologo /target:winexe /win32manifest:app.manifest `
  "/out:builds\InternetRestrictions$buildNumber.exe" /resource:MainWindow.xaml,MainWindow.xaml `
  /resource:AppearanceWindow.xaml,AppearanceWindow.xaml `
  "/reference:$framework\WPF\PresentationFramework.dll" `
  "/reference:$framework\WPF\PresentationCore.dll" `
  "/reference:$framework\WPF\WindowsBase.dll" `
  "/reference:$framework\System.Xaml.dll" InternetRestrictions.cs SmoothScroll.cs AppearanceSettings.cs RefreshAnimation.cs
```

## Measuring Performance

Use the benchmark script with a baseline executable and a new build. For example, use the [1.4.5 release](https://github.com/Andromedagoddamn/internet-restrictions/releases/tag/v1.4.5) as the baseline:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\Measure-Performance.ps1 -Baseline .\builds\InternetRestrictions36.exe -Candidate .\builds\InternetRestrictions41.exe -MeasureCim
```

Startup timings cover window creation through the first WPF render and through the first populated list. Each startup sample uses a fresh process. Warm timings separate a complete refresh from the time its initial call occupies the UI thread. The optional CIM comparison measures the former PowerShell firewall query. The script reads real process and rule data, checks that the two builds report the same blocked paths, and makes no firewall changes.
