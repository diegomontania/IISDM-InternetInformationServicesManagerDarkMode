[CmdletBinding()]
param(
    [switch]$SkipBuild,
    [switch]$AllowDirty,
    [string]$CodeSigningCertificatePath,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$NoTimestamp,
    [switch]$RequireValidSignature
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$propsPath = Join-Path $root 'Directory.Build.props'
[xml]$props = Get-Content -LiteralPath $propsPath -Raw -Encoding UTF8
$version = [string]$props.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'Versão não encontrada em Directory.Build.props.'
}

$gitStatus = & git -C $root status --porcelain
if ($LASTEXITCODE -ne 0) { throw 'git status falhou.' }
if (-not $AllowDirty -and @($gitStatus).Count -gt 0) {
    throw 'A árvore Git precisa estar limpa para gerar a release. Faça commit primeiro.'
}
$trackedKeys = @(& git -C $root ls-files | Where-Object { $_ -match '\.snk$' })
if ($LASTEXITCODE -ne 0 -or $trackedKeys.Count -gt 0) {
    throw 'Nenhum arquivo .snk pode estar versionado.'
}
if (@(Get-Process InetMgr -ErrorAction SilentlyContinue).Count -gt 0) {
    throw 'Feche o IIS Manager antes de gerar a release.'
}
$gacHooks = @(Get-ChildItem -LiteralPath (Join-Path $env:WINDIR 'Microsoft.NET\assembly') -Recurse -Filter 'IisDark.Hook.dll' -ErrorAction SilentlyContinue)
if ($gacHooks.Count -gt 0) {
    throw 'A release precisa ser gerada com o GAC sem IisDark.Hook.'
}

if (-not $SkipBuild) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1') -Configuration Release
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 falhou (exit $LASTEXITCODE)." }
}

$signingRequested = -not [string]::IsNullOrWhiteSpace($CodeSigningCertificatePath)
$signScript = Join-Path $root 'scripts\sign-artifacts.ps1'
$signBaseArguments = @('-CertificatePath', $CodeSigningCertificatePath, '-TimestampUrl', $TimestampUrl)
if ($NoTimestamp) { $signBaseArguments += '-NoTimestamp' }
if ($RequireValidSignature) { $signBaseArguments += '-RequireValidSignature' }

if ($signingRequested) {
    $binarySignArguments = @('-Stage', 'Binaries') + $signBaseArguments
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $signScript @binarySignArguments
    if ($LASTEXITCODE -ne 0) {
        throw 'sign-artifacts.ps1 (Binaries) falhou.'
    }
}

$releaseDirectory = Join-Path $root "artifacts\release\$version"
if (Test-Path -LiteralPath $releaseDirectory) {
    Remove-Item -LiteralPath $releaseDirectory -Recurse -Force
}
New-Item -ItemType Directory -Path $releaseDirectory -Force | Out-Null
$msi = Join-Path $releaseDirectory "IisDark-$version.msi"

& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts\build-installer.ps1') -Configuration Release -OutputPath $msi
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $msi)) {
    throw 'build-installer.ps1 falhou.'
}

if ($signingRequested) {
    $msiSignArguments = @('-Stage', 'Msi', '-MsiPath', $msi) + $signBaseArguments
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $signScript @msiSignArguments
    if ($LASTEXITCODE -ne 0) {
        throw 'sign-artifacts.ps1 (Msi) falhou.'
    }
}

$packageDirectory = Join-Path $releaseDirectory 'package'
New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null
$packageFiles = @(
    @{ Source = $msi; Name = "IisDark-$version.msi" },
    @{ Source = (Join-Path $root 'install.ps1'); Name = 'install.ps1' },
    @{ Source = (Join-Path $root 'uninstall.ps1'); Name = 'uninstall.ps1' },
    @{ Source = (Join-Path $root 'README.md'); Name = 'README.md' },
    @{ Source = (Join-Path $root 'README.pt-BR.md'); Name = 'README.pt-BR.md' },
    @{ Source = (Join-Path $root 'LICENSE'); Name = 'LICENSE' },
    @{ Source = (Join-Path $root "docs\release-$version.md"); Name = 'RELEASE-NOTES.md' }
)
foreach ($file in $packageFiles) {
    if (-not (Test-Path -LiteralPath $file.Source)) {
        throw "Arquivo ausente para o pacote: $($file.Source)"
    }
    Copy-Item -LiteralPath $file.Source -Destination (Join-Path $packageDirectory $file.Name) -Force
}

$commit = (& git -C $root rev-parse HEAD).Trim()
$buildInfo = @(
    "version=$version",
    "commit=$commit",
    ("builtUtc=" + (Get-Date).ToUniversalTime().ToString('o')),
    "minimumWindowsBuild=17763",
    "testedWindowsBuilds=26300;26100-sandbox"
)
Set-Content -LiteralPath (Join-Path $packageDirectory 'build-info.txt') -Value $buildInfo -Encoding UTF8

function Write-Checksums([string]$directory, [string[]]$names) {
    $lines = foreach ($name in $names) {
        $path = Join-Path $directory $name
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        "$hash *$name"
    }
    return $lines
}

$internalNames = @($packageFiles | ForEach-Object { $_.Name }) + @('build-info.txt')
Set-Content -LiteralPath (Join-Path $packageDirectory 'SHA256SUMS.txt') -Value (Write-Checksums $packageDirectory $internalNames) -Encoding ASCII

$packageZip = Join-Path $releaseDirectory "IisDark-$version.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path -LiteralPath $packageZip) { Remove-Item -LiteralPath $packageZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $packageDirectory,
    $packageZip,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false)

$sourceZip = Join-Path $releaseDirectory "IisDark-$version-source.zip"
if (Test-Path -LiteralPath $sourceZip) { Remove-Item -LiteralPath $sourceZip -Force }
& git -C $root archive --format=zip "--prefix=IisDark-$version/" -o $sourceZip HEAD
if ($LASTEXITCODE -ne 0) { throw 'git archive falhou.' }

$assetNames = @("IisDark-$version.msi", "IisDark-$version.zip", "IisDark-$version-source.zip")
Set-Content -LiteralPath (Join-Path $releaseDirectory 'SHA256SUMS.txt') -Value (Write-Checksums $releaseDirectory $assetNames) -Encoding ASCII

$forbidden = @(Get-ChildItem -LiteralPath $packageDirectory -Recurse -File | Where-Object { $_.Extension -in @('.snk', '.pfx', '.p12', '.pem', '.key') })
if ($forbidden.Count -gt 0) {
    throw ("Arquivo de chave encontrado no pacote: " + ($forbidden | ForEach-Object { $_.FullName } | Out-String))
}

Write-Host ''
Write-Host ("Release $version gerada em " + $releaseDirectory) -ForegroundColor Green
foreach ($name in $assetNames) {
    $path = Join-Path $releaseDirectory $name
    Write-Host ("{0}  {1}  {2}" -f (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash, (Get-Item -LiteralPath $path).Length, $name)
}
Write-Host ("SHA256SUMS: " + (Join-Path $releaseDirectory 'SHA256SUMS.txt'))
