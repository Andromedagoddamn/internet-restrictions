Add-Type -AssemblyName PresentationFramework

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    [System.Windows.MessageBox]::Show('Please run the program as Administrator.','Administrator Privileges Required','OK','Warning') | Out-Null
    return
}

if (-not ('InternetRestrictionsApp' -as [type])) {
    $framework = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
    $sources = 'InternetRestrictions.cs', 'SmoothScroll.cs', 'AppearanceSettings.cs', 'RefreshAnimation.cs' |
        ForEach-Object { Join-Path $PSScriptRoot $_ }
    Add-Type -Path $sources -ReferencedAssemblies @(
        'System.dll',
        'System.Core.dll',
        'System.Xml.dll',
        'Microsoft.CSharp.dll',
        (Join-Path $framework 'WPF\PresentationFramework.dll'),
        (Join-Path $framework 'WPF\PresentationCore.dll'),
        (Join-Path $framework 'WPF\WindowsBase.dll'),
        (Join-Path $framework 'System.Xaml.dll')
    ) -ErrorAction Stop
}
[InternetRestrictionsApp]::RunFromSource($PSScriptRoot)
