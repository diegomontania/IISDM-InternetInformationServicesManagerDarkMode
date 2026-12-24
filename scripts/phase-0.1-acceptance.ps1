[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$launcherDirectory = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48'
$launcherPath = Join-Path $launcherDirectory 'IisDark.Launcher.exe'
$hookPath = Join-Path $launcherDirectory 'hook\IisDark.Hook.dll'
$inetMgrPath = Join-Path $env:windir 'System32\inetsrv\InetMgr.exe'
$artifactDirectory = Join-Path $root 'artifacts\phase-0.1'
$logDirectory = Join-Path $artifactDirectory 'logs'
$resultDirectory = Join-Path $artifactDirectory 'results'
$resultFile = Join-Path $resultDirectory 'acceptance.log'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'O aceite da Fase 0.1 precisa ser executado em uma sessão elevada.'
}

foreach ($required in @($launcherPath, $hookPath, $inetMgrPath)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Arquivo necessário não encontrado: $required"
    }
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

function Get-LauncherLogPath([int]$LauncherProcessId) {
    return (Join-Path $logDirectory ('launcher-{0}.log' -f $LauncherProcessId))
}

function Get-LaunchedRecord([int]$LauncherProcessId) {
    $log = Get-LauncherLogPath $LauncherProcessId
    Assert-Condition (Test-Path -LiteralPath $log) "Log do Launcher não encontrado: $log"
    $line = Get-Content -LiteralPath $log | Where-Object { $_ -match ' event=launched ' } | Select-Object -Last 1
    Assert-Condition ($null -ne $line) "Evento launched ausente em $log"

    $runId = [regex]::Match($line, 'runId=([0-9a-f]{32})').Groups[1].Value
    $pidMatch = [regex]::Match($line, '(?:^| )pid=(\d+)')
    $themeMatch = [regex]::Match($line, 'themeEnabled=(True|False)')
    $pathMatch = [regex]::Match($line, 'pathVerified=(True|False)')
    return [pscustomobject]@{
        RunId = $runId
        ProcessId = [int]$pidMatch.Groups[1].Value
        ThemeEnabled = ($themeMatch.Groups[1].Value -eq 'True')
        PathVerified = ($pathMatch.Groups[1].Value -eq 'True')
        Line = $line
    }
}

function Get-HookLogPath([int]$TargetProcessId) {
    return (Join-Path $logDirectory ('hook-{0}.log' -f $TargetProcessId))
}

function Wait-MainWindow($Process, [int]$TimeoutMilliseconds) {
    $deadline = (Get-Date).AddMilliseconds($TimeoutMilliseconds)
    while ((Get-Date) -lt $deadline) {
        $Process.Refresh()
        if ($Process.HasExited) {
            return $false
        }
        if ($Process.MainWindowHandle -ne [IntPtr]::Zero) {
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
        if (-not $Process.WaitForExit(5000)) {
            $Process.Kill()
            [void]$Process.WaitForExit(5000)
        }
    }
    catch {
        Write-Result ("Aviso ao encerrar PID {0}: {1}" -f $Process.Id, $_.Exception.Message)
    }
}

function Start-LauncherAndRead([string[]]$Arguments, [string]$Label) {
    $params = @{
        FilePath = $launcherPath
        WorkingDirectory = $launcherDirectory
        WindowStyle = 'Hidden'
        PassThru = $true
    }
    if ($Arguments.Count -gt 0) {
        $params['ArgumentList'] = $Arguments
    }

    $launcherProcess = Start-Process @params
    if (-not $launcherProcess.WaitForExit(15000)) {
        throw "O Launcher não terminou em 15 s (PID $($launcherProcess.Id))."
    }
    $launcherProcess.WaitForExit()
    $record = Get-LaunchedRecord $launcherProcess.Id
    Write-Result ("[{0}] Launcher PID={1} exit={2} runId={3} targetPid={4} themeEnabled={5} pathVerified={6}" -f `
        $Label, $launcherProcess.Id, $launcherProcess.ExitCode, $record.RunId, $record.ProcessId, `
        $record.ThemeEnabled, $record.PathVerified)
    return [pscustomobject]@{
        LauncherExitCode = $launcherProcess.ExitCode
        Record = $record
    }
}

$existing = @(Get-Process InetMgr -ErrorAction SilentlyContinue)
if ($existing.Count -gt 0) {
    throw ('Feche o IIS Manager antes do aceite. Processos encontrados: ' + (($existing | ForEach-Object { $_.Id }) -join ', '))
}

$existingGac = @(Get-ChildItem (Join-Path $env:windir 'Microsoft.NET\assembly') -Recurse -Directory -Filter 'IisDark.Hook' -ErrorAction SilentlyContinue)
if ($existingGac.Count -gt 0) {
    throw 'Já existe um IisDark.Hook no GAC. Remova-o antes de executar este aceite para não alterar uma instalação anterior.'
}

if (Test-Path Env:APPDOMAIN_MANAGER_ASM) { Remove-Item Env:APPDOMAIN_MANAGER_ASM }
if (Test-Path Env:APPDOMAIN_MANAGER_TYPE) { Remove-Item Env:APPDOMAIN_MANAGER_TYPE }
$env:IISDARK_TEST_MODE = '1'
$env:IISDARK_TEST_LOG_DIR = $logDirectory

$hookInstalled = $false
$startedProcesses = New-Object System.Collections.ArrayList
$success = $false

try {
    Write-Result '= Fase 0.1: aceite no IIS Manager real ='
    Write-Result ("InetMgr: {0}" -f $inetMgrPath)
    Write-Result ("Launcher: {0}" -f $launcherPath)
    Write-Result ("Hook: {0}" -f $hookPath)

    & (Join-Path $PSScriptRoot 'hook-gac.ps1') -Action Install -HookPath $hookPath
    $hookInstalled = $true
    Write-Result 'Hook instalado temporariamente no GAC.'

    # 1. Launcher com tema.
    $run = Start-LauncherAndRead -Arguments @() -Label 'theme'
    Assert-Condition ($run.LauncherExitCode -eq 0) ("Exit code do Launcher com tema: {0}" -f $run.LauncherExitCode)
    Assert-Condition $run.Record.PathVerified 'O Launcher não confirmou o caminho do processo iniciado.'
    Assert-Condition $run.Record.ThemeEnabled 'O Launcher não habilitou o Hook.'
    $themeProcess = Get-Process -Id $run.Record.ProcessId -ErrorAction Stop
    [void]$startedProcesses.Add($themeProcess)
    Assert-Condition ($themeProcess.Path -ieq $inetMgrPath) ("Processo iniciado em caminho inesperado: {0}" -f $themeProcess.Path)
    Assert-Condition (Wait-MainWindow $themeProcess 20000) 'A janela principal do IIS Manager não apareceu em 20 s (com tema).'
    Write-Result ("Janela do IIS (tema): PID={0} HWND=0x{1:X} título='{2}'" -f `
        $themeProcess.Id, $themeProcess.MainWindowHandle.ToInt64(), $themeProcess.MainWindowTitle)

    $hookLogPath = Get-HookLogPath $themeProcess.Id
    Assert-Condition (Test-Path -LiteralPath $hookLogPath) "Log do Hook não encontrado: $hookLogPath"
    $hookLog = Get-Content -LiteralPath $hookLogPath -Raw
    Assert-Condition ($hookLog -match 'event=domain-initialized') 'O Hook não registrou InitializeNewDomain.'
    Assert-Condition ($hookLog -match ('runId=' + [regex]::Escape($run.Record.RunId))) 'O log do Hook não corresponde ao runId do Launcher.'
    Assert-Condition ($hookLog -match 'processPath="[^"]*InetMgr\.exe"') 'O processo do Hook não é o InetMgr.exe.'
    Assert-Condition ($hookLog -match 'processArchitecture=X64') 'O processo do Hook não é x64.'
    Assert-Condition ($hookLog -match 'runtimeSupported=True') 'O runtime do Hook não foi reconhecido como suportado.'
    Assert-Condition ($hookLog -match 'isElevated=True') 'O processo do Hook não estava elevado.'
    Assert-Condition ($hookLog -match 'userName="[^"]+"') 'A conta do processo do Hook não foi registrada.'
    Assert-Condition ($hookLog -match 'isDefaultAppDomain=True') 'O domínio padrão não foi registrado.'
    Assert-Condition ($hookLog -match 'assemblyLocation="[^"]*GAC[^"]*IisDark\.Hook\.dll"') 'O Hook não foi carregado do GAC.'
    Assert-Condition ($hookLog -match 'frameworkDescription="\.NET Framework') 'A descrição do runtime não foi registrada.'
    Write-Result 'Hook carregado do GAC e InitializeNewDomain registrado no InetMgr.exe real.'
    Stop-TestProcess $themeProcess
    Write-Result 'IIS com tema encerrado.'

    # 2. Launcher explicitamente sem tema.
    $run = Start-LauncherAndRead -Arguments @('--no-theme') -Label 'no-theme'
    Assert-Condition ($run.LauncherExitCode -eq 0) ("Exit code do Launcher --no-theme: {0}" -f $run.LauncherExitCode)
    Assert-Condition $run.Record.PathVerified 'O Launcher não confirmou o caminho no modo --no-theme.'
    Assert-Condition (-not $run.Record.ThemeEnabled) 'O modo --no-theme habilitou o Hook.'
    $noThemeProcess = Get-Process -Id $run.Record.ProcessId -ErrorAction Stop
    [void]$startedProcesses.Add($noThemeProcess)
    Assert-Condition (Wait-MainWindow $noThemeProcess 20000) 'A janela principal do IIS Manager não apareceu em 20 s (--no-theme).'
    Assert-Condition (-not (Test-Path -LiteralPath (Get-HookLogPath $noThemeProcess.Id))) 'O Hook foi carregado no modo --no-theme.'
    Write-Result ("[no-theme] Janela do IIS: PID={0} HWND=0x{1:X} título='{2}'" -f `
        $noThemeProcess.Id, $noThemeProcess.MainWindowHandle.ToInt64(), $noThemeProcess.MainWindowTitle)
    Stop-TestProcess $noThemeProcess
    Write-Result 'IIS sem tema (--no-theme) abriu e encerrou; nenhum log de Hook foi criado.'

    # 3. Remover o Hook do GAC e confirmar fallback sem tema.
    & (Join-Path $PSScriptRoot 'hook-gac.ps1') -Action Remove -HookPath $hookPath
    $hookInstalled = $false
    Write-Result 'Hook removido do GAC; testando fallback.'

    $run = Start-LauncherAndRead -Arguments @() -Label 'fallback'
    Assert-Condition ($run.LauncherExitCode -eq 2) ("Exit code de fallback esperado 2, recebido {0}" -f $run.LauncherExitCode)
    Assert-Condition $run.Record.PathVerified 'O Launcher não confirmou o caminho no fallback.'
    Assert-Condition (-not $run.Record.ThemeEnabled) 'O fallback não deveria habilitar o Hook.'
    $fallbackProcess = Get-Process -Id $run.Record.ProcessId -ErrorAction Stop
    [void]$startedProcesses.Add($fallbackProcess)
    Assert-Condition (Wait-MainWindow $fallbackProcess 20000) 'A janela do IIS Manager não apareceu em 20 s (fallback).'
    Assert-Condition (-not (Test-Path -LiteralPath (Get-HookLogPath $fallbackProcess.Id))) 'O Hook foi carregado no fallback sem GAC.'
    Write-Result ("[fallback] Janela do IIS: PID={0} HWND=0x{1:X} título='{2}'" -f `
        $fallbackProcess.Id, $fallbackProcess.MainWindowHandle.ToInt64(), $fallbackProcess.MainWindowTitle)
    Stop-TestProcess $fallbackProcess
    Write-Result 'Fallback sem Hook abriu e encerrou o IIS normalmente.'

    # 4. Execução direta do InetMgr.exe, sem o Launcher e sem variáveis do manager.
    $directProcess = Start-Process -FilePath $inetMgrPath -WorkingDirectory (Split-Path -Parent $inetMgrPath) -PassThru
    [void]$startedProcesses.Add($directProcess)
    Assert-Condition (Wait-MainWindow $directProcess 20000) 'A janela do IIS Manager não apareceu em 20 s (execução direta).'
    Assert-Condition (-not (Test-Path -LiteralPath (Get-HookLogPath $directProcess.Id))) 'O Hook foi carregado na execução direta.'
    Write-Result ("[direto] Janela do IIS: PID={0} HWND=0x{1:X} título='{2}'" -f `
        $directProcess.Id, $directProcess.MainWindowHandle.ToInt64(), $directProcess.MainWindowTitle)
    Stop-TestProcess $directProcess
    Write-Result 'Execução direta do InetMgr.exe abriu e encerrou sem o Hook.'

    $success = $true
    Write-Result 'ACEITE DA FASE 0.1 NO IIS REAL: PASSOU'
}
finally {
    foreach ($process in $startedProcesses) {
        Stop-TestProcess $process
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
        Write-Result 'ACEITE DA FASE 0.1 NO IIS REAL: FALHOU'
    }
}

if (-not $success) {
    exit 1
}
