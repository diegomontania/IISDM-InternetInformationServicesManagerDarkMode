[CmdletBinding()]
param(
    [string]$ProductCode,
    [switch]$KeepLogs
)

$ErrorActionPreference = 'Stop'

function Stop-Uninstall([string]$message) {
    Write-Host ("ERRO: " + $message) -ForegroundColor Red
    exit 1
}

function Get-ProductCodeFromRegistry {
    $roots = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'
    )
    $matches = @()
    foreach ($root in $roots) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        foreach ($key in Get-ChildItem -LiteralPath $root -ErrorAction SilentlyContinue) {
            $item = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction SilentlyContinue
            if ($null -ne $item -and $item.DisplayName -eq 'IisDark') {
                $matches += [pscustomobject]@{
                    ProductCode = $key.PSChildName
                    DisplayName = $item.DisplayName
                    DisplayVersion = $item.DisplayVersion
                    InstallLocation = $item.InstallLocation
                }
            }
        }
    }
    return $matches
}

try {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Stop-Uninstall 'Execute este script em um PowerShell elevado (Executar como administrador).'
    }

    if ([string]::IsNullOrWhiteSpace($ProductCode)) {
        $products = @(Get-ProductCodeFromRegistry)
        if ($products.Count -eq 0) {
            Write-Host 'IisDark não está instalado via MSI neste computador.'
            if (Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'IisDark')) {
                Write-Host 'Existe uma pasta antiga em Program Files\IisDark. Se ela veio de uma instalação manual anterior, remova-a e use scripts\hook-gac.ps1 para retirar o Hook antigo do GAC.' -ForegroundColor Yellow
            }
            exit 0
        }
        if ($products.Count -gt 1) {
            Stop-Uninstall ("Há mais de uma instalação registrada do IisDark: " + (($products | ForEach-Object { $_.ProductCode + ' (' + $_.DisplayVersion + ')' }) -join ', '))
        }
        $ProductCode = $products[0].ProductCode
        Write-Host ("IisDark instalado: versão " + $products[0].DisplayVersion + " (" + $ProductCode + ")")
    }

    if (@(Get-Process InetMgr -ErrorAction SilentlyContinue).Count -gt 0) {
        Stop-Uninstall 'Feche o IIS Manager antes de desinstalar o IisDark.'
    }

    $logDirectory = Join-Path $env:ProgramData 'IisDark\Logs'
    New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
    $logPath = Join-Path $logDirectory ("uninstall-{0}.log" -f (Get-Date).ToString('yyyyMMdd-HHmmss'))
    $argumentLine = '/x "{0}" /qn /norestart /l*v "{1}"' -f $ProductCode, $logPath
    $process = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\msiexec.exe') -ArgumentList $argumentLine -Wait -PassThru
    Write-Host ("Log do Windows Installer: " + $logPath)
    if ($process.ExitCode -notin @(0, 3010, 1641)) {
        Stop-Uninstall ("Windows Installer falhou com código $($process.ExitCode). Veja o log: $logPath")
    }

    $leftover = @()
    if (Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'IisDark')) {
        $leftover += (Join-Path $env:ProgramFiles 'IisDark')
    }
    $gacCopies = @(Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'Microsoft.NET\assembly') -Recurse -Filter 'IisDark.Hook.dll' -ErrorAction SilentlyContinue)
    if ($gacCopies.Count -gt 0) {
        $leftover += 'Hook no GAC'
    }
    if (-not $KeepLogs -and (Test-Path -LiteralPath $logDirectory)) {
        try {
            Get-ChildItem -LiteralPath $logDirectory -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -like 'install-*.log' -or $_.Name -like 'uninstall-*.log' } |
                Remove-Item -Force -ErrorAction SilentlyContinue
            if (@(Get-ChildItem -LiteralPath $logDirectory -Force -ErrorAction SilentlyContinue).Count -eq 0) {
                Remove-Item -LiteralPath $logDirectory -Force -ErrorAction SilentlyContinue
            }
        }
        catch {
            # Logs de instalação não são críticos para a remoção.
        }
    }
    if ($leftover.Count -gt 0) {
        Stop-Uninstall ("A desinstalação terminou, mas restaram: " + ($leftover -join ', '))
    }
    Write-Host 'IisDark removido com sucesso.' -ForegroundColor Green
    exit 0
}
catch {
    Write-Host ("ERRO: " + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
