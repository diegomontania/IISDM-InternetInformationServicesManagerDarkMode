$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root '.evidence\live-stress'
$reportPath = Join-Path $root '.evidence\live-stress-report.txt'
if (Test-Path $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force }
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
Set-Content -LiteralPath $reportPath -Value '' -Encoding UTF8

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class IisDarkLiveStressWin32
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
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    public static IntPtr FindMainWindow(uint processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid != processId || !IsWindowVisible(hwnd)) return true;
            StringBuilder title = new StringBuilder(256);
            GetWindowText(hwnd, title, title.Capacity);
            if (title.ToString().Contains("Internet Information Services"))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static void ClickRelative(IntPtr hwnd, int relativeX, int relativeY, int clicks)
    {
        RECT rect;
        GetWindowRect(hwnd, out rect);
        SetForegroundWindow(hwnd);
        System.Threading.Thread.Sleep(120);
        SetCursorPos(rect.Left + relativeX, rect.Top + relativeY);
        System.Threading.Thread.Sleep(120);
        for (int i = 0; i < clicks; i++)
        {
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            System.Threading.Thread.Sleep(35);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            System.Threading.Thread.Sleep(100);
        }
        SetCursorPos(4, 4);
    }
    public static int GetGuiObjectCount(uint processId, uint flags)
    {
        IntPtr process = OpenProcess(0x0410, false, processId);
        if (process == IntPtr.Zero) return -1;
        try { return (int)GetGuiResources(process, flags); }
        finally { CloseHandle(process); }
    }
}
'@

function Add-Report([string]$line) {
    [System.IO.File]::AppendAllText($reportPath, $line + [Environment]::NewLine)
}

function Get-InetWindow {
    $candidates = @(Get-Process InetMgr -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
    foreach ($candidate in $candidates) {
        $candidate.Refresh()
        $hwnd = [IisDarkLiveStressWin32]::FindMainWindow([uint32]$candidate.Id)
        if ($hwnd -ne [IntPtr]::Zero) {
            return [pscustomobject]@{ Process = $candidate; Hwnd = $hwnd }
        }
    }
    return $null
}

function Wait-InetWindow([int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        Start-Sleep -Milliseconds 300
        $found = Get-InetWindow
        if ($null -ne $found) { return $found }
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Set-IisWindowSize([IntPtr]$hwnd, [int]$x, [int]$y, [int]$w, [int]$h) {
    [void][IisDarkLiveStressWin32]::ShowWindow($hwnd, 9)
    [void][IisDarkLiveStressWin32]::SetWindowPos($hwnd, [IntPtr](-1), $x, $y, $w, $h, 0x0040)
    [void][IisDarkLiveStressWin32]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 300
}

function Capture-Iis([IntPtr]$hwnd, [string]$fileName) {
    $rect = New-Object IisDarkLiveStressWin32+RECT
    [void][IisDarkLiveStressWin32]::GetWindowRect($hwnd, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    try { $ok = [IisDarkLiveStressWin32]::PrintWindow($hwnd, $hdc, 2) }
    finally { $graphics.ReleaseHdc($hdc); $graphics.Dispose() }
    $path = Join-Path $outDir $fileName
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $sum = 0.0
    $samples = 0
    $bright = 0
    for ($py = 0; $py -lt $bitmap.Height; $py += 12) {
        for ($px = 0; $px -lt $bitmap.Width; $px += 12) {
            $color = $bitmap.GetPixel($px, $py)
            $sum += ($color.R + $color.G + $color.B) / 3.0
            if ($color.R -gt 200 -and $color.G -gt 200 -and $color.B -gt 200) { $bright++ }
            $samples++
        }
    }
    $bitmap.Dispose()
    $meanText = if ($samples -gt 0) { ($sum / $samples).ToString('0.00', [Globalization.CultureInfo]::InvariantCulture) } else { '0' }
    $brightText = if ($samples -gt 0) { ($bright / [double]$samples).ToString('0.0000', [Globalization.CultureInfo]::InvariantCulture) } else { '0' }
    return [pscustomobject]@{
        Path = $path
        Width = $width
        Height = $height
        PrintWindow = $ok
        MeanLuma = $meanText
        BrightFraction = $brightText
        Hash = $hash
    }
}

function Get-ProcessStats([int]$processId) {
    $process = Get-Process -Id $processId -ErrorAction Stop
    $process.Refresh()
    return [pscustomobject]@{
        Handles = $process.HandleCount
        Gdi = [IisDarkLiveStressWin32]::GetGuiObjectCount([uint32]$processId, 0)
        User = [IisDarkLiveStressWin32]::GetGuiObjectCount([uint32]$processId, 1)
        WorkingSetMb = [Math]::Round($process.WorkingSet64 / 1MB, 1)
    }
}

$globalStart = Get-Date
$cycleCount = 4
$succeeded = 0
$failed = 0

try {
    & (Join-Path $root '.evidence\cleanup-iis-and-gac.ps1') | Out-Null
    $hookPath = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\hook\IisDark.Hook.dll'
    $installOutput = & (Join-Path $root 'scripts\hook-gac.ps1') -Action Install -HookPath $hookPath 2>&1
    Add-Report ('install=' + (($installOutput | Out-String).Trim() -replace '\r?\n', ' | '))

    $launcher = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\IisDark.Launcher.exe'
    $launcherDir = Split-Path $launcher
    $env:IISDARK_CONTROL_BRIDGE = 'visual'
    $env:IISDARK_VISUAL_TRIGGER = 'combined'
    Remove-Item Env:IISDARK_TEST_MODE -ErrorAction SilentlyContinue
    Remove-Item Env:IISDARK_TEST_LOG_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:IISDARK_TESTHOST_REPORT -ErrorAction SilentlyContinue

    for ($cycle = 1; $cycle -le $cycleCount; $cycle++) {
        $cycleStart = Get-Date
        $pidValue = 0
        $cycleError = ''
        $exitCodeValue = 'unknown'
        try {
            Push-Location $launcherDir
            try { & $launcher }
            finally { Pop-Location }
            $found = Wait-InetWindow 20
            if ($null -eq $found) { throw 'InetMgr window not found within 20 seconds.' }
            $pidValue = $found.Process.Id
            $hwnd = $found.Hwnd

            $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
            $winW = [Math]::Min(1674, $area.Width - 80)
            $winH = [Math]::Min(950, $area.Height - 80)
            $winX = $area.Left + [Math]::Max(0, [int](($area.Width - $winW) / 2))
            $winY = $area.Top + [Math]::Max(0, [int](($area.Height - $winH) / 2))
            Set-IisWindowSize $hwnd $winX $winY $winW $winH
            Start-Sleep -Milliseconds 700

            $statsBefore = Get-ProcessStats $pidValue
            $homeCapture = Capture-Iis $hwnd ("cycle-$cycle-home.png")

            # A árvore de Connections abre recolhida em cada novo processo.
            [IisDarkLiveStressWin32]::ClickRelative($hwnd, 22, 143, 1)
            Start-Sleep -Milliseconds 600

            [IisDarkLiveStressWin32]::ClickRelative($hwnd, 95, 166, 1)
            Start-Sleep -Milliseconds 900
            $appPools = Capture-Iis $hwnd ("cycle-$cycle-app-pools.png")

            [IisDarkLiveStressWin32]::ClickRelative($hwnd, 115, 141, 1)
            Start-Sleep -Milliseconds 800
            $home2 = Capture-Iis $hwnd ("cycle-$cycle-home-again.png")

            [IisDarkLiveStressWin32]::ClickRelative($hwnd, 90, 184, 1)
            Start-Sleep -Milliseconds 900
            $sites = Capture-Iis $hwnd ("cycle-$cycle-sites.png")

            if ($homeCapture.Hash -eq $appPools.Hash) {
                $cycleError += 'application-pools-capture-unchanged;'
            }
            if ($homeCapture.Hash -eq $sites.Hash) {
                $cycleError += 'sites-capture-unchanged;'
            }

            [IisDarkLiveStressWin32]::ClickRelative($hwnd, 115, 141, 1)
            Start-Sleep -Milliseconds 800
            $statsAfterNavigation = Get-ProcessStats $pidValue

            Set-IisWindowSize $hwnd $winX $winY 1300 800
            Start-Sleep -Milliseconds 400
            $resized = Capture-Iis $hwnd ("cycle-$cycle-resized.png")

            [void][IisDarkLiveStressWin32]::ShowWindow($hwnd, 3)
            Start-Sleep -Milliseconds 500
            $maximized = Capture-Iis $hwnd ("cycle-$cycle-maximized.png")

            Set-IisWindowSize $hwnd $winX $winY $winW $winH
            Start-Sleep -Milliseconds 400
            $restored = Capture-Iis $hwnd ("cycle-$cycle-restored.png")
            $statsAfter = Get-ProcessStats $pidValue

            Add-Report ("cycle={0} pid={1} launchMs={2} handlesBefore={3} gdiBefore={4} userBefore={5} wsBefore={6} handlesAfterNav={7} gdiAfterNav={8} userAfterNav={9} handlesAfter={10} gdiAfter={11} userAfter={12} wsAfter={13}" -f $cycle, $pidValue, [int]((Get-Date) - $cycleStart).TotalMilliseconds, $statsBefore.Handles, $statsBefore.Gdi, $statsBefore.User, $statsBefore.WorkingSetMb, $statsAfterNavigation.Handles, $statsAfterNavigation.Gdi, $statsAfterNavigation.User, $statsAfter.Handles, $statsAfter.Gdi, $statsAfter.User, $statsAfter.WorkingSetMb)
            Add-Report ("cycle={0} home mean={1} bright={2} size={3}x{4} print={5}" -f $cycle, $homeCapture.MeanLuma, $homeCapture.BrightFraction, $homeCapture.Width, $homeCapture.Height, $homeCapture.PrintWindow)
            Add-Report ("cycle={0} appPools mean={1} bright={2} size={3}x{4} print={5}" -f $cycle, $appPools.MeanLuma, $appPools.BrightFraction, $appPools.Width, $appPools.Height, $appPools.PrintWindow)
            Add-Report ("cycle={0} homeAgain mean={1} bright={2}" -f $cycle, $home2.MeanLuma, $home2.BrightFraction)
            Add-Report ("cycle={0} sites mean={1} bright={2} size={3}x{4} print={5}" -f $cycle, $sites.MeanLuma, $sites.BrightFraction, $sites.Width, $sites.Height, $sites.PrintWindow)
            Add-Report ("cycle={0} resized mean={1} bright={2} size={3}x{4} print={5}" -f $cycle, $resized.MeanLuma, $resized.BrightFraction, $resized.Width, $resized.Height, $resized.PrintWindow)
            Add-Report ("cycle={0} maximized mean={1} bright={2} size={3}x{4} print={5}" -f $cycle, $maximized.MeanLuma, $maximized.BrightFraction, $maximized.Width, $maximized.Height, $maximized.PrintWindow)
            Add-Report ("cycle={0} restored mean={1} bright={2} size={3}x{4} print={5}" -f $cycle, $restored.MeanLuma, $restored.BrightFraction, $restored.Width, $restored.Height, $restored.PrintWindow)

            [void][IisDarkLiveStressWin32]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
            $process = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
            if ($null -ne $process) {
                if (-not $process.WaitForExit(8000)) {
                    try { $process.Kill(); $process.WaitForExit(3000) } catch { }
                    $cycleError = 'Process did not exit within 8 seconds; killed.'
                }
                $process.Refresh()
                $exitCodeValue = $process.ExitCode
            }
            Start-Sleep -Milliseconds 400

            $logPath = Join-Path $env:LOCALAPPDATA ("IisDark\Logs\hook-{0}.log" -f $pidValue)
            $logErrors = -1
            $callbackProblems = -1
            if (Test-Path -LiteralPath $logPath) {
                $logLines = Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue
                $logErrors = @($logLines | Where-Object { $_ -match 'event=(control-bridge-error|window-monitor-error)' }).Count
                $callbackProblems = @($logLines | Where-Object { $_ -match 'callbackErrors=[1-9]' }).Count
            }
            Add-Report ("cycle={0} exited={1} exitCode={2} logErrors={3} callbackProblems={4} cycleMs={5} error={6}" -f $cycle, ($null -eq (Get-Process -Id $pidValue -ErrorAction SilentlyContinue)), $exitCodeValue, $logErrors, $callbackProblems, [int]((Get-Date) - $cycleStart).TotalMilliseconds, $cycleError)
            if ($cycleError.Length -eq 0 -and $logErrors -le 0 -and $callbackProblems -le 0) { $succeeded++ } else { $failed++ }
        }
        catch {
            $cycleError = $_.Exception.ToString()
            Add-Report ("cycle={0} error={1}" -f $cycle, ($cycleError -replace '\r?\n', ' '))
            $failed++
            $leftover = Get-Process InetMgr -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($null -ne $leftover) { try { $leftover.Kill() } catch { } }
        }
    }
}
catch {
    Add-Report ('fatal=' + (($_.Exception.ToString() -replace '\r?\n', ' ')))
    $failed++
}

$appErrorCount = 0
try {
    $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $globalStart } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in @('Application Error', 'Windows Error Reporting', '.NET Runtime') -and $_.Message -match 'InetMgr' })
    $appErrorCount = $events.Count
    foreach ($event in $events | Select-Object -First 3) {
        Add-Report ("appEvent provider={0} id={1} time={2}" -f $event.ProviderName, $event.Id, $event.TimeCreated.ToString('s'))
    }
}
catch {
    if ($_.Exception.Message -notmatch 'No events were found') {
        Add-Report ('appEventQueryError=' + $_.Exception.Message)
    }
}
Add-Report ("summary cycles={0} succeeded={1} failed={2} appErrorEvents={3}" -f $cycleCount, $succeeded, $failed, $appErrorCount)
Add-Report ("finishedAt=" + (Get-Date).ToString('o'))
$env:IISDARK_CONTROL_BRIDGE = 'visual'
$env:IISDARK_VISUAL_TRIGGER = 'combined'
if ($failed -gt 0 -or $appErrorCount -gt 0) { exit 2 }
exit 0
