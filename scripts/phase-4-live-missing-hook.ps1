$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$reportPath = Join-Path $root '.evidence\live-missing-hook-report.txt'
$shotPath = Join-Path $root '.evidence\live-missing-hook.png'
Set-Content -LiteralPath $reportPath -Value '' -Encoding UTF8

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class IisDarkMissingHookWin32
{
    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    public static IntPtr FindMainWindow(uint processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
        {
            uint pid; GetWindowThreadProcessId(hwnd, out pid);
            if (pid != processId || !IsWindowVisible(hwnd)) return true;
            StringBuilder title = new StringBuilder(256); GetWindowText(hwnd, title, title.Capacity);
            if (title.ToString().Contains("Internet Information Services"))
            {
                found = hwnd; return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@

function Add-Report([string]$line) {
    [System.IO.File]::AppendAllText($reportPath, $line + [Environment]::NewLine)
}

$hookPath = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\hook\IisDark.Hook.dll'
$backupPath = Join-Path (Split-Path -Parent $hookPath) 'IisDark.Hook.dll.phase4bak'
$launcher = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\IisDark.Launcher.exe'
$originalHash = ''
$pidValue = 0
$hwnd = [IntPtr]::Zero
$globalStart = Get-Date
$errors = 0
$launcherExitCode = -999

try {
    & (Join-Path $root '.evidence\cleanup-iis-and-gac.ps1') | Out-Null
    $gacCount = @(Get-ChildItem "$env:windir\Microsoft.NET\assembly" -Recurse -Directory -Filter 'IisDark.Hook' -ErrorAction SilentlyContinue).Count
    Add-Report ("gacHookDirs=" + $gacCount)
    if (-not (Test-Path -LiteralPath $hookPath)) { throw 'Hook file is not present before the failure test.' }
    $originalHash = (Get-FileHash -LiteralPath $hookPath -Algorithm SHA256).Hash
    if (Test-Path -LiteralPath $backupPath) { Remove-Item -LiteralPath $backupPath -Force }
    Move-Item -LiteralPath $hookPath -Destination $backupPath
    Add-Report ("hookFileMissingDuringLaunch=" + (-not (Test-Path -LiteralPath $hookPath)))
    Add-Report ("originalHookSha256=" + $originalHash)

    Remove-Item Env:IISDARK_CONTROL_BRIDGE -ErrorAction SilentlyContinue
    Remove-Item Env:IISDARK_VISUAL_TRIGGER -ErrorAction SilentlyContinue
    Push-Location (Split-Path $launcher)
    try { & $launcher }
    finally { Pop-Location }
    $launcherExitCode = $LASTEXITCODE
    Add-Report ("launcherExitCode=" + $launcherExitCode)

    $deadline = (Get-Date).AddSeconds(20)
    do {
        Start-Sleep -Milliseconds 250
        $candidates = @(Get-Process InetMgr -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
        if ($candidates.Count -gt 0) {
            $pidValue = $candidates[0].Id
            $hwnd = [IisDarkMissingHookWin32]::FindMainWindow([uint32]$pidValue)
            if ($hwnd -ne [IntPtr]::Zero) { break }
        }
    } while ((Get-Date) -lt $deadline)
    if ($hwnd -eq [IntPtr]::Zero) { throw 'InetMgr window not found after missing-Hook launch.' }
    Add-Report ("mainPid=" + $pidValue)
    Add-Report ("mainTitle=" + (Get-Process -Id $pidValue).MainWindowTitle)

    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $winW = [Math]::Min(1674, $area.Width - 80)
    $winH = [Math]::Min(950, $area.Height - 80)
    $winX = $area.Left + [Math]::Max(0, [int](($area.Width - $winW) / 2))
    $winY = $area.Top + [Math]::Max(0, [int](($area.Height - $winH) / 2))
    [void][IisDarkMissingHookWin32]::ShowWindow($hwnd, 9)
    [void][IisDarkMissingHookWin32]::SetWindowPos($hwnd, [IntPtr](-1), $winX, $winY, $winW, $winH, 0x0040)
    [void][IisDarkMissingHookWin32]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 900

    $rect = New-Object IisDarkMissingHookWin32+RECT
    [void][IisDarkMissingHookWin32]::GetWindowRect($hwnd, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    try { $ok = [IisDarkMissingHookWin32]::PrintWindow($hwnd, $hdc, 2) }
    finally { $graphics.ReleaseHdc($hdc); $graphics.Dispose() }
    $bitmap.Save($shotPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $sum = 0.0; $samples = 0; $bright = 0
    for ($py = 0; $py -lt $bitmap.Height; $py += 12) {
        for ($px = 0; $px -lt $bitmap.Width; $px += 12) {
            $color = $bitmap.GetPixel($px, $py)
            $sum += ($color.R + $color.G + $color.B) / 3.0
            if ($color.R -gt 200 -and $color.G -gt 200 -and $color.B -gt 200) { $bright++ }
            $samples++
        }
    }
    $bitmap.Dispose()
    Add-Report ("printWindow=" + $ok)
    Add-Report ("size=" + $width + 'x' + $height)
    Add-Report ("meanLuma=" + ($sum / $samples).ToString('0.00', [Globalization.CultureInfo]::InvariantCulture))
    Add-Report ("brightFraction=" + ($bright / [double]$samples).ToString('0.0000', [Globalization.CultureInfo]::InvariantCulture))

    $hookModules = 0
    try { $hookModules = @((Get-Process -Id $pidValue).Modules | Where-Object { $_.ModuleName -eq 'IisDark.Hook.dll' }).Count }
    catch { Add-Report ('moduleQueryError=' + $_.Exception.Message) }
    Add-Report ("hookModules=" + $hookModules)
    $hookLog = Join-Path $env:LOCALAPPDATA ("IisDark\Logs\hook-{0}.log" -f $pidValue)
    Add-Report ("hookLogExists=" + (Test-Path -LiteralPath $hookLog))

    $launcherLogs = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'IisDark\Logs') -Filter 'launcher-*.log' -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTime -ge $globalStart.AddSeconds(-2) })
    $fallbackFound = $false
    $preflightUnavailable = $false
    foreach ($file in $launcherLogs) {
        $lines = Get-Content -LiteralPath $file.FullName -ErrorAction SilentlyContinue
        if (@($lines | Where-Object { $_ -match 'event=launch-fallback' }).Count -gt 0) { $fallbackFound = $true }
        if (@($lines | Where-Object { $_ -match 'event=hook-preflight' -and $_ -match 'available=False' }).Count -gt 0) { $preflightUnavailable = $true }
    }
    Add-Report ("launcherFallbackEvent=" + $fallbackFound)
    Add-Report ("preflightUnavailable=" + $preflightUnavailable)

    [void][IisDarkMissingHookWin32]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
    $process = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
    $exited = $true
    if ($null -ne $process) { $exited = $process.WaitForExit(8000) }
    Add-Report ("mainExited=" + $exited)
    if (-not $exited) { try { $process.Kill() } catch { } }

    if ($hookModules -ne 0 -or -not $fallbackFound -or -not $preflightUnavailable) { $errors++ }
    if ($launcherExitCode -ne 2) { $errors++ }
    if (($sum / $samples) -lt 150) { $errors++ }
}
catch {
    $errors++
    Add-Report ('error=' + (($_.Exception.ToString() -replace '\r?\n', ' ')))
    $leftover = Get-Process InetMgr -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $leftover) { try { $leftover.Kill() } catch { } }
}
finally {
    try {
        if (Test-Path -LiteralPath $backupPath) {
            if (Test-Path -LiteralPath $hookPath) { Remove-Item -LiteralPath $hookPath -Force }
            Move-Item -LiteralPath $backupPath -Destination $hookPath
        }
        $restored = Test-Path -LiteralPath $hookPath
        Add-Report ("hookFileRestored=" + $restored)
        if ($restored) {
            Add-Report ("restoredHookSha256=" + (Get-FileHash -LiteralPath $hookPath -Algorithm SHA256).Hash)
            Add-Report ("hookHashMatchesOriginal=" + ((Get-FileHash -LiteralPath $hookPath -Algorithm SHA256).Hash -eq $originalHash))
        }
        if (-not $restored) { $errors++ }
    }
    catch {
        $errors++
        Add-Report ('restoreError=' + (($_.Exception.ToString() -replace '\r?\n', ' ')))
    }
}

$appErrorCount = 0
try {
    $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $globalStart } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in @('Application Error', 'Windows Error Reporting', '.NET Runtime') -and $_.Message -match 'InetMgr' })
    $appErrorCount = $events.Count
}
catch { }
Add-Report ("appErrorEvents=" + $appErrorCount)
Add-Report ("summary errors=" + $errors)
Add-Report ("finishedAt=" + (Get-Date).ToString('o'))
if ($errors -gt 0 -or $appErrorCount -gt 0) { exit 2 }
exit 0
