$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$reportPath = Join-Path $root '.evidence\live-no-theme-report.txt'
$shotPath = Join-Path $root '.evidence\live-no-theme.png'
Set-Content -LiteralPath $reportPath -Value '' -Encoding UTF8

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class IisDarkNoThemeWin32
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
}
'@

function Add-Report([string]$line) {
    [System.IO.File]::AppendAllText($reportPath, $line + [Environment]::NewLine)
}

try {
    & (Join-Path $root '.evidence\cleanup-iis-and-gac.ps1') | Out-Null
    $gacCount = @(Get-ChildItem "$env:windir\Microsoft.NET\assembly" -Recurse -Directory -Filter 'IisDark.Hook' -ErrorAction SilentlyContinue).Count
    Add-Report ("gacHookDirs=" + $gacCount)

    $launcher = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48\IisDark.Launcher.exe'
    Remove-Item Env:IISDARK_CONTROL_BRIDGE -ErrorAction SilentlyContinue
    Remove-Item Env:IISDARK_VISUAL_TRIGGER -ErrorAction SilentlyContinue
    Push-Location (Split-Path $launcher)
    try { & $launcher --no-theme }
    finally { Pop-Location }

    $start = Get-Date
    $inet = $null
    $deadline = (Get-Date).AddSeconds(20)
    do {
        Start-Sleep -Milliseconds 300
        $candidates = @(Get-Process InetMgr -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
        if ($candidates.Count -gt 0) {
            $inet = $candidates[0]
            $inet.Refresh()
            $hwnd = [IisDarkNoThemeWin32]::FindMainWindow([uint32]$inet.Id)
            if ($hwnd -ne [IntPtr]::Zero) { break }
        }
    } while ((Get-Date) -lt $deadline)
    if ($null -eq $inet -or $hwnd -eq [IntPtr]::Zero) { throw 'InetMgr window not found after --no-theme launch.' }

    Add-Report ("pid=" + $inet.Id)
    Add-Report ("title=" + $inet.MainWindowTitle)
    Add-Report ("responding=" + $inet.Responding)

    $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $winW = [Math]::Min(1674, $area.Width - 80)
    $winH = [Math]::Min(950, $area.Height - 80)
    $winX = $area.Left + [Math]::Max(0, [int](($area.Width - $winW) / 2))
    $winY = $area.Top + [Math]::Max(0, [int](($area.Height - $winH) / 2))
    [void][IisDarkNoThemeWin32]::ShowWindow($hwnd, 9)
    [void][IisDarkNoThemeWin32]::SetWindowPos($hwnd, [IntPtr](-1), $winX, $winY, $winW, $winH, 0x0040)
    [void][IisDarkNoThemeWin32]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 800

    $rect = New-Object IisDarkNoThemeWin32+RECT
    [void][IisDarkNoThemeWin32]::GetWindowRect($hwnd, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    try { $ok = [IisDarkNoThemeWin32]::PrintWindow($hwnd, $hdc, 2) }
    finally { $graphics.ReleaseHdc($hdc); $graphics.Dispose() }
    $bitmap.Save($shotPath, [System.Drawing.Imaging.ImageFormat]::Png)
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
    Add-Report ("screenshot=" + $shotPath)
    Add-Report ("printWindow=" + $ok)
    Add-Report ("size=" + $width + 'x' + $height)
    Add-Report ("meanLuma=" + ($sum / $samples).ToString('0.00', [Globalization.CultureInfo]::InvariantCulture))
    Add-Report ("brightFraction=" + ($bright / [double]$samples).ToString('0.0000', [Globalization.CultureInfo]::InvariantCulture))

    $hookModules = @()
    try { $hookModules = @((Get-Process -Id $inet.Id).Modules | Where-Object { $_.ModuleName -eq 'IisDark.Hook.dll' }) }
    catch { Add-Report ('moduleQueryError=' + $_.Exception.Message) }
    Add-Report ("hookModules=" + $hookModules.Count)
    $logPath = Join-Path $env:LOCALAPPDATA ("IisDark\Logs\hook-{0}.log" -f $inet.Id)
    Add-Report ("hookLogExists=" + (Test-Path -LiteralPath $logPath))

    [void][IisDarkNoThemeWin32]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)
    $process = Get-Process -Id $inet.Id -ErrorAction SilentlyContinue
    $exited = $true
    if ($null -ne $process) { $exited = $process.WaitForExit(8000) }
    Add-Report ("exited=" + $exited)
    Add-Report ("elapsedMs=" + [int]((Get-Date) - $start).TotalMilliseconds)
    if (-not $exited) { try { $process.Kill() } catch { } }
}
catch {
    Add-Report ('error=' + (($_.Exception.ToString() -replace '\r?\n', ' ')))
    exit 2
}
exit 0
