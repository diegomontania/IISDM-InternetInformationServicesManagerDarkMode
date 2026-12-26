[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$propsPath = Join-Path $root 'Directory.Build.props'
[xml]$props = Get-Content -LiteralPath $propsPath -Raw -Encoding UTF8
$productVersion = [string]$props.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($productVersion)) {
    throw "Versão não encontrada em $propsPath"
}

$sourceDirectory = Join-Path $root "src\IisDark.Launcher\bin\$Configuration\net48"
$launcher = Join-Path $sourceDirectory 'IisDark.Launcher.exe'
$launcherConfig = Join-Path $sourceDirectory 'IisDark.Launcher.exe.config'
$hookCopy = Join-Path $sourceDirectory 'hook\IisDark.Hook.dll'
foreach ($required in @($launcher, $launcherConfig, $hookCopy)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Artefato ausente: $required. Rode build.ps1 -Configuration $Configuration antes."
    }
}

if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $root "artifacts\release\$productVersion\IisDark-$productVersion.msi"
}
$outputDirectory = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}

$wixCandidates = @()
if (-not [string]::IsNullOrWhiteSpace($env:IISDARK_WIX)) {
    $wixCandidates += $env:IISDARK_WIX
}
$wixCandidates += (Join-Path $root '.tools\wix5\wix.exe')
$command = Get-Command wix -ErrorAction SilentlyContinue
if ($null -ne $command) {
    $wixCandidates += $command.Source
}
$wix = $wixCandidates | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($wix)) {
    throw "WiX 5 não encontrado. Instale localmente: dotnet tool install --tool-path .tools\wix5 wix --version 5.0.2"
}
$wixVersion = & $wix --version 2>&1
if ($LASTEXITCODE -ne 0 -or ($wixVersion -notmatch '^5\.')) {
    throw "É necessário WiX 5.x (encontrado: $wixVersion)."
}

Push-Location $root
try {
    Write-Host "WiX: $wixVersion"

    $wxs = Join-Path $root 'installer\IisDark.Installer.wxs'
    $previousTemp = $env:TEMP
    $previousTmp = $env:TMP
    $wixTemp = Join-Path $root 'artifacts\wix-temp'
    New-Item -ItemType Directory -Path $wixTemp -Force | Out-Null
    $env:TEMP = $wixTemp
    $env:TMP = $wixTemp
    try {
        $extensionList = & $wix extension list 2>&1
        if ($LASTEXITCODE -ne 0) {
            throw "Falha ao consultar extensões do WiX: $extensionList"
        }
        if (($extensionList -join "`n") -notmatch 'WixToolset\.UI\.wixext') {
            $extensionAdd = & $wix extension add WixToolset.UI.wixext/5.0.2 2>&1
            if ($LASTEXITCODE -ne 0) {
                throw "Falha ao instalar WixToolset.UI.wixext/5.0.2: $extensionAdd"
            }
        }
        & $wix build $wxs -arch x64 -o $OutputPath `
            -ext WixToolset.UI.wixext `
            -d "SourceDir=$sourceDirectory" -d "RepoRoot=$root" -d "ProductVersion=$productVersion"
        if ($LASTEXITCODE -ne 0) {
            throw "Falha no WiX (exit $LASTEXITCODE)."
        }
    }
    finally {
        $env:TEMP = $previousTemp
        $env:TMP = $previousTmp
    }
}
finally {
    Pop-Location
}

$hash = (Get-FileHash -LiteralPath $OutputPath -Algorithm SHA256).Hash
Write-Host "MSI: $OutputPath"
Write-Host "SHA256: $hash"
