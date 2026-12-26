[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PackageDirectory,
    [Parameter(Mandatory = $true)]
    [string]$EvidenceDirectory,
    [switch]$KeepInstalled
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$PackageDirectory = [System.IO.Path]::GetFullPath($PackageDirectory)
$EvidenceDirectory = [System.IO.Path]::GetFullPath($EvidenceDirectory)
New-Item -ItemType Directory -Path $EvidenceDirectory -Force | Out-Null
$summary = New-Object System.Collections.Generic.List[string]

function Note([string]$line) {
    $summary.Add($line)
    Write-Host $line
}

function Require-EmptyState {
    if (Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'IisDark')) {
        throw 'Estado não limpo: C:\Program Files\IisDark existe.'
    }
    if (@(Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'Microsoft.NET\assembly') -Recurse -Filter 'IisDark.Hook.dll' -ErrorAction SilentlyContinue).Count -gt 0) {
        throw 'Estado não limpo: IisDark.Hook está no GAC.'
    }
    if (@(Get-Process InetMgr -ErrorAction SilentlyContinue).Count -gt 0) {
        throw 'Estado não limpo: InetMgr está aberto.'
    }
    $arp = @(Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue | ForEach-Object {
        $item = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
        if ($null -ne $item -and $item.DisplayName -eq 'IisDark') { $_.PSChildName }
    })
    if ($arp.Count -gt 0) {
        throw 'Estado não limpo: existe produto IisDark no registro de desinstalação.'
    }
}

function Get-ArpEntry {
    Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue | ForEach-Object {
        $item = Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue
        if ($null -ne $item -and $item.DisplayName -eq 'IisDark') {
            [pscustomobject]@{
                ProductCode = $_.PSChildName
                Version = $item.DisplayVersion
                UninstallString = $item.UninstallString
            }
        }
    }
}

$installScript = Join-Path $PackageDirectory 'install.ps1'
$uninstallScript = Join-Path $PackageDirectory 'uninstall.ps1'
$msi = @(Get-ChildItem -LiteralPath $PackageDirectory -Filter 'IisDark-*.msi' -File | Select-Object -First 1)
if ($msi.Count -ne 1) { throw 'MSI do pacote não encontrado.' }
$msiPath = $msi[0].FullName

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Execute este script em um PowerShell elevado.'
    }
    Require-EmptyState
    Note 'preState=clean'

    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installScript -MsiPath $msiPath -Shortcuts Both *> (Join-Path $EvidenceDirectory 'install-output.txt')
    $installExit = $LASTEXITCODE
    Note ("installExit=" + $installExit)
    if ($installExit -ne 0) { throw 'install.ps1 falhou.' }

    $installDir = Join-Path $env:ProgramFiles 'IisDark'
    $launcher = Join-Path $installDir 'IisDark.Launcher.exe'
    $hook = Join-Path $installDir 'hook\IisDark.Hook.dll'
    $gacCopies = @(Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'Microsoft.NET\assembly') -Recurse -Filter 'IisDark.Hook.dll' -ErrorAction SilentlyContinue)
    $arp = @(Get-ArpEntry)
    Note ("launcherExists=" + (Test-Path -LiteralPath $launcher))
    Note ("hookCopyExists=" + (Test-Path -LiteralPath $hook))
    Note ("gacHookCopies=" + $gacCopies.Count)
    Note ("arpEntries=" + $arp.Count)
    if (-not (Test-Path -LiteralPath $launcher) -or -not (Test-Path -LiteralPath $hook) -or $gacCopies.Count -eq 0 -or $arp.Count -ne 1) {
        throw 'Verificação pós-instalação falhou.'
    }
    Note ("arpVersion=" + $arp[0].Version)
    Note ("installedHookSha256=" + (Get-FileHash -LiteralPath $hook -Algorithm SHA256).Hash)
    Note ("gacHookSha256=" + (Get-FileHash -LiteralPath $gacCopies[0].FullName -Algorithm SHA256).Hash)
    $shortcutName = 'Internet Information Services (IIS) Manager - Dark Mode.lnk'
    $startMenuFolder = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'IisDark'
    $startMenuShortcut = Join-Path $startMenuFolder $shortcutName
    $desktopShortcut = Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) $shortcutName
    $shortcutShell = New-Object -ComObject WScript.Shell
    $startMenuShortcutExists = Test-Path -LiteralPath $startMenuShortcut
    $desktopShortcutExists = Test-Path -LiteralPath $desktopShortcut
    $startMenuTargetOk = $false
    $desktopTargetOk = $false
    if ($startMenuShortcutExists) { $startMenuTargetOk = ($shortcutShell.CreateShortcut($startMenuShortcut).TargetPath -eq $launcher) }
    if ($desktopShortcutExists) { $desktopTargetOk = ($shortcutShell.CreateShortcut($desktopShortcut).TargetPath -eq $launcher) }
    Note ("startMenuShortcut=" + $startMenuShortcutExists)
    Note ("desktopShortcut=" + $desktopShortcutExists)
    Note ("startMenuTargetOk=" + $startMenuTargetOk)
    Note ("desktopTargetOk=" + $desktopTargetOk)
    if (-not $startMenuShortcutExists -or -not $desktopShortcutExists -or -not $startMenuTargetOk -or -not $desktopTargetOk) {
        throw 'Atalhos do Menu Iniciar/Desktop ausentes ou com alvo incorreto.'
    }
    & icacls.exe $installDir *> (Join-Path $EvidenceDirectory 'install-acl.txt')
    Note ("aclExit=" + $LASTEXITCODE)

    $logsDirectory = Join-Path $env:LOCALAPPDATA 'IisDark\Logs'
    if (-not (Test-Path -LiteralPath $logsDirectory)) {
        New-Item -ItemType Directory -Path $logsDirectory -Force | Out-Null
    }
    $startedAt = Get-Date
    Remove-Item -Path 'Env:IISDARK_CONTROL_BRIDGE','Env:IISDARK_VISUAL_TRIGGER' -ErrorAction SilentlyContinue
    foreach ($name in @('IISDARK_TEST_MODE', 'IISDARK_TEST_LOG_DIR')) {
        Remove-Item -Path ("Env:" + $name) -ErrorAction SilentlyContinue
    }
    $launcherProcess = Start-Process -FilePath $launcher -WindowStyle Hidden -PassThru
    if (-not $launcherProcess.WaitForExit(30000)) {
        try { $launcherProcess.Kill() } catch { }
        throw 'O Launcher instalado não saiu após iniciar o alvo.'
    }
    $launcherExit = $launcherProcess.ExitCode
    Note ("launcherExit=" + $launcherExit)
    if ($launcherExit -ne 0) { throw 'O Launcher instalado retornou código de erro.' }

    $deadline = (Get-Date).AddSeconds(30)
    $inet = $null
    do {
        Start-Sleep -Milliseconds 300
        $inet = Get-Process InetMgr -ErrorAction SilentlyContinue | Select-Object -First 1
    } while ((Get-Date) -lt $deadline -and ($null -eq $inet -or $inet.MainWindowHandle -eq [IntPtr]::Zero))
    if ($null -eq $inet -or $inet.MainWindowHandle -eq [IntPtr]::Zero) {
        throw 'InetMgr não apareceu com janela principal.'
    }
    Note ("inetPid=" + $inet.Id)
    Note ("inetTitle=" + $inet.MainWindowTitle)
    Start-Sleep -Seconds 3
    $inet.Refresh()
    Note ("inetTitleAfterTheme=" + $inet.MainWindowTitle)
    if ($inet.MainWindowTitle -ne 'Internet Information Services (IIS) Manager - Dark Mode') {
        throw 'O título da janela do IIS não recebeu o sufixo "- Dark Mode".'
    }

    $launcherLog = Get-ChildItem -LiteralPath $logsDirectory -Filter 'launcher-*.log' -ErrorAction SilentlyContinue |
        Where-Object { $_.LastWriteTime -ge $startedAt.AddSeconds(-2) } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $hookLog = Join-Path $logsDirectory ("hook-{0}.log" -f $inet.Id)
    if ($null -eq $launcherLog) { throw 'Log do Launcher instalado não encontrado.' }
    if (-not (Test-Path -LiteralPath $hookLog)) { throw 'Log do Hook não encontrado para o PID do InetMgr.' }
    $launcherText = Get-Content -LiteralPath $launcherLog.FullName -Encoding UTF8
    $preflight = @($launcherText | Where-Object { $_ -match 'event=hook-preflight' } | Select-Object -Last 1)
    $launched = @($launcherText | Where-Object { $_ -match 'event=launched' } | Select-Object -Last 1)
    $preflightAvailable = (($preflight -join '') -match 'available=True')
    $preflightResolvedGac = (($preflight -join '') -match 'resolvedLocation="[^"]*GAC_64[^"]*IisDark\.Hook')
    $launchedThemeEnabled = (($launched -join '') -match 'themeEnabled=True')
    Note ("preflightAvailable=" + $preflightAvailable)
    Note ("preflightResolvedGac=" + $preflightResolvedGac)
    Note ("launchedThemeEnabled=" + $launchedThemeEnabled)
    $hookText = Get-Content -LiteralPath $hookLog -Encoding UTF8 -TotalCount 20
    $hookDomainInitialized = @($hookText | Where-Object { $_ -match 'event=domain-initialized' }).Count -gt 0
    $hookMonitorStarted = @($hookText | Where-Object { $_ -match 'event=window-monitor-started' }).Count -gt 0
    $hookBridgeStarted = @($hookText | Where-Object { $_ -match 'event=control-bridge-started' }).Count -gt 0
    Note ("hookDomainInitialized=" + $hookDomainInitialized)
    Note ("hookMonitorStarted=" + $hookMonitorStarted)
    Note ("hookBridgeStarted=" + $hookBridgeStarted)
    if (-not $preflightAvailable -or -not $preflightResolvedGac -or -not $launchedThemeEnabled -or -not $hookDomainInitialized -or -not $hookMonitorStarted -or -not $hookBridgeStarted) {
        throw 'Os logs não confirmam preflight/launch com tema.'
    }

    if (-not ('IisDarkAcceptanceNative' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class IisDarkAcceptanceNative {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out RECT rectangle);
    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
'@
    }
    Add-Type -AssemblyName System.Drawing
    $rectangle = New-Object IisDarkAcceptanceNative+RECT
    if (-not [IisDarkAcceptanceNative]::GetWindowRect($inet.MainWindowHandle, [ref]$rectangle)) {
        throw 'GetWindowRect falhou.'
    }
    $width = $rectangle.Right - $rectangle.Left
    $height = $rectangle.Bottom - $rectangle.Top
    $screenshot = Join-Path $EvidenceDirectory 'installed-launcher-window.png'
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $hdc = $graphics.GetHdc()
            try {
                $captured = [IisDarkAcceptanceNative]::PrintWindow($inet.MainWindowHandle, $hdc, 2)
            }
            finally {
                $graphics.ReleaseHdc($hdc)
            }
        }
        finally {
            $graphics.Dispose()
        }
        $bitmap.Save($screenshot, [System.Drawing.Imaging.ImageFormat]::Png)
        $sum = 0.0
        $samples = 0
        $bright = 0
        for ($y = 0; $y -lt $height; $y += 8) {
            for ($x = 0; $x -lt $width; $x += 8) {
                $color = $bitmap.GetPixel($x, $y)
                $luma = ($color.R + $color.G + $color.B) / 3.0
                $sum += $luma
                $samples++
                if ($luma -ge 180) { $bright++ }
            }
        }
    }
    finally {
        $bitmap.Dispose()
    }
    Note ("captureWidth=" + $width)
    Note ("captureHeight=" + $height)
    Note ("captureMeanLuma=" + [math]::Round($sum / $samples, 2))
    Note ("captureBrightFraction=" + [math]::Round($bright / $samples, 4))
    Note ("captureFile=" + $screenshot)
    if (($sum / $samples) -ge 100) { throw 'A captura não parece escura (mean >= 100).' }

    try { $inet.CloseMainWindow() | Out-Null } catch { }
    if (-not $inet.WaitForExit(10000)) {
        try { $inet.Kill() } catch { }
    }
    Start-Sleep -Seconds 1
    $inetClosed = (@(Get-Process InetMgr -ErrorAction SilentlyContinue).Count -eq 0)
    Note ("inetClosed=" + $inetClosed)
    if (-not $inetClosed) { throw 'O InetMgr não fechou.' }

    if (-not $KeepInstalled) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $uninstallScript *> (Join-Path $EvidenceDirectory 'uninstall-output.txt')
        $uninstallExit = $LASTEXITCODE
        Note ("uninstallExit=" + $uninstallExit)
        if ($uninstallExit -ne 0) { throw 'uninstall.ps1 falhou.' }
        $leftGac = @(Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'Microsoft.NET\assembly') -Recurse -Filter 'IisDark.Hook.dll' -ErrorAction SilentlyContinue)
        Note ("programFilesAfter=" + (Test-Path -LiteralPath $installDir))
        Note ("gacHooksAfter=" + $leftGac.Count)
        Note ("arpEntriesAfter=" + @(Get-ArpEntry).Count)
        Note ("startMenuShortcutAfter=" + (Test-Path -LiteralPath $startMenuShortcut))
        Note ("desktopShortcutAfter=" + (Test-Path -LiteralPath $desktopShortcut))
        Note ("startMenuFolderAfter=" + (Test-Path -LiteralPath $startMenuFolder))
        if ((Test-Path -LiteralPath $installDir) -or $leftGac.Count -ne 0 -or @(Get-ArpEntry).Count -ne 0 -or (Test-Path -LiteralPath $startMenuShortcut) -or (Test-Path -LiteralPath $desktopShortcut) -or (Test-Path -LiteralPath $startMenuFolder)) {
            throw 'Sobrou estado após a desinstalação.'
        }
    }

    Note 'RESULT=PASS'
    $exitCode = 0
}
catch {
    Note ("RESULT=FAIL error=" + $_.Exception.Message)
    $exitCode = 1
}
finally {
    Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'acceptance-summary.txt') -Value $summary -Encoding UTF8
}

exit $exitCode
