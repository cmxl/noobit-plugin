<#
.SYNOPSIS
    UI Automation smoke test for the published app: start, list, minimum size, navigation, theme,
    persistence, placement restore (incl. maximized) and the crash-routing self-test.
.DESCRIPTION
    Run it against every build mode you ship (trimmed, AOT) - it catches the Release-only failures
    Debug runs never show. Needs an interactive desktop session. Deletes the app's per-user data folder.
.EXAMPLE
    pwsh -NoProfile -File tools/Test-AppSmoke.ps1 -Exe artifacts/win-x64/MyApp.exe -DataFolder MyCompany/MyApp
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $DataFolder
)
$ErrorActionPreference = 'Stop'
$exePath = (Resolve-Path $Exe).Path
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Smoke -Name Native -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
'@

$automation = [System.Windows.Automation.AutomationElement]
$scope = [System.Windows.Automation.TreeScope]
$root = Join-Path $env:LOCALAPPDATA $DataFolder
$failures = [System.Collections.Generic.List[string]]::new()
$launched = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$passed = $false

function Assert-That([bool] $Condition, [string] $Message) {
    if ($Condition) { "PASS $Message" } else { "FAIL $Message"; $failures.Add($Message) }
}

function Find-Element($Parent, [string] $Property, [string] $Value) {
    $prop = if ($Property -eq 'Id') { $automation::AutomationIdProperty } else { $automation::NameProperty }
    $condition = [System.Windows.Automation.PropertyCondition]::new($prop, $Value)
    $deadline = [DateTime]::UtcNow.AddSeconds(10)
    while ([DateTime]::UtcNow -lt $deadline) {
        $element = $Parent.FindFirst($scope::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 200
    }
    throw "UI element $Property=$Value not found"
}

function Open-App([string[]] $Arguments = @()) {
    $process = if ($Arguments) { Start-Process $exePath -ArgumentList $Arguments -PassThru } else { Start-Process $exePath -PassThru }
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while ($process.MainWindowHandle -eq 0 -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 200; $process.Refresh() }
    $launched.Add($process)
    if ($process.MainWindowHandle -eq 0) { throw "No main window (exit code: $($process.ExitCode))" }
    $process
}

function Get-WindowRect($Process) {
    $rect = [Smoke.Native+RECT]::new()
    [void][Smoke.Native]::GetWindowRect($Process.MainWindowHandle, [ref]$rect)
    [pscustomobject]@{ X = $rect.Left; Y = $rect.Top; Width = $rect.Right - $rect.Left; Height = $rect.Bottom - $rect.Top }
}

function Close-App($Process) {
    $window = $automation::FromHandle($Process.MainWindowHandle)
    $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    if (-not $Process.WaitForExit(15000)) { throw 'App did not exit after Close' }
    $Process.ExitCode
}

Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue

try {

    # Run 1: first start, list, minimum size, navigation, theme, close
    $app = Open-App
    $window = $automation::FromHandle($app.MainWindowHandle)
    $list = Find-Element $window 'Id' 'ItemsList'
    Start-Sleep -Seconds 2
    $realized = $list.FindAll($scope::Children, [System.Windows.Automation.Condition]::TrueCondition).Count
    Assert-That ($realized -gt 0) "list shows items ($realized realized; 0 = trimming/AOT ItemsSource failure)"
    Assert-That ($realized -lt 500) "list virtualizes (only $realized of 500 items realized)"

    [void][Smoke.Native]::SetWindowPos($app.MainWindowHandle, [IntPtr]::Zero, 0, 0, 100, 100, 0x6)
    Start-Sleep -Milliseconds 400
    $shrunk = Get-WindowRect $app
    Assert-That ($shrunk.Width -gt 100 -and $shrunk.Height -gt 100) "minimum size enforced ($($shrunk.Width)x$($shrunk.Height))"

    [void][Smoke.Native]::SetWindowPos($app.MainWindowHandle, [IntPtr]::Zero, 140, 120, 1300, 900, 0x4)
    Start-Sleep -Milliseconds 400
    $expected = Get-WindowRect $app

    (Find-Element $window 'Name' 'Settings').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $themeBox = Find-Element $window 'Id' 'ThemeBox'
    $themeBox.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    (Find-Element $automation::RootElement 'Name' 'Light').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 800
    Assert-That ((Close-App $app) -eq 0) 'run 1 exits cleanly'

    $settings = Get-Content (Join-Path $root 'settings.json') -Raw | ConvertFrom-Json
    Assert-That ($settings.Theme -eq 'Light') "theme persisted ($($settings.Theme))"
    $saved = $settings.MainWindow
    Assert-That ($saved.X -eq $expected.X -and $saved.Y -eq $expected.Y -and $saved.Width -eq $expected.Width -and $saved.Height -eq $expected.Height -and -not $saved.IsMaximized) "window rect persisted ($($saved.X),$($saved.Y) $($saved.Width)x$($saved.Height))"

    # Run 2: placement restored, then maximize and close
    $app = Open-App
    Start-Sleep -Seconds 1
    $restored = Get-WindowRect $app
    Assert-That ($restored.X -eq $expected.X -and $restored.Y -eq $expected.Y -and $restored.Width -eq $expected.Width -and $restored.Height -eq $expected.Height) "placement restored ($($restored.X),$($restored.Y) $($restored.Width)x$($restored.Height))"
    $windowPattern = $automation::FromHandle($app.MainWindowHandle).GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Maximized)
    Start-Sleep -Milliseconds 600
    [void](Close-App $app)

    # Run 3: starts maximized; close again while still maximized (must not overwrite the normal bounds)
    $app = Open-App
    Start-Sleep -Seconds 1
    $windowPattern = $automation::FromHandle($app.MainWindowHandle).GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    Assert-That ($windowPattern.Current.WindowVisualState -eq 'Maximized') 'maximized state restored'
    [void](Close-App $app)
    $saved = (Get-Content (Join-Path $root 'settings.json') -Raw | ConvertFrom-Json).MainWindow
    Assert-That ($saved.IsMaximized -and $saved.Width -eq $expected.Width -and $saved.Height -eq $expected.Height) "normal bounds kept while maximized ($($saved.Width)x$($saved.Height))"

    # Run 4: un-maximizing returns to the saved normal bounds
    $app = Open-App
    Start-Sleep -Seconds 1
    $windowPattern = $automation::FromHandle($app.MainWindowHandle).GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Normal)
    Start-Sleep -Milliseconds 600
    $normal = Get-WindowRect $app
    Assert-That ($normal.X -eq $expected.X -and $normal.Y -eq $expected.Y -and $normal.Width -eq $expected.Width -and $normal.Height -eq $expected.Height) 'restore after maximize returns to saved bounds'
    [void](Close-App $app)
    # Run 5: crash-routing self-test - an exception escaping async void must not kill the app
    $app = Open-App -Arguments '--selftest-crash'
    Start-Sleep -Seconds 3
    Assert-That (-not $app.HasExited) 'app survives an async void exception'
    $app | Stop-Process -Force

    $log = Get-ChildItem (Join-Path $root 'logs') -Filter '*.log' | Get-Content
    Assert-That ([bool]($log | Select-String -SimpleMatch 'Self-test: exception escaping')) 'self-test exception was logged'
    $unexpected = $log | Select-String -Pattern '\[(ERR|FTL)\]' | Where-Object { $_.Line -notmatch 'Unhandled UI exception: "?Self-test' }
    Assert-That (-not $unexpected) "no unexpected errors in the log $($unexpected -join ' | ')"

    if ($failures.Count) { throw "$($failures.Count) smoke check(s) failed" }
    $passed = $true
    'Smoke test passed'
}
finally {
    foreach ($p in $launched) { if (-not $p.HasExited) { $p | Stop-Process -Force }; [void]$p.WaitForExit(5000) }
    # keep the data folder (logs) for diagnosis when a check failed
    if ($passed) { Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue }
}
