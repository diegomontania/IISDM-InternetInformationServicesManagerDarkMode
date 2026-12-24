[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = $PSScriptRoot
$keyPath = Join-Path $root 'keys\IisDark.snk'

Push-Location $root
try {
    if (-not (Test-Path -LiteralPath $keyPath)) {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $keyPath) | Out-Null
        $rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider 2048
        try {
            [System.IO.File]::WriteAllBytes($keyPath, $rsa.ExportCspBlob($true))
        }
        finally {
            $rsa.Dispose()
        }
        Write-Host "Chave local de nome forte criada em $keyPath (ignorada pelo Git)."
    }

    dotnet build IisDark.sln -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    if (-not $SkipTests) {
        $testExecutable = Join-Path $root "tests\IisDark.Tests\bin\$Configuration\net48\IisDark.Tests.exe"
        & $testExecutable
        if ($LASTEXITCODE -ne 0) {
            exit $LASTEXITCODE
        }
    }
}
finally {
    Pop-Location
}
