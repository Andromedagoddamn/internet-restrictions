Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName System.Windows.Forms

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

[xml]$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Title="Internet Restrictions" Height="560" Width="980" WindowStartupLocation="CenterScreen">
  <Grid Margin="12">
    <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
    <DockPanel Margin="0,0,0,10"><TextBlock Text="Running Applications" FontSize="20" FontWeight="SemiBold"/><Button Name="Refresh" Content="Refresh" Width="100" Height="28" DockPanel.Dock="Right"/></DockPanel>
    <DataGrid Name="Apps" Grid.Row="1" AutoGenerateColumns="False" IsReadOnly="True" SelectionMode="Single" CanUserAddRows="False">
      <DataGrid.Columns><DataGridTextColumn Header="Application" Binding="{Binding Name}" Width="180"/><DataGridTextColumn Header="PID" Binding="{Binding PID}" Width="80"/><DataGridTextColumn Header="Path" Binding="{Binding Path}" Width="*"/><DataGridCheckBoxColumn Header="Internet Blocked" Binding="{Binding Blocked}" Width="180"/></DataGrid.Columns>
    </DataGrid>
    <StackPanel Grid.Row="2" Orientation="Horizontal" Margin="0,10,0,0"><Button Name="Block" Content="Block Internet" Width="170" Height="32" Margin="0,0,8,0"/><Button Name="Unblock" Content="Allow Internet" Width="170" Height="32"/><TextBlock Name="Status" VerticalAlignment="Center" Margin="15,0,0,0" Foreground="Gray"/></StackPanel>
  </Grid>
</Window>
'@

$reader = New-Object System.Xml.XmlNodeReader $xaml
$window = [Windows.Markup.XamlReader]::Load($reader)
$apps = $window.FindName('Apps'); $refresh = $window.FindName('Refresh'); $block = $window.FindName('Block'); $unblock = $window.FindName('Unblock'); $status = $window.FindName('Status')

function Refresh-Apps {
    $blockedPaths = Get-BlockedPaths
    $rows = @(Get-ExecutableProcesses | ForEach-Object {
        $_ | Add-Member -NotePropertyName Blocked -NotePropertyValue ($blockedPaths.Contains($_.Path)) -PassThru
    })
    $apps.ItemsSource = @($rows)
    $status.Text = "Applications found: $($rows.Count)"
}

$refresh.Add_Click({ Refresh-Apps })
$block.Add_Click({ if ($apps.SelectedItem) { Set-Blocked $apps.SelectedItem.Path $true; Refresh-Apps; $status.Text = 'Internet access blocked' } })
$unblock.Add_Click({ if ($apps.SelectedItem) { Set-Blocked $apps.SelectedItem.Path $false; Refresh-Apps; $status.Text = 'Internet access allowed' } })
Refresh-Apps
$window.ShowDialog() | Out-Null
