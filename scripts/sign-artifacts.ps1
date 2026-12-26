[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Binaries', 'Msi')]
    [string]$Stage,
    [Parameter(Mandatory = $true)]
    [string]$CertificatePath,
    [string]$CertificatePassword,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$NoTimestamp,
    [switch]$RequireValidSignature,
    [string]$SignToolPath,
    [string]$MsiPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$propsPath = Join-Path $root 'Directory.Build.props'
[xml]$props = Get-Content -LiteralPath $propsPath -Raw -Encoding UTF8
$version = [string]$props.Project.PropertyGroup.Version

function Resolve-FullPath([string]$path) {
    if ([System.IO.Path]::IsPathRooted($path)) {
        return [System.IO.Path]::GetFullPath($path)
    }
    return [System.IO.Path]::GetFullPath((Join-Path (Get-Location) $path))
}

$certificate = Resolve-FullPath $CertificatePath
if (-not (Test-Path -LiteralPath $certificate)) {
    throw "Certificado não encontrado: $certificate"
}
if ([string]::IsNullOrEmpty($CertificatePassword)) {
    $CertificatePassword = $env:IISDARK_CODESIGN_PASSWORD
}
if ([string]::IsNullOrEmpty($CertificatePassword)) {
    throw 'Informe -CertificatePassword ou defina a variável IISDARK_CODESIGN_PASSWORD.'
}

$toolCandidates = @()
if (-not [string]::IsNullOrWhiteSpace($SignToolPath)) { $toolCandidates += $SignToolPath }
if (-not [string]::IsNullOrWhiteSpace($env:IISDARK_SIGNTOOL)) { $toolCandidates += $env:IISDARK_SIGNTOOL }
if (-not [string]::IsNullOrWhiteSpace($env:WindowsSdkVerBinPath)) { $toolCandidates += (Join-Path $env:WindowsSdkVerBinPath 'x64\signtool.exe') }
$kitsBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
if (Test-Path -LiteralPath $kitsBin) {
    $toolCandidates += Get-ChildItem -LiteralPath $kitsBin -Directory -ErrorAction SilentlyContinue |
        Sort-Object { try { [version]$_.Name } catch { [version]'0.0' } } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' }
}
$toolCandidates += (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\App Certification Kit\signtool.exe')
$signToolCommand = Get-Command signtool.exe -ErrorAction SilentlyContinue
if ($null -ne $signToolCommand) { $toolCandidates += $signToolCommand.Source }
$signTool = $toolCandidates | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($signTool)) {
    throw 'signtool.exe não encontrado. Instale o Windows SDK (App Certification Kit) ou passe -SignToolPath.'
}

$binaryRoot = Join-Path $root 'src\IisDark.Launcher\bin\Release\net48'
$hookSource = Join-Path $root 'src\IisDark.Hook\bin\Release\net48\IisDark.Hook.dll'
$launcherPath = Join-Path $binaryRoot 'IisDark.Launcher.exe'
$launcherHookPath = Join-Path $binaryRoot 'hook\IisDark.Hook.dll'

if ($Stage -eq 'Binaries') {
    $targets = @($hookSource, $launcherPath)
}
else {
    if ([string]::IsNullOrWhiteSpace($MsiPath)) {
        $MsiPath = Join-Path $root "artifacts\release\$version\IisDark-$version.msi"
    }
    $MsiPath = Resolve-FullPath $MsiPath
    $targets = @($MsiPath)
}
foreach ($target in $targets) {
    if (-not (Test-Path -LiteralPath $target)) {
        throw "Artefato para assinar não encontrado: $target"
    }
}

$signArgsBase = @('sign', '/fd', 'SHA256', '/f', $certificate, '/p', $CertificatePassword)
if (-not $NoTimestamp) {
    $signArgsBase += @('/tr', $TimestampUrl, '/td', 'SHA256')
}

foreach ($target in $targets) {
    & $signTool @signArgsBase $target
    if ($LASTEXITCODE -ne 0) {
        throw "signtool falhou para $target (exit $LASTEXITCODE)."
    }

    $signature = Get-AuthenticodeSignature -LiteralPath $target
    if ($RequireValidSignature) {
        if ($signature.Status -ne 'Valid') {
            throw "Assinatura inválida para ${target}: $($signature.Status) - $($signature.StatusMessage)"
        }
    }
    elseif ($signature.Status -eq 'NotSigned' -or $null -eq $signature.SignerCertificate) {
        throw "signtool retornou sucesso mas $target continua sem assinatura."
    }
    Write-Host ("Assinado: {0} | status={1} | signer={2}" -f $target, $signature.Status, $signature.SignerCertificate.Subject)
}

if ($Stage -eq 'Binaries') {
    if (-not (Test-Path -LiteralPath (Split-Path -Parent $launcherHookPath))) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $launcherHookPath) -Force | Out-Null
    }
    Copy-Item -LiteralPath $hookSource -Destination $launcherHookPath -Force
    $copied = Get-AuthenticodeSignature -LiteralPath $launcherHookPath
    if ($copied.Status -eq 'NotSigned' -or $null -eq $copied.SignerCertificate) {
        throw 'A cópia do Hook ao lado do Launcher ficou sem assinatura.'
    }
    Write-Host ("Copiado Hook assinado para: {0} | status={1}" -f $launcherHookPath, $copied.Status)
}

Write-Host ("SIGN_ARTIFACTS_OK stage=" + $Stage)
