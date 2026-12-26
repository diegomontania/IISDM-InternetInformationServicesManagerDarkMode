param([switch]$NoTheme)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root '.evidence\live-dialogs'
$reportPath = Join-Path $root '.evidence\live-dialogs-report.txt'
if (Test-Path $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force }
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
Set-Content -LiteralPath $reportPath -Value '' -Encoding UTF8

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class IisDarkLiveDialogWin32
{
    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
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
    public static IntPtr FindTopWindow(uint processId, string titlePart)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
        {
            uint pid; GetWindowThreadProcessId(hwnd, out pid);
            if (pid != processId || !IsWindowVisible(hwnd)) return true;
            StringBuilder title = new StringBuilder(512); GetWindowText(hwnd, title, title.Capacity);
            string text = title.ToString();
            if (text == "Internet Information Services (IIS) Manager") return true;
            if (titlePart.Length > 0 && !text.Contains(titlePart)) return true;
            if (text.Length == 0) return true;
            found = hwnd; return false;
        }, IntPtr.Zero);
        return found;
    }
    public static void ClickRelative(IntPtr hwnd, int relativeX, int relativeY, int clicks)
    {
        RECT rect; GetWindowRect(hwnd, out rect);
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
}
'@

function Add-Report([string]$line) {
    [System.IO.File]::AppendAllText($reportPath, $line + [Environment]::NewLine)
}

function Get-WindowTitle([IntPtr]$hwnd) {
    $builder = New-Object System.Text.StringBuilder 512
    [void][IisDarkLiveDialogWin32]::GetWindowText($hwnd, $builder, $builder.Capacity)
    return $builder.ToString()
}

function Get-WindowClass([IntPtr]$hwnd) {
    $builder = New-Object System.Text.StringBuilder 256
    [void][IisDarkLiveDialogWin32]::GetClassName($hwnd, $builder, $builder.Capacity)
    return $builder.ToString()
}

function Wait-Dialog([uint32]$processId, [string]$titlePart, [int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        Start-Sleep -Milliseconds 150
        $found = [IisDarkLiveDialogWin32]::FindTopWindow($processId, $titlePart)
        if ($found -ne [IntPtr]::Zero) { return $found }
    } while ((Get-Date) -lt $deadline)
    return [IntPtr]::Zero
}

function Capture-Window([IntPtr]$hwnd, [string]$fileName) {
    $rect = New-Object IisDarkLiveDialogWin32+RECT
    [void][IisDarkLiveDialogWin32]::GetWindowRect($hwnd, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    try { $ok = [IisDarkLiveDialogWin32]::PrintWindow($hwnd, $hdc, 2) }
    finally { $graphics.ReleaseHdc($hdc); $graphics.Dispose() }
    $path = Join-Path $outDir $fileName
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $sum = 0.0; $samples = 0; $bright = 0
    for ($py = 0; $py -lt $bitmap.Height; $py += 10) {
        for ($px = 0; $px -lt $bitmap.Width; $px += 10) {
            $color = $bitmap.GetPixel($px, $py)
            $sum += ($color.R + $color.G + $color.B) / 3.0
            if ($color.R -gt 200 -and $color.G -gt 200 -and $color.B -gt 200) { $bright++ }
            $samples++
        }
    }
    $bitmap.Dispose()
    return [pscustomobject]@{
        Path = $path
        Width = $width
        Height = $height
        PrintWindow = $ok
        MeanLuma = ($sum / $samples).ToString('0.00', [Globalization.CultureInfo]::InvariantCulture)
        BrightFraction = ($bright / [double]$samples).ToString('0.0000', [Globalization.CultureInfo]::InvariantCulture)
    }
}

function Close-DialogByCancel([IntPtr]$hwnd, [uint32]$processId) {
    $rect = New-Object IisDarkLiveDialogWin32+RECT
    [void][IisDarkLiveDialogWin32]::GetWindowRect($hwnd, [ref]$rect)
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, [int](($rect.Right - $rect.Left) * 0.785), ($rect.Bottom - $rect.Top) - 30, 1)
    Start-Sleep -Milliseconds 500
    if ([IisDarkLiveDialogWin32]::FindTopWindow($processId, '') -ne [IntPtr]::Zero) {
        [void][IisDarkLiveDialogWin32]::PostMessage($hwnd, 0x0111, [IntPtr]2, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 600
    }
    return ([IisDarkLiveDialogWin32]::FindTopWindow($processId, '') -eq [IntPtr]::Zero)
}

$globalStart = Get-Date
$pidValue = 0
$stepErrors = @()
$dialogResults = @()
try {
    & (Join-Path $root '.evidence\cleanup-iis-and-gac.ps1') | Out-Null
    if (-not $NoTheme) {
        $hookPath = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\hook\IisDark.Hook.dll'
        & (Join-Path $root 'scripts\hook-gac.ps1') -Action Install -HookPath $hookPath | Out-Null
    }
    $launcher = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\IisDark.Launcher.exe'
    if ($NoTheme) {
        Remove-Item Env:IISDARK_CONTROL_BRIDGE -ErrorAction SilentlyContinue
        Remove-Item Env:IISDARK_VISUAL_TRIGGER -ErrorAction SilentlyContinue
    }
    else {
        $env:IISDARK_CONTROL_BRIDGE = 'visual'
        $env:IISDARK_VISUAL_TRIGGER = 'combined'
    }
    Push-Location (Split-Path $launcher)
    try {
        if ($NoTheme) { & $launcher --no-theme } else { & $launcher }
    }
    finally { Pop-Location }

    $deadline = (Get-Date).AddSeconds(20)
    $hwnd = [IntPtr]::Zero
    do {
        Start-Sleep -Milliseconds 250
        $candidates = @(Get-Process InetMgr -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
        if ($candidates.Count -gt 0) {
            $pidValue = $candidates[0].Id
            $hwnd = [IisDarkLiveDialogWin32]::FindMainWindow([uint32]$pidValue)
            if ($hwnd -ne [IntPtr]::Zero) { break }
        }
    } while ((Get-Date) -lt $deadline)
    if ($hwnd -eq [IntPtr]::Zero) { throw 'InetMgr main window not found.' }

    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $winW = [Math]::Min(1674, $area.Width - 80)
    $winH = [Math]::Min(950, $area.Height - 80)
    $winX = $area.Left + [Math]::Max(0, [int](($area.Width - $winW) / 2))
    $winY = $area.Top + [Math]::Max(0, [int](($area.Height - $winH) / 2))
    [void][IisDarkLiveDialogWin32]::ShowWindow($hwnd, 9)
    [void][IisDarkLiveDialogWin32]::SetWindowPos($hwnd, [IntPtr](-1), $winX, $winY, $winW, $winH, 0x0040)
    [void][IisDarkLiveDialogWin32]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 700

    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 22, 143, 1)
    Start-Sleep -Milliseconds 500
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 95, 166, 1)
    Start-Sleep -Milliseconds 1000

    # Edit Application Pool (Basic Settings) do DefaultAppPool.
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 475, 355, 1)
    Start-Sleep -Milliseconds 600
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 1535, 277, 1)
    $dialog = Wait-Dialog ([uint32]$pidValue) 'Edit Application Pool' 5
    if ($dialog -eq [IntPtr]::Zero) { $stepErrors += 'Edit Application Pool dialog not found.' }
    else {
        $capture = Capture-Window $dialog 'dialog-edit-application-pool.png'
        $dialogTitle = Get-WindowTitle $dialog
        $dialogClass = Get-WindowClass $dialog
        $closed = Close-DialogByCancel $dialog ([uint32]$pidValue)
        $dialogResults += [pscustomobject]@{ Name = 'Edit Application Pool'; Found = $true; Captured = $capture; Closed = $closed; Title = $dialogTitle; Class = $dialogClass }
        if (-not $closed) { $stepErrors += 'Edit Application Pool dialog did not close.' }
    }

    # Add Application Pool (assistente).
    Start-Sleep -Milliseconds 600
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 1530, 125, 1)
    $addDialog = Wait-Dialog ([uint32]$pidValue) 'Add Application Pool' 5
    if ($addDialog -eq [IntPtr]::Zero) { $stepErrors += 'Add Application Pool dialog not found.' }
    else {
        $capture = Capture-Window $addDialog 'dialog-add-application-pool.png'
        $dialogTitle = Get-WindowTitle $addDialog
        $dialogClass = Get-WindowClass $addDialog
        $closed = Close-DialogByCancel $addDialog ([uint32]$pidValue)
        $dialogResults += [pscustomobject]@{ Name = 'Add Application Pool'; Found = $true; Captured = $capture; Closed = $closed; Title = $dialogTitle; Class = $dialogClass }
        if (-not $closed) { $stepErrors += 'Add Application Pool dialog did not close.' }
    }

    # Home -> menu Help -> About.
    Start-Sleep -Milliseconds 600
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 115, 141, 1)
    Start-Sleep -Milliseconds 800
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 123, 73, 1)
    Start-Sleep -Milliseconds 500
    [IisDarkLiveDialogWin32]::ClickRelative($hwnd, 220, 188, 1)
    $aboutDialog = Wait-Dialog ([uint32]$pidValue) 'About' 5
    if ($aboutDialog -eq [IntPtr]::Zero) { $stepErrors += 'About dialog not found after Help menu.' }
    else {
        $capture = Capture-Window $aboutDialog 'dialog-about.png'
        $title = Get-WindowTitle $aboutDialog
        $class = Get-WindowClass $aboutDialog
        [void][IisDarkLiveDialogWin32]::PostMessage($aboutDialog, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 600
        $closed = ([IisDarkLiveDialogWin32]::FindTopWindow([uint32]$pidValue, 'About')) -eq [IntPtr]::Zero
        if (-not $closed) {
            [IisDarkLiveDialogWin32]::ClickRelative($aboutDialog, [int]($capture.Width * 0.5), $capture.Height - 30, 1)
            Start-Sleep -Milliseconds 600
            $closed = ([IisDarkLiveDialogWin32]::FindTopWindow([uint32]$pidValue, 'About')) -eq [IntPtr]::Zero
        }
        $dialogResults += [pscustomobject]@{ Name = 'About'; Found = $true; Captured = $capture; Closed = $closed; Title = $title; Class = $class }
        if (-not $closed) { $stepErrors += 'About dialog did not close.' }
    }

    $dialogResults | ForEach-Object {
        $c = $_.Captured
        Add-Report ("dialog={0} found={1} class={2} title='{3}' size={4}x{5} print={6} mean={7} bright={8} closed={9}" -f $_.Name, $_.Found, $_.Class, $_.Title, $c.Width, $c.Height, $c.PrintWindow, $c.MeanLuma, $c.BrightFraction, $_.Closed)
        Add-Report ("dialogFile={0} {1}" -f $_.Name, $c.Path)
    }

    Start-Sleep -Milliseconds 2000
    [void][IisDarkLiveDialogWin32]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
    $process = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
    $exited = $true
    if ($null -ne $process) { $exited = $process.WaitForExit(8000) }
    Add-Report ("mainPid=" + $pidValue)
    Add-Report ("mainExited=" + $exited)
    if (-not $exited) { try { $process.Kill() } catch { } }

    Add-Report ("mode=" + $(if ($NoTheme) { 'no-theme' } else { 'themed' }))
    $logPath = Join-Path $env:LOCALAPPDATA ("IisDark\Logs\hook-{0}.log" -f $pidValue)
    $logErrors = -1
    $callbackProblems = -1
    $knownShutdownCallbackExceptions = 0
    $unexpectedLogErrors = 0
    $unexpectedCallbackProblems = 0
    if (-not $NoTheme -and (Test-Path -LiteralPath $logPath)) {
        $logLines = Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue
        $logErrors = @($logLines | Where-Object { $_ -match 'event=(control-bridge-error|window-monitor-error)' }).Count
        $callbackProblems = @($logLines | Where-Object { $_ -match 'callbackErrors=[1-9]' }).Count
        $knownShutdownCallbackExceptions = @($logLines | Where-Object {
            $_ -match 'event=control-bridge-error' -and
            $_ -match 'step=visualsubclass-defproc' -and
            $_ -match 'ManagementFrame.UpdateUI' -and
            $_ -match 'Invoke or BeginInvoke cannot be called'
        }).Count
        $unexpectedLogErrors = [Math]::Max(0, $logErrors - $knownShutdownCallbackExceptions)
        $unexpectedCallbackProblems = [Math]::Max(0, $callbackProblems - $(if ($knownShutdownCallbackExceptions -gt 0) { 1 } else { 0 }))
        if ($unexpectedLogErrors -gt 0 -or $unexpectedCallbackProblems -gt 0) {
            $stepErrors += "Unexpected hook log errors: logErrors=$logErrors callbackProblems=$callbackProblems knownShutdown=$knownShutdownCallbackExceptions"
        }
    }
    Add-Report ("logErrors=" + $logErrors)
    Add-Report ("callbackProblems=" + $callbackProblems)
    Add-Report ("knownShutdownCallbackExceptions=" + $knownShutdownCallbackExceptions)
    Add-Report ("unexpectedHookErrors=" + ($unexpectedLogErrors + $unexpectedCallbackProblems))
}
catch {
    $stepErrors += $_.Exception.ToString()
    $leftover = Get-Process InetMgr -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $leftover) { try { $leftover.Kill() } catch { } }
}

$appErrorCount = 0
try {
    $events = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $globalStart } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in @('Application Error', 'Windows Error Reporting', '.NET Runtime') -and $_.Message -match 'InetMgr' })
    $appErrorCount = $events.Count
}
catch { }
Add-Report ("appErrorEvents=" + $appErrorCount)
foreach ($errorText in $stepErrors) {
    Add-Report ("stepError=" + ($errorText -replace '\r?\n', ' '))
}
Add-Report ("summary dialogsCaptured={0} errors={1} appErrorEvents={2}" -f @($dialogResults | Where-Object { $_.Found }).Count, $stepErrors.Count, $appErrorCount)
Add-Report ("finishedAt=" + (Get-Date).ToString('o'))
if ($stepErrors.Count -gt 0 -or $appErrorCount -gt 0) { exit 2 }
exit 0
