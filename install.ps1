[CmdletBinding()]
param(
    [string]$MsiPath,
    [switch]$SkipHashCheck,
    [ValidateSet('Both', 'Desktop', 'StartMenu', 'None')]
    [string]$Shortcuts = 'Both'
)

$ErrorActionPreference = 'Stop'

function Stop-Install([string]$message) {
    Write-Host ("ERRO: " + $message) -ForegroundColor Red
    exit 1
}

function Get-ExpectedMsiHash([string]$hashFile, [string]$fileName) {
    if (-not (Test-Path -LiteralPath $hashFile)) {
        return $null
    }

    foreach ($line in Get-Content -LiteralPath $hashFile -ErrorAction SilentlyContinue) {
        $match = [regex]::Match($line, '^(?<hash>[0-9A-Fa-f]{64})\s+\*?(?<name>.+?)\s*$')
        if ($match.Success -and [string]::Equals(
            [System.IO.Path]::GetFileName($match.Groups['name'].Value.Trim()),
            $fileName,
            [System.StringComparison]::OrdinalIgnoreCase)) {
            return $match.Groups['hash'].Value.ToUpperInvariant()
        }
    }

    return $null
}

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Stop-Install 'Execute este script em um PowerShell elevado (Executar como administrador).'
    }

    if (-not [Environment]::Is64BitOperatingSystem -or -not [Environment]::Is64BitProcess) {
        Stop-Install 'IisDark exige Windows x64 e um PowerShell de 64 bits.'
    }

    $osBuild = [Environment]::OSVersion.Version.Build
    if ($osBuild -lt 17763) {
        Stop-Install "Windows 10 1809 ou mais novo é necessário (build detectada: $osBuild)."
    }

    $releaseKey = 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full'
    $release = Get-ItemProperty -LiteralPath $releaseKey -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Release -ErrorAction SilentlyContinue
    if (-not $release -or [int]$release -lt 528040) {
        Stop-Install '.NET Framework 4.8 não foi encontrado (ou é anterior ao 4.8).'
    }

    $inetmgr = Join-Path $env:WINDIR 'System32\inetsrv\InetMgr.exe'
    if (-not (Test-Path -LiteralPath $inetmgr)) {
        Stop-Install 'IIS Manager (InetMgr.exe) não está instalado. Instale o recurso IIS antes de continuar.'
    }

    if (@(Get-Process InetMgr -ErrorAction SilentlyContinue).Count -gt 0) {
        Stop-Install 'Feche o IIS Manager antes de instalar ou atualizar o IisDark.'
    }

    $version = '0.1.5'
    $propsPath = Join-Path $PSScriptRoot 'Directory.Build.props'
    if (Test-Path -LiteralPath $propsPath) {
        [xml]$props = Get-Content -LiteralPath $propsPath -Raw -Encoding UTF8
        $propsVersion = [string]$props.Project.PropertyGroup.Version
        if (-not [string]::IsNullOrWhiteSpace($propsVersion)) {
            $version = $propsVersion
        }
    }

    if ([string]::IsNullOrWhiteSpace($MsiPath)) {
        $candidates = @(
            (Join-Path $PSScriptRoot "IisDark-$version.msi"),
            (Join-Path $PSScriptRoot "artifacts\release\$version\IisDark-$version.msi")
        )
        $MsiPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if ([string]::IsNullOrWhiteSpace($MsiPath) -or -not (Test-Path -LiteralPath $MsiPath)) {
        Stop-Install "MSI não encontrado. Baixe o pacote da release 0.1.5 ou passe -MsiPath."
    }
    $MsiPath = [System.IO.Path]::GetFullPath($MsiPath)

    $msiHash = (Get-FileHash -LiteralPath $MsiPath -Algorithm SHA256).Hash.ToUpperInvariant()
    $hashFile = @(
        (Join-Path (Split-Path -Parent $MsiPath) 'SHA256SUMS.txt'),
        (Join-Path (Split-Path -Parent $MsiPath) "IisDark-$version.sha256")
    ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    $expectedHash = if ($hashFile) { Get-ExpectedMsiHash $hashFile ([System.IO.Path]::GetFileName($MsiPath)) } else { $null }
    if ($null -eq $expectedHash -and -not $SkipHashCheck) {
        Stop-Install "Arquivo de hash não encontrado ou sem entrada para o MSI. Use um pacote official ou -SkipHashCheck apenas em desenvolvimento."
    }
    if ($null -ne $expectedHash -and $expectedHash -ne $msiHash) {
        Stop-Install "SHA-256 do MSI não confere. Esperado $expectedHash, obtido $msiHash."
    }
    Write-Host ("MSI: " + $MsiPath)
    Write-Host ("SHA-256: " + $msiHash)

    $logDirectory = Join-Path $env:ProgramData 'IisDark\Logs'
    New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
    $logPath = Join-Path $logDirectory ("install-{0}-{1}.log" -f $version, (Get-Date).ToString('yyyyMMdd-HHmmss'))

    $features = switch ($Shortcuts) {
        'Both' { 'MainFeature,DesktopShortcutFeature,StartMenuShortcutFeature' }
        'Desktop' { 'MainFeature,DesktopShortcutFeature' }
        'StartMenu' { 'MainFeature,StartMenuShortcutFeature' }
        default { 'MainFeature' }
    }
    $argumentLine = '/i "{0}" /qn /norestart /l*v "{1}" ADDLOCAL={2}' -f $MsiPath, $logPath, $features
    $process = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\msiexec.exe') -ArgumentList $argumentLine -Wait -PassThru
    Write-Host ("Log do Windows Installer: " + $logPath)
    if ($process.ExitCode -notin @(0, 3010, 1641)) {
        Stop-Install ("Windows Installer falhou com código $($process.ExitCode). O MSI faz rollback automático em caso de falha; veja o log: $logPath")
    }

    $installDirectory = Join-Path $env:ProgramFiles 'IisDark'
    $installedLauncher = Join-Path $installDirectory 'IisDark.Launcher.exe'
    $installedHook = Join-Path $installDirectory 'hook\IisDark.Hook.dll'
    $gacRoot = Join-Path $env:WINDIR 'Microsoft.NET\assembly'
    $gacCopies = @(Get-ChildItem -LiteralPath $gacRoot -Recurse -Filter 'IisDark.Hook.dll' -ErrorAction SilentlyContinue)
    if (-not (Test-Path -LiteralPath $installedLauncher) -or -not (Test-Path -LiteralPath $installedHook) -or $gacCopies.Count -eq 0) {
        Stop-Install 'A verificação pós-instalação falhou (Launcher/Hook/GAC). Execute uninstall.ps1 e tente novamente.'
    }
    $shortcutName = 'Internet Information Services (IIS) Manager - Dark Mode.lnk'
    $desktopShortcut = Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) $shortcutName
    $startMenuShortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) "IisDark\$shortcutName"
    $desktopExpected = $Shortcuts -in @('Both', 'Desktop')
    $startMenuExpected = $Shortcuts -in @('Both', 'StartMenu')
    if ($desktopExpected -ne (Test-Path -LiteralPath $desktopShortcut) -or $startMenuExpected -ne (Test-Path -LiteralPath $startMenuShortcut)) {
        Stop-Install 'A verificação pós-instalação dos atalhos falhou.'
    }
    if ($process.ExitCode -in @(3010, 1641)) {
        Write-Host 'Instalado; o Windows pediu reinicialização. Reinicie antes de usar o IisDark.' -ForegroundColor Yellow
    }
    Write-Host ("IisDark $version instalado em " + $installDirectory) -ForegroundColor Green
    Write-Host ("Inicie com: `"" + $installedLauncher + "`"")
    Write-Host 'Para remover: execute uninstall.ps1 em um PowerShell elevado.'
    exit 0
}
catch {
    Write-Host ("ERRO: " + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
