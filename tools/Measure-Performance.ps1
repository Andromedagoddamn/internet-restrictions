# Run in an STA Windows PowerShell process. The probe only reads firewall rules.
param(
    [Parameter(Mandatory = $true)][string]$Baseline,
    [string]$Candidate,
    [ValidateRange(1, 200)][int]$Samples = 31,
    [ValidateRange(1, 30)][int]$StartupSamples = 7,
    [switch]$MeasureCim,
    [switch]$Probe
)

$ErrorActionPreference = 'Stop'

function Measure-Call([scriptblock]$Operation) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    & $Operation
    $timer.Elapsed.TotalMilliseconds
}

if ($Probe) {
    Add-Type -AssemblyName PresentationFramework
    $assembly = [Reflection.Assembly]::LoadFrom($Baseline)
    $main = $assembly.GetType('InternetRestrictionsApp+MainWindow')
    $optimized = $null -ne $main
    if (!$optimized) { $main = $assembly.GetType('Program+MainWindow', $true) }
    $refresh = $main.GetMethod('RefreshApps', [Reflection.BindingFlags]'Instance,NonPublic')
    $catalog = $assembly.GetType('AppCatalog', $true)
    $getRules = $assembly.GetType('FirewallRules', $true).GetMethod('GetBlockedPaths')

    if ($Candidate -eq 'components') {
        $blockedPaths = $getRules.Invoke($null, @())
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $digest = [Convert]::ToBase64String(
                $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes((@($blockedPaths | Sort-Object) -join "`n"))))
        } finally { $sha.Dispose() }
        $blockedPaths = $blockedPaths.PSObject.BaseObject
        if ($optimized) {
            $catalogInstance = [Activator]::CreateInstance($catalog, $true)
            $getRunning = $catalog.GetMethod('GetRunning')
            $buildRows = $catalog.GetMethod('BuildRows', [Reflection.BindingFlags]'Static,NonPublic')
            $catalogArguments = New-Object object[] 2
            $catalogArguments[1] = $blockedPaths
            $listApps = {
                $rows = $getRunning.Invoke($catalogInstance, @())
                $catalogArguments[0] = $rows.PSObject.BaseObject
                $null = $buildRows.Invoke($null, $catalogArguments)
            }
        } else {
            $getRows = $catalog.GetMethod('GetRows')
            $catalogArguments = New-Object object[] 1
            $catalogArguments[0] = $blockedPaths
            $listApps = { $null = $getRows.Invoke($null, $catalogArguments) }
        }
        & $listApps
        @{
            BlockedPathsDigest = $digest
            Firewall = @(1..$Samples | ForEach-Object { Measure-Call { $null = $getRules.Invoke($null, @()) } })
            Catalog = @(1..$Samples | ForEach-Object { Measure-Call $listApps })
        } | ConvertTo-Json -Compress
        return
    }

    $startup = [Diagnostics.Stopwatch]::StartNew()
    $application = New-Object Windows.Application
    $arguments = if ($optimized) { ,(New-Object object[] 1) } else { ,@() }
    $controller = [Activator]::CreateInstance($main, $arguments)
    $window = $controller.Window
    $window.ShowActivated = $false
    $grid = $window.FindName('ApplicationsGrid')
    $refreshButton = $window.FindName('RefreshButton')
    $firstPaint = @{ Milliseconds = $null }
    $window.Add_ContentRendered({ $firstPaint.Milliseconds = $startup.Elapsed.TotalMilliseconds })
    $window.Show()
    $idle = [Windows.Threading.DispatcherPriority]::ApplicationIdle
    $ready = $null
    while ($null -eq $firstPaint.Milliseconds -or $null -eq $ready) {
        $window.Dispatcher.Invoke([Action]{}, $idle)
        if ($null -eq $ready -and $refreshButton.IsEnabled -and $grid.Items.Count -gt 0) {
            $ready = $startup.Elapsed.TotalMilliseconds
        }
        if ($startup.Elapsed.TotalSeconds -gt 10) { throw 'The benchmark window did not finish loading.' }
    }

    $result = @{
        FirstPaint = $firstPaint.Milliseconds
        StartupReady = $ready
        Refresh = @()
        RefreshCaller = @()
        Search = @()
        Rows = $grid.Items.Count
    }

    if ($Candidate -eq 'warm') {
        $search = $window.FindName('SearchBox')
        $knownRow = $grid.Items | Where-Object PID | Select-Object -First 1
        $search.Text = ' ' + $knownRow.PID + ' '
        if (!$grid.Items.Contains($knownRow)) { throw 'Searching by PID lost the expected row.' }
        $search.Text = 'NO_MATCH_7CB60B5FC90B'
        if ($grid.Items.Count -ne 0) { throw 'The search should have no matches.' }
        $search.Clear()
        # Component probes run in separate processes to avoid moving the
        # firewall COM calls across apartments in this window's process.
        for ($i = 0; $i -lt $Samples; $i++) {
            $timer = New-Object Diagnostics.Stopwatch
            $call = @{}
            $window.Dispatcher.Invoke([Action]{
                $timer.Start()
                $call.Pending = $refresh.Invoke($controller, @())
                $call.Milliseconds = $timer.Elapsed.TotalMilliseconds
            }, [Windows.Threading.DispatcherPriority]::Normal)
            $pending = $call.Pending
            $result.RefreshCaller += $call.Milliseconds
            if ($optimized) {
                while (!$pending.IsCompleted) {
                    $window.Dispatcher.Invoke([Action]{}, $idle)
                    if ($timer.Elapsed.TotalSeconds -gt 10) { throw 'Refresh timed out.' }
                }
                $null = $pending.GetAwaiter().GetResult()
            } elseif (!$pending) {
                throw 'Refresh failed.'
            }
            $window.UpdateLayout()
            $result.Refresh += $timer.Elapsed.TotalMilliseconds
            $result.Search += Measure-Call {
                $search.Text = 'note'
                $window.UpdateLayout()
                $search.Clear()
                $window.UpdateLayout()
            }
        }
    }
    $window.Close()
    $result | ConvertTo-Json -Compress
    return
}

if (!$Candidate) { throw 'Pass paths for both the baseline and candidate builds.' }
$paths = @((Resolve-Path -LiteralPath $Baseline).Path, (Resolve-Path -LiteralPath $Candidate).Path)
$startupResults = @(@(), @())
$warmResults = @($null, $null)
$componentResults = @($null, $null)
$metrics = @('FirstPaint', 'StartupReady')
$windowsPowerShell = Join-Path $PSHOME 'powershell.exe'
for ($i = 0; $i -lt $StartupSamples; $i++) {
    $first = $i % 2
    foreach ($index in @($first, (1 - $first))) {
        $output = & $windowsPowerShell -NoProfile -STA -File $PSCommandPath -Probe -Baseline $paths[$index]
        if ($LASTEXITCODE -ne 0) { throw 'Startup probe failed.' }
        $startupResults[$index] += ($output | ConvertFrom-Json)
    }
}
foreach ($index in 0,1) {
    $output = & $windowsPowerShell -NoProfile -STA -File $PSCommandPath -Probe -Baseline $paths[$index] -Candidate warm -Samples $Samples
    if ($LASTEXITCODE -ne 0) { throw 'Refresh probe failed.' }
    $warmResults[$index] = $output | ConvertFrom-Json
    $output = & $windowsPowerShell -NoProfile -STA -File $PSCommandPath -Probe -Baseline $paths[$index] -Candidate components -Samples $Samples
    if ($LASTEXITCODE -ne 0) { throw 'Component probe failed.' }
    $componentResults[$index] = $output | ConvertFrom-Json
}
if ($componentResults[0].BlockedPathsDigest -cne $componentResults[1].BlockedPathsDigest) {
    throw 'The two builds read different blocked paths. Check for external firewall changes and retry.'
}

function Compare-Latency($Metric, $Before, $After) {
    $sortedBefore = @($Before | Sort-Object)
    $sortedAfter = @($After | Sort-Object)
    $middleBefore = ($sortedBefore.Count - 1) / 2
    $middleAfter = ($sortedAfter.Count - 1) / 2
    $medianBefore = ($sortedBefore[[Math]::Floor($middleBefore)] + $sortedBefore[[Math]::Ceiling($middleBefore)]) / 2
    $medianAfter = ($sortedAfter[[Math]::Floor($middleAfter)] + $sortedAfter[[Math]::Ceiling($middleAfter)]) / 2
    [PSCustomObject]@{
        Metric = $Metric
        'Baseline ms' = [Math]::Round($medianBefore, 3)
        'Candidate ms' = [Math]::Round($medianAfter, 3)
        'Speedup' = [Math]::Round($medianBefore / $medianAfter, 2)
        'Baseline p95 ms' = [Math]::Round($sortedBefore[[int][Math]::Ceiling($sortedBefore.Count * 0.95) - 1], 3)
        'Candidate p95 ms' = [Math]::Round($sortedAfter[[int][Math]::Ceiling($sortedAfter.Count * 0.95) - 1], 3)
    }
}

foreach ($metric in $metrics) {
    Compare-Latency $metric $startupResults[0].$metric $startupResults[1].$metric
}
foreach ($metric in 'Firewall', 'Catalog') {
    Compare-Latency $metric $componentResults[0].$metric $componentResults[1].$metric
}
foreach ($metric in 'Refresh', 'RefreshCaller', 'Search') {
    Compare-Latency $metric $warmResults[0].$metric $warmResults[1].$metric
}
if ($MeasureCim) {
    $cim = @(1..5 | ForEach-Object {
        Measure-Call {
            $null = Get-NetFirewallRule -DisplayName 'InternetRestrictions - *' |
                Get-NetFirewallApplicationFilter
        }
    })
    Compare-Latency 'PowerShellFirewall' $cim $componentResults[1].Firewall
}
