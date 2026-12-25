[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$launcherDirectory = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48'
$launcherPath = Join-Path $launcherDirectory 'IisDark.Launcher.exe'
$hookPath = Join-Path $launcherDirectory 'hook\IisDark.Hook.dll'
$inetMgrPath = Join-Path $env:windir 'System32\inetsrv\InetMgr.exe'
$artifactDirectory = Join-Path $root 'artifacts\phase-2'
$logDirectory = Join-Path $artifactDirectory 'logs'
$resultDirectory = Join-Path $artifactDirectory 'results'
$resultFile = Join-Path $resultDirectory 'acceptance.log'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'O aceite da Fase 2 precisa ser executado em uma sessão elevada.'
}

foreach ($required in @($launcherPath, $hookPath, $inetMgrPath)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Arquivo necessário não encontrado: $required"
    }
}

if (-not ('IisDarkAcceptanceWin32' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class IisDarkAcceptanceWin32
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxLength);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxLength);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowRectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out WindowRectangle rectangle);

    public static string WindowRectangleText(IntPtr hWnd)
    {
        WindowRectangle rectangle;
        if (!GetWindowRect(hWnd, out rectangle))
        {
            return "";
        }
        return string.Format(
            "{0},{1},{2},{3}",
            rectangle.Left,
            rectangle.Top,
            rectangle.Right,
            rectangle.Bottom);
    }

    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    public static IntPtr[] TopLevelWindows(int processId)
    {
        List<IntPtr> result = new List<IntPtr>();
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
        {
            uint owner;
            GetWindowThreadProcessId(hWnd, out owner);
            if (owner == unchecked((uint)processId))
            {
                result.Add(hWnd);
            }
            return true;
        }, IntPtr.Zero);
        return result.ToArray();
    }

    public static string WindowTitle(IntPtr hWnd)
    {
        StringBuilder text = new StringBuilder(512);
        GetWindowText(hWnd, text, text.Capacity);
        return text.ToString();
    }

    public static string WindowClass(IntPtr hWnd)
    {
        StringBuilder text = new StringBuilder(256);
        GetClassName(hWnd, text, text.Capacity);
        return text.ToString();
    }
}
'@
}

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

New-Item -ItemType Directory -Force -Path $logDirectory, $resultDirectory | Out-Null
Set-Content -LiteralPath $resultFile -Value '' -Encoding UTF8
Get-ChildItem -LiteralPath $logDirectory -Filter '*.log' -ErrorAction SilentlyContinue | Remove-Item -Force

function Write-Result([string]$Message) {
    $line = '[{0}] {1}' -f (Get-Date -Format 'o'), $Message
    Write-Host $line
    Add-Content -LiteralPath $resultFile -Value $line -Encoding UTF8
}

function Assert-Condition([bool]$Condition, [string]$Message) {
    if (-not $Condition) {
        throw $Message
    }
}

function Read-Records([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) {
        return @()
    }

    $records = @()
    foreach ($line in Get-Content -LiteralPath $Path) {
        $record = @{}
        foreach ($match in [regex]::Matches($line, '(\w+)=(?:"((?:\\.|[^"])*)"|(\S+))')) {
            if ($match.Groups[2].Success) {
                $value = $match.Groups[2].Value -replace '\\(.)', '$1'
            }
            else {
                $value = $match.Groups[3].Value
            }
            $record[$match.Groups[1].Value] = $value
        }
        if ($record.Count -gt 0) {
            $records += [pscustomobject]$record
        }
    }
    return $records
}

function Get-RunRecords([string]$Path, [string]$RunId) {
    return @(Read-Records $Path | Where-Object { $_.runId -eq $RunId })
}

function Wait-Until([scriptblock]$Condition, [int]$TimeoutMilliseconds, [string]$FailureMessage) {
    $deadline = (Get-Date).AddMilliseconds($TimeoutMilliseconds)
    while ((Get-Date) -lt $deadline) {
        if (& $Condition) {
            return
        }
        Start-Sleep -Milliseconds 200
    }
    throw $FailureMessage
}

function Click-UiaElement($Element, [IntPtr]$WindowHandle) {
    $rect = $Element.Current.BoundingRectangle
    Assert-Condition ($rect.Width -gt 0 -and $rect.Height -gt 0) 'O elemento de interface não tem retângulo clicável.'
    [void][IisDarkAcceptanceWin32]::SetForegroundWindow($WindowHandle)
    Start-Sleep -Milliseconds 250
    $x = [int]($rect.Left + ($rect.Width / 2))
    $y = [int]($rect.Top + ($rect.Height / 2))
    [void][IisDarkAcceptanceWin32]::SetCursorPos($x, $y)
    Start-Sleep -Milliseconds 100
    [IisDarkAcceptanceWin32]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    [IisDarkAcceptanceWin32]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 150
    [void][IisDarkAcceptanceWin32]::SetCursorPos(4, 4)
}

function Get-LauncherRecord([int]$LauncherProcessId) {
    $launcherLog = Join-Path $logDirectory ('launcher-{0}.log' -f $LauncherProcessId)
    Assert-Condition (Test-Path -LiteralPath $launcherLog) "Log do Launcher não encontrado: $launcherLog"
    $line = Get-Content -LiteralPath $launcherLog | Where-Object { $_ -match ' event=launched ' } | Select-Object -Last 1
    Assert-Condition ($null -ne $line) "Evento launched ausente em $launcherLog"
    return [pscustomobject]@{
        RunId = [regex]::Match($line, 'runId=([0-9a-f]{32})').Groups[1].Value
        ProcessId = [int][regex]::Match($line, '(?:^| )pid=(\d+)').Groups[1].Value
        ThemeEnabled = ([regex]::Match($line, 'themeEnabled=(True|False)').Groups[1].Value -eq 'True')
        PathVerified = ([regex]::Match($line, 'pathVerified=(True|False)').Groups[1].Value -eq 'True')
    }
}

function Wait-MainWindow($Process, [int]$TimeoutMilliseconds) {
    $deadline = (Get-Date).AddMilliseconds($TimeoutMilliseconds)
    while ((Get-Date) -lt $deadline) {
        $Process.Refresh()
        if ($Process.HasExited) {
            return $false
        }
        if ($Process.MainWindowHandle -ne [IntPtr]::Zero -and -not [string]::IsNullOrEmpty($Process.MainWindowTitle)) {
            return $true
        }
        Start-Sleep -Milliseconds 150
    }
    return $false
}

function Stop-TestProcess($Process) {
    if ($null -eq $Process) { return }
    try {
        $Process.Refresh()
        if ($Process.HasExited) { return }
        [void]$Process.CloseMainWindow()
        if (-not $Process.WaitForExit(7000)) {
            $Process.Kill()
            [void]$Process.WaitForExit(5000)
        }
    }
    catch {
        Write-Result ("Aviso ao encerrar PID {0}: {1}" -f $Process.Id, $_.Exception.Message)
    }
}

$existing = @(Get-Process InetMgr -ErrorAction SilentlyContinue)
if ($existing.Count -gt 0) {
    throw ('Feche o IIS Manager antes do aceite. Processos encontrados: ' + (($existing | ForEach-Object { $_.Id }) -join ', '))
}

$existingGac = @(Get-ChildItem (Join-Path $env:windir 'Microsoft.NET\assembly') -Recurse -Directory -Filter 'IisDark.Hook' -ErrorAction SilentlyContinue)
if ($existingGac.Count -gt 0) {
    throw 'Já existe um IisDark.Hook no GAC. Remova-o antes de executar este aceite.'
}

if (Test-Path Env:APPDOMAIN_MANAGER_ASM) { Remove-Item Env:APPDOMAIN_MANAGER_ASM }
if (Test-Path Env:APPDOMAIN_MANAGER_TYPE) { Remove-Item Env:APPDOMAIN_MANAGER_TYPE }
$env:IISDARK_TEST_MODE = '1'
$env:IISDARK_TEST_LOG_DIR = $logDirectory
$env:IISDARK_CONTROL_BRIDGE = 'visual'
$env:IISDARK_VISUAL_TRIGGER = 'combined'

$framesDirectory = Join-Path $artifactDirectory 'frames'
if (Test-Path -LiteralPath $framesDirectory) {
    Remove-Item -LiteralPath $framesDirectory -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $framesDirectory | Out-Null

$captureScript = Join-Path $PSScriptRoot 'capture-screen.ps1'
$recorder = $null
$hookInstalled = $false
$inetProcess = $null
$success = $false

try {
    Write-Result '= Fase 2: controles complexos no IIS (Home, Sites, Application Pools e dialogo Add Application Pool) ='
    Write-Result ("InetMgr: {0}" -f $inetMgrPath)
    Write-Result ("Launcher: {0}" -f $launcherPath)

    & (Join-Path $PSScriptRoot 'hook-gac.ps1') -Action Install -HookPath $hookPath
    $hookInstalled = $true

    $recorder = Start-Process -FilePath powershell.exe -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $captureScript,
        '-OutDir', $framesDirectory, '-DurationMilliseconds', '25000', '-IntervalMilliseconds', '50'
    ) -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 500

    $launcherStartInfo = New-Object System.Diagnostics.ProcessStartInfo
    $launcherStartInfo.FileName = $launcherPath
    $launcherStartInfo.WorkingDirectory = $launcherDirectory
    $launcherStartInfo.UseShellExecute = $false
    $launcherStartInfo.CreateNoWindow = $true
    $launcherProcess = [System.Diagnostics.Process]::Start($launcherStartInfo)
    Assert-Condition ($null -ne $launcherProcess) 'Não foi possível iniciar o Launcher.'
    Assert-Condition ($launcherProcess.WaitForExit(15000)) 'O Launcher não terminou em 15 s.'
    $launcherProcess.WaitForExit()
    $launched = Get-LauncherRecord $launcherProcess.Id
    Assert-Condition ($launcherProcess.ExitCode -eq 0) ("Exit code do Launcher: {0}" -f $launcherProcess.ExitCode)
    Assert-Condition $launched.PathVerified 'O Launcher não confirmou o caminho do processo iniciado.'
    Assert-Condition $launched.ThemeEnabled 'O Launcher não habilitou o Hook.'

    $inetProcess = Get-Process -Id $launched.ProcessId -ErrorAction Stop
    Assert-Condition ($inetProcess.Path -ieq $inetMgrPath) ("Processo inesperado: {0}" -f $inetProcess.Path)
    Assert-Condition (Wait-MainWindow $inetProcess 20000) 'A janela principal do IIS Manager não apareceu em 20 s.'
    $mainHwnd = $inetProcess.MainWindowHandle
    $mainHwndHex = '0x' + $mainHwnd.ToInt64().ToString('X')
    $hookLog = Join-Path $logDirectory ('hook-{0}.log' -f $inetProcess.Id)
    Write-Result ("Janela principal observada: hwnd={0} título='{1}'" -f $mainHwndHex, $inetProcess.MainWindowTitle)
    Write-Result ("Retângulo da janela principal: {0}" -f [IisDarkAcceptanceWin32]::WindowRectangleText($mainHwnd))

    Wait-Until {
        (Test-Path -LiteralPath $hookLog) -and
        (@(Get-RunRecords $hookLog $launched.RunId | Where-Object {
            $_.event -eq 'visual-subclass-installed' -and
            $_.hwnd -ieq $mainHwndHex -and
            $_.success -eq 'True'
        }).Count -ge 1)
    } 10000 'A subclasse visual da janela principal não foi instalada.'

    Start-Sleep -Milliseconds 2000

    $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($mainHwnd)
    $script:viewSitesElement = $null
    Wait-Until {
        $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($mainHwnd)
        $script:viewSitesElement = $mainElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty,
                'View Sites')))
        return ($null -ne $script:viewSitesElement)
    } 5000 'O link View Sites nao apareceu.'
    Click-UiaElement $script:viewSitesElement $mainHwnd

    $script:addWebsiteElement = $null
    Wait-Until {
        $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($mainHwnd)
        $script:addWebsiteElement = $mainElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty,
                'Add Website...')))
        return ($null -ne $script:addWebsiteElement)
    } 6000 'A pagina Sites nao abriu (Add Website... ausente).'
    Write-Result 'Sites: pagina aberta; Add Website... presente.'
    Start-Sleep -Milliseconds 700

    $script:serverElement = $null
    Wait-Until {
        $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($mainHwnd)
        $script:serverElement = $mainElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty,
                $env:COMPUTERNAME)))
        return ($null -ne $script:serverElement)
    } 5000 'O no do servidor nao apareceu para voltar a Home.'
    Click-UiaElement $script:serverElement $mainHwnd
    Start-Sleep -Milliseconds 800

    $script:viewPoolsElement = $null
    Wait-Until {
        $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($mainHwnd)
        $script:viewPoolsElement = $mainElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty,
                'View Application Pools')))
        return ($null -ne $script:viewPoolsElement)
    } 5000 'O link View Application Pools nao apareceu depois de voltar a Home.'
    Click-UiaElement $script:viewPoolsElement $mainHwnd
    Start-Sleep -Milliseconds 700

    $script:addPoolElement = $null
    Wait-Until {
        $mainElement = [System.Windows.Automation.AutomationElement]::FromHandle($mainHwnd)
        $script:addPoolElement = $mainElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty,
                'Add Application Pool...')))
        return ($null -ne $script:addPoolElement)
    } 6000 'O link Add Application Pool... nao apareceu depois de Sites.'
    Assert-Condition ($null -ne $script:addPoolElement) 'O link Add Application Pool... não apareceu.'
    Write-Result "Navegação: Actions -> Application Pools -> Add Application Pool..."
    $dialogWindowsBefore = @(
        [IisDarkAcceptanceWin32]::TopLevelWindows($inetProcess.Id) |
            ForEach-Object { $_.ToInt64() })
    Click-UiaElement $script:addPoolElement $mainHwnd

    $script:aboutDialogHwnd = [IntPtr]::Zero
    try {
        Wait-Until {
            foreach ($candidate in [IisDarkAcceptanceWin32]::TopLevelWindows($inetProcess.Id)) {
                if ($candidate -ne $mainHwnd -and
                    [IisDarkAcceptanceWin32]::IsWindowVisible($candidate) -and
                    ($dialogWindowsBefore -notcontains $candidate.ToInt64())) {
                    $candidateTitle = [IisDarkAcceptanceWin32]::WindowTitle($candidate)
                    if (-not [string]::IsNullOrWhiteSpace($candidateTitle)) {
                        $script:aboutDialogHwnd = $candidate
                        return $true
                    }
                }
            }
            return $false
        } 5000 'A janela do diálogo Add Application Pool não apareceu.'
    }
    catch {
        foreach ($windowHandle in [IisDarkAcceptanceWin32]::TopLevelWindows($inetProcess.Id)) {
            Write-Result ("Janela top-level do IIS: hwnd=0x{0} visível={1} título='{2}' classe='{3}'" -f `
                $windowHandle.ToInt64().ToString('X'), `
                [IisDarkAcceptanceWin32]::IsWindowVisible($windowHandle), `
                [IisDarkAcceptanceWin32]::WindowTitle($windowHandle), `
                [IisDarkAcceptanceWin32]::WindowClass($windowHandle))
        }
        throw
    }

    $aboutDialogHwnd = $script:aboutDialogHwnd
    $aboutDialogHwndHex = '0x' + $aboutDialogHwnd.ToInt64().ToString('X')
    $aboutDialogTitle = [IisDarkAcceptanceWin32]::WindowTitle($aboutDialogHwnd)
    $aboutDialogClass = [IisDarkAcceptanceWin32]::WindowClass($aboutDialogHwnd)
    Write-Result ("Diálogo IIS observado: hwnd={0} título='{1}' classe='{2}'" -f $aboutDialogHwndHex, $aboutDialogTitle, $aboutDialogClass)
    Write-Result ("Retângulo do diálogo: {0}" -f [IisDarkAcceptanceWin32]::WindowRectangleText($aboutDialogHwnd))

    Wait-Until {
        (Test-Path -LiteralPath $hookLog) -and
        (@(Get-RunRecords $hookLog $launched.RunId | Where-Object {
            $_.event -eq 'visual-subclass-installed' -and
            $_.hwnd -ieq $aboutDialogHwndHex -and
            $_.success -eq 'True'
        }).Count -ge 1)
    } 6000 'A subclasse visual do diálogo IIS não foi instalada.'
    Start-Sleep -Milliseconds 900

    [void][IisDarkAcceptanceWin32]::PostMessage(
        $aboutDialogHwnd,
        0x0010,
        [IntPtr]::Zero,
        [IntPtr]::Zero)
    Wait-Until {
        -not [IisDarkAcceptanceWin32]::IsWindow($aboutDialogHwnd)
    } 5000 'O diálogo IIS não fechou.'

    Wait-Until {
        (Test-Path -LiteralPath $hookLog) -and
        (@(Get-RunRecords $hookLog $launched.RunId | Where-Object {
            $_.event -eq 'visual-summary' -and $_.hwnd -ieq $aboutDialogHwndHex
        }).Count -ge 1)
    } 6000 'O resumo visual do diálogo IIS não apareceu.'
    Start-Sleep -Milliseconds 500

    Stop-TestProcess $inetProcess
    Wait-Until {
        return (Get-Process InetMgr -ErrorAction SilentlyContinue | Where-Object { $_.Id -eq $launched.ProcessId }).Count -eq 0
    } 8000 'O InetMgr não terminou após o fechamento.'

    if ($recorder -ne $null -and -not $recorder.HasExited) {
        Assert-Condition ($recorder.WaitForExit(30000)) 'A captura de tela não terminou em 30 s.'
    }

    $records = @(Get-RunRecords $hookLog $launched.RunId)
    $started = @($records | Where-Object { $_.event -eq 'control-bridge-started' })
    $errors = @($records | Where-Object {
        $_.event -eq 'control-bridge-error' -or
        $_.event -eq 'window-monitor-error' -or
        $_.event -eq 'hook-error'
    })
    Assert-Condition ($started.Count -eq 1 -and $started[0].mode -eq 'visual') 'A prova visual não foi iniciada exatamente uma vez.'
    Assert-Condition ($started[0].visualTrigger -eq 'combined') 'O gatilho visual não era combined.'
    Assert-Condition ($errors.Count -eq 0) ("Erros da prova visual: {0}" -f $errors.Count)

    $mainSummary = @($records | Where-Object {
        $_.event -eq 'visual-summary' -and $_.hwnd -ieq $mainHwndHex
    }) | Select-Object -First 1
    Assert-Condition ($null -ne $mainSummary) 'A janela principal não teve resumo visual.'
    Assert-Condition ($mainSummary.subclassInstalled -eq 'True') 'A subclasse da janela principal não ficou instalada.'
    Assert-Condition ($mainSummary.themeApplied -eq 'True') 'O tema não foi aplicado à janela principal.'
    Assert-Condition ($mainSummary.firstPaintBeforeTheme -eq 'False') 'A janela principal foi pintada antes do tema.'
    Assert-Condition ($mainSummary.firstEraseBeforeTheme -eq 'False') 'O primeiro erase ocorreu antes do tema.'
    Assert-Condition ($mainSummary.themeFirstAppliedMessage -eq 'WM_NCCREATE') 'O primeiro ponto de tema não foi WM_NCCREATE.'
    Assert-Condition ($mainSummary.sawNcCreate -eq 'True' -and $mainSummary.sawCreate -eq 'True') 'NCCREATE/CREATE não foram observados.'
    Assert-Condition ($mainSummary.sawShowWindow -eq 'True' -and $mainSummary.sawEraseBkgnd -eq 'True') 'SHOWWINDOW/ERASEBKGND não foram observados.'
    Assert-Condition ([int]$mainSummary.themeTreeSize -gt 1) 'A árvore temática não incluiu controles filhos.'

    $aboutSummary = @($records | Where-Object {
        $_.event -eq 'visual-summary' -and $_.hwnd -ieq $aboutDialogHwndHex
    }) | Select-Object -First 1
    Assert-Condition ($null -ne $aboutSummary) 'O diálogo IIS não teve resumo visual.'
    Assert-Condition ($aboutSummary.subclassInstalled -eq 'True') 'A subclasse do diálogo IIS não ficou instalada.'
    Assert-Condition ($aboutSummary.themeApplied -eq 'True') 'O tema não foi aplicado ao diálogo IIS.'
    Assert-Condition ($aboutSummary.firstPaintBeforeTheme -eq 'False') 'O diálogo IIS foi pintado antes do tema.'
    Assert-Condition ($aboutSummary.firstEraseBeforeTheme -eq 'False') 'O primeiro erase do diálogo IIS ocorreu antes do tema.'
    Assert-Condition ($aboutSummary.sawNcCreate -eq 'True' -and $aboutSummary.sawCreate -eq 'True') 'NCCREATE/CREATE não foram observados no diálogo IIS.'

    $stopped = @($records | Where-Object { $_.event -eq 'control-bridge-stopped' })
    Assert-Condition ($stopped.Count -eq 1) 'A prova visual não registrou uma parada.'
    Assert-Condition ($stopped[0].callbackErrors -eq '0') 'A prova visual teve erro de callback.'
    Assert-Condition ($stopped[0].callbacksInFlight -eq '0') 'A prova visual terminou com callback em voo.'
    Assert-Condition ($stopped[0].visualStatesRemaining -eq '0') 'Ficaram estados visuais pendentes.'
    Assert-Condition ($stopped[0].callWndHooksRemaining -eq '0' -and $stopped[0].messageHooksRemaining -eq '0') 'Ficaram hooks da prova visual.'

    $visualStateCount = @($records | Where-Object { $_.event -eq 'visual-summary' }).Count
    Write-Result ("Visual principal: controlType='{0}' temaEm='{1}' árvore={2} mensagens={3} pinturas={4} removeuNcDestroy={5}" -f `
        $mainSummary.controlType, $mainSummary.themeFirstAppliedMessage, $mainSummary.themeTreeSize, `
        $mainSummary.messagesObserved, $mainSummary.paintCount, $mainSummary.removedInNcDestroy)
    Write-Result ("Visual geral: estados={0} temasAplicados={1} controlesTematizados={2} primeiraPinturaAntesDoTema={3}" -f `
        $visualStateCount, $stopped[0].visualThemesApplied, $stopped[0].visualControlsThemed, $stopped[0].visualFirstPaintBeforeTheme)
    Write-Result ("Visual diálogo IIS: controlType='{0}' temaEm='{1}' árvore={2} mensagens={3} pinturas={4}" -f `
        $aboutSummary.controlType, $aboutSummary.themeFirstAppliedMessage, $aboutSummary.themeTreeSize, `
        $aboutSummary.messagesObserved, $aboutSummary.paintCount)

    $frameCsv = Join-Path $framesDirectory 'frames.csv'
    Assert-Condition (Test-Path -LiteralPath $frameCsv) 'A captura não gravou frames.csv.'
    $frames = @(Import-Csv -LiteralPath $frameCsv)
    Assert-Condition ($frames.Count -gt 0) 'A captura não gravou quadros.'
    $maxBright = ($frames | Measure-Object -Property brightFraction -Maximum).Maximum
    $maxLuma = ($frames | Measure-Object -Property meanLuma -Maximum).Maximum
    Write-Result ("Captura: quadros={0} maxBrightFraction={1} maxMeanLuma={2}" -f $frames.Count, $maxBright, $maxLuma)

    $success = $true
    Write-Result 'ACEITE DA FASE 2 NO IIS REAL: PASSOU'
}
catch {
    Write-Result ("ERRO NO ACEITE: {0}" -f $_.Exception.Message)
    throw
}
finally {
    Stop-TestProcess $inetProcess
    if ($recorder -ne $null) {
        try {
            if (-not $recorder.HasExited) {
                if (-not $recorder.WaitForExit(30000)) {
                    $recorder.Kill()
                }
            }
        }
        catch {
            Write-Result ("Aviso ao encerrar a captura: {0}" -f $_.Exception.Message)
        }
    }
    if ($hookInstalled) {
        try {
            & (Join-Path $PSScriptRoot 'hook-gac.ps1') -Action Remove -HookPath $hookPath
            Write-Result 'Limpeza: Hook removido do GAC.'
        }
        catch {
            Write-Result ("ERRO DE LIMPEZA: remova o Hook do GAC manualmente: {0}" -f $_.Exception.Message)
        }
    }
    if (-not $success) {
        Write-Result 'ACEITE DA FASE 2 NO IIS REAL: FALHOU'
    }
}

if (-not $success) {
    exit 1
}
