[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$launcherDirectory = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48'
$launcherPath = Join-Path $launcherDirectory 'IisDark.Launcher.exe'
$hookPath = Join-Path $launcherDirectory 'hook\IisDark.Hook.dll'
$inetMgrPath = Join-Path $env:windir 'System32\inetsrv\InetMgr.exe'
$artifactDirectory = Join-Path $root 'artifacts\phase-0.3'
$logDirectory = Join-Path $artifactDirectory 'logs'
$resultDirectory = Join-Path $artifactDirectory 'results'
$resultFile = Join-Path $resultDirectory 'acceptance.log'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'O aceite da Fase 0.3 precisa ser executado em uma sessão elevada.'
}

foreach ($required in @($launcherPath, $hookPath, $inetMgrPath)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Arquivo necessário não encontrado: $required"
    }
}

if (-not ('IisDarkAcceptanceWin32' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class IisDarkAcceptanceWin32
{
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
'@
}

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
$env:IISDARK_CONTROL_BRIDGE = 'late'

$hookInstalled = $false
$inetProcess = $null
$success = $false

try {
    Write-Result '= Fase 0.3: aceite da ponte de controles no IIS real ='
    Write-Result ("InetMgr: {0}" -f $inetMgrPath)
    Write-Result ("Launcher: {0}" -f $launcherPath)

    & (Join-Path $PSScriptRoot 'hook-gac.ps1') -Action Install -HookPath $hookPath
    $hookInstalled = $true

    $launcherProcess = Start-Process -FilePath $launcherPath -WorkingDirectory $launcherDirectory -WindowStyle Hidden -PassThru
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
    Write-Result ("Janela principal observada: hwnd={0} título='{1}'" -f $mainHwndHex, $inetProcess.MainWindowTitle)
    [uint32]$windowProcessId = 0
    $windowThreadId = [IisDarkAcceptanceWin32]::GetWindowThreadProcessId($mainHwnd, [ref]$windowProcessId)
    $hookLog = Join-Path $logDirectory ('hook-{0}.log' -f $inetProcess.Id)

    Wait-Until {
        (Test-Path -LiteralPath $hookLog) -and
        (@(Get-RunRecords $hookLog $launched.RunId | Where-Object {
            $_.event -eq 'window-created' -and $_.source -eq 'cbt' -and $_.hwnd -ieq $mainHwndHex
        }).Count -ge 1)
    } 15000 'O WH_CBT não registrou a criação da janela principal.'

    Wait-Until {
        (@(Get-RunRecords $hookLog $launched.RunId | Where-Object { $_.event -eq 'winevent-hook-installed' }).Count -ge 1)
    } 5000 'O hook de WinEvent não foi registrado.'

    Wait-Until {
        (@(Get-RunRecords $hookLog $launched.RunId | Where-Object {
            $_.event -eq 'window-classified' -and
            $_.hwnd -ieq $mainHwndHex -and
            $_.classification -eq 'winforms-control'
        }).Count -ge 1)
    } 10000 'A ponte não classificou a janela principal como Control.'

    $records = @(Get-RunRecords $hookLog $launched.RunId)
    $domainRecord = $records | Where-Object { $_.event -eq 'domain-initialized' } | Select-Object -First 1
    $mainCreated = $records | Where-Object { $_.event -eq 'window-created' -and $_.source -eq 'cbt' -and $_.hwnd -ieq $mainHwndHex } | Select-Object -First 1
    $mainTitleRecord = $records | Where-Object {
        ($_.event -eq 'window-created' -or $_.event -eq 'window-destroyed') -and
        $_.hwnd -ieq $mainHwndHex -and
        $_.title.Length -gt 0
    } | Select-Object -First 1
    $winEventInstalled = $records | Where-Object { $_.event -eq 'winevent-hook-installed' } | Select-Object -First 1
    $monitorStarted = @($records | Where-Object { $_.event -eq 'window-monitor-started' })
    $mainHooks = @($records | Where-Object { $_.event -eq 'thread-hook-installed' -and $_.threadId -eq $mainCreated.threadId -and $_.success -eq 'True' })
    $cbtChildren = @($records | Where-Object { $_.event -eq 'window-created' -and $_.source -eq 'cbt' -and $_.hwnd -ine $mainHwndHex })
    $winEvents = @($records | Where-Object { $_.event -eq 'window-created' -and $_.source -eq 'winevent' })
    $errors = @($records | Where-Object { $_.event -eq 'window-monitor-error' -or $_.event -eq 'hook-error' })
    $bridgeStarted = @($records | Where-Object { $_.event -eq 'control-bridge-started' })
    $bridgeErrors = @($records | Where-Object { $_.event -eq 'control-bridge-error' })
    $classifications = @($records | Where-Object { $_.event -eq 'window-classified' })
    $mainClassification = $classifications | Where-Object { $_.hwnd -ieq $mainHwndHex } | Select-Object -First 1
    $controlClassifications = @($classifications | Where-Object { $_.classification -eq 'winforms-control' })
    $childControlClassifications = @($controlClassifications | Where-Object { $_.isChild -eq 'True' })
    $bridgeMessageHooks = @($records | Where-Object { $_.event -eq 'control-message-hook-installed' -and $_.success -eq 'True' })
    $mainProbeInstalled = @($records | Where-Object { $_.event -eq 'control-probe-installed' -and $_.hwnd -ieq $mainHwndHex })

    Assert-Condition ($monitorStarted.Count -eq 1) ("O monitor deveria iniciar uma vez; iniciou {0}." -f $monitorStarted.Count)
    Assert-Condition ($winEventInstalled.success -eq 'True') ("WinEvent falhou: {0}" -f $winEventInstalled.win32Error)
    Assert-Condition ($winEventInstalled.outOfContext -eq 'True') 'O WinEvent precisa ser out-of-context.'
    Assert-Condition ($mainCreated.class.Length -gt 0) 'A classe da janela principal não foi registrada.'
    Assert-Condition ($null -ne $mainTitleRecord) 'O título da janela principal não foi registrado em nenhum evento.'
    Assert-Condition ($mainCreated.threadId -ne '0') 'O TID da janela principal não foi registrado.'
    Assert-Condition (
        ($mainCreated.PSObject.Properties.Name -contains 'parent') -and
        ($mainCreated.PSObject.Properties.Name -contains 'owner')
    ) 'Pai/owner da janela principal não foram registrados.'
    Assert-Condition ($mainHooks.Count -ge 1) 'Não há hook WH_CBT instalado para a thread da janela principal.'
    Assert-Condition ($cbtChildren.Count -ge 1) 'Nenhum controle filho foi registrado via WH_CBT.'
    Assert-Condition ($winEvents.Count -ge 1) 'Nenhum evento WinEvent de criação foi registrado.'
    Assert-Condition ($errors.Count -eq 0) ("Foram registrados {0} erros do monitor." -f $errors.Count)
    Assert-Condition ($bridgeStarted.Count -eq 1 -and $bridgeStarted[0].mode -eq 'late') 'A ponte tardia não foi iniciada exatamente uma vez.'
    Assert-Condition ($bridgeErrors.Count -eq 0) ("Foram registrados {0} erros da ponte." -f $bridgeErrors.Count)
    Assert-Condition ($null -ne $mainClassification) 'A janela principal não recebeu classificação de Control.'
    Assert-Condition ($mainClassification.classification -eq 'winforms-control') 'A janela principal não foi classificada como Control WinForms.'
    Assert-Condition ($mainClassification.ownerThreadId -eq $mainClassification.threadId) 'A classificação não rodou na thread dona.'
    Assert-Condition ($mainClassification.isChild -eq 'False') 'A janela principal não deveria ser filha.'
    Assert-Condition ($mainClassification.userPaint -eq 'True' -or $mainClassification.userPaint -eq 'False') 'UserPaint da janela principal não foi lido.'
    Assert-Condition ($controlClassifications.Count -ge 1) 'Nenhum Control WinForms foi encontrado.'
    Assert-Condition ($childControlClassifications.Count -ge 1) 'Nenhum Control filho foi classificado.'
    Assert-Condition ($bridgeMessageHooks.Count -ge 1) 'Nenhum hook WH_GETMESSAGE foi instalado.'
    Assert-Condition ($mainProbeInstalled.Count -ge 1 -and $mainProbeInstalled[0].success -eq 'True') 'A subclasse da janela principal não foi instalada.'

    Write-Result ("Monitor iniciado uma vez; WinEvent out-of-context instalado; erros={0}" -f $errors.Count)
    Write-Result ("Janela principal: hwnd={0} pid={1} threadId={2} class='{3}' title='{4}' parent={5} owner={6}" -f `
        $mainCreated.hwnd, $mainCreated.pid, $mainCreated.threadId, $mainCreated.class, $mainTitleRecord.title, $mainCreated.parent, $mainCreated.owner)
    Write-Result ("Thread: domínio={0} janela={1} registroCBT={2}" -f $domainRecord.nativeThreadId, $windowThreadId, $mainCreated.threadId)
    Write-Result ("Eventos: cbtChildren={0} winEventCreates={1}" -f $cbtChildren.Count, $winEvents.Count)
    Write-Result ("Ponte: mode={0} classifications={1} controls={2} childControls={3} messageHooks={4}" -f `
        $bridgeStarted[0].mode, $classifications.Count, $controlClassifications.Count, $childControlClassifications.Count, $bridgeMessageHooks.Count)
    Write-Result ("Control principal: type='{0}' ownerThread={1} userPaint={2}" -f `
        $mainClassification.controlType, $mainClassification.ownerThreadId, $mainClassification.userPaint)
    Assert-Condition ($windowThreadId.ToString() -eq $mainCreated.threadId) 'A thread dona da janela diverge do threadId registrado pelo Hook.'
    if ($domainRecord.nativeThreadId -eq $windowThreadId.ToString()) {
        Write-Result 'A thread de InitializeNewDomain é a mesma thread dona da janela principal neste IIS.'
    }
    else {
        Write-Result 'A thread de InitializeNewDomain difere da thread dona da janela neste IIS; o hook foi instalado pela descoberta.'
    }

    Stop-TestProcess $inetProcess
    Wait-Until {
        return (Get-Process InetMgr -ErrorAction SilentlyContinue | Where-Object { $_.Id -eq $launched.ProcessId }).Count -eq 0
    } 8000 'O InetMgr não terminou após o fechamento.'

    $finalRecords = @(Get-RunRecords $hookLog $launched.RunId)
    $mainDestroyed = @($finalRecords | Where-Object {
        $_.event -eq 'window-destroyed' -and $_.source -eq 'cbt' -and $_.hwnd -ieq $mainHwndHex
    })
    Assert-Condition ($mainDestroyed.Count -ge 1) 'O WH_CBT não registrou a destruição da janela principal.'
    $finalErrors = @($finalRecords | Where-Object { $_.event -eq 'window-monitor-error' -or $_.event -eq 'hook-error' })
    Assert-Condition ($finalErrors.Count -eq 0) 'Erros do monitor após o fechamento.'
    $monitorStopped = @($finalRecords | Where-Object { $_.event -eq 'window-monitor-stopped' })
    $threadHooksRemoved = @($finalRecords | Where-Object { $_.event -eq 'thread-hook-removed' })
    Assert-Condition ($monitorStopped.Count -eq 1) 'O monitor não registrou exatamente uma parada após o fechamento.'
    $finalInstalled = @($finalRecords | Where-Object { $_.event -eq 'thread-hook-installed' -and $_.success -eq 'True' })
    Assert-Condition ($finalInstalled.Count -ge 1) 'Nenhum hook de thread foi instalado.'
    foreach ($registration in $finalInstalled) {
        $okRemoval = @($threadHooksRemoved | Where-Object {
            $_.threadId -eq $registration.threadId -and $_.success -eq 'True'
        })
        Assert-Condition ($okRemoval.Count -ge 1) ("Hook da thread {0} não foi removido com sucesso." -f $registration.threadId)
    }
    $finalBridgeErrors = @($finalRecords | Where-Object { $_.event -eq 'control-bridge-error' })
    Assert-Condition ($finalBridgeErrors.Count -eq 0) 'Erros da ponte após o fechamento.'
    $bridgeStopped = @($finalRecords | Where-Object { $_.event -eq 'control-bridge-stopped' })
    Assert-Condition ($bridgeStopped.Count -eq 1) 'A ponte não registrou exatamente uma parada.'
    Assert-Condition ($bridgeStopped[0].callbackErrors -eq '0') 'A ponte registrou erros de callback.'
    Assert-Condition ($bridgeStopped[0].callbacksInFlight -eq '0') 'A ponte ainda tinha callback em voo.'
    Assert-Condition ($bridgeStopped[0].messageHooksRemaining -eq '0' -and $bridgeStopped[0].callWndHooksRemaining -eq '0') 'Hooks da ponte ficaram instalados.'
    Assert-Condition ($bridgeStopped[0].probesRemaining -eq '0') 'Probes da ponte ficaram pendentes.'
    $finalMessageHooksRemoved = @($finalRecords | Where-Object { $_.event -eq 'control-message-hook-removed' -and $_.success -eq 'True' })
    foreach ($registration in $bridgeMessageHooks) {
        $okRemoval = @($finalMessageHooksRemoved | Where-Object { $_.threadId -eq $registration.threadId })
        Assert-Condition ($okRemoval.Count -ge 1) ("Hook WH_GETMESSAGE da thread {0} não foi removido com sucesso." -f $registration.threadId)
    }
    $mainProbeSummary = @($finalRecords | Where-Object {
        $_.event -eq 'control-probe-summary' -and $_.hwnd -ieq $mainHwndHex
    }) | Select-Object -First 1
    Assert-Condition ($null -ne $mainProbeSummary) 'A janela principal não teve resumo de probe.'
    Assert-Condition ($mainProbeSummary.installReason -eq 'owner-message') 'A subclasse da janela principal não foi instalada por mensagem da thread dona.'
    Assert-Condition ($mainProbeSummary.installSuccess -eq 'True') 'A subclasse da janela principal falhou.'
    Assert-Condition ($mainProbeSummary.discoveryResult -eq 'control') 'O probe da janela principal não encontrou Control.'
    Assert-Condition ($mainProbeSummary.firstResolution -eq 'install') 'O Control da janela principal não foi resolvido na instalação tardia.'
    Write-Result ("Fechamento: window-destroyed CBT={0}; monitor-stopped={1}; thread-hook-removed={2}" -f `
        $mainDestroyed.Count, $monitorStopped.Count, $threadHooksRemoved.Count)
    Write-Result ("Ponte final: probe={0} messagesObserved={1} removedInNcDestroy={2} bridgeRemovedHooks={3}" -f `
        $mainProbeSummary.discoveryResult, $mainProbeSummary.messagesObserved, $mainProbeSummary.removedInNcDestroy, $finalMessageHooksRemoved.Count)

    $success = $true
    Write-Result 'ACEITE DA FASE 0.3 NO IIS REAL: PASSOU'
}
catch {
    Write-Result ("ERRO NO ACEITE: {0}" -f $_.Exception.Message)
    throw
}
finally {
    Stop-TestProcess $inetProcess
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
        Write-Result 'ACEITE DA FASE 0.3 NO IIS REAL: FALHOU'
    }
}

if (-not $success) {
    exit 1
}
