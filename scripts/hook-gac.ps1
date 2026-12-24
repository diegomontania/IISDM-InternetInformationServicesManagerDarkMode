[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Install', 'Remove')]
    [string]$Action,
    [Parameter(Mandatory = $true)]
    [string]$HookPath
)

$ErrorActionPreference = 'Stop'
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Este comando precisa ser executado em uma sessão elevada.'
}

$resolvedHook = [System.IO.Path]::GetFullPath($HookPath)
if (-not (Test-Path -LiteralPath $resolvedHook)) {
    throw "Hook não encontrado: $resolvedHook"
}

Add-Type -AssemblyName System.EnterpriseServices
$publisher = New-Object System.EnterpriseServices.Internal.Publish
if ($Action -eq 'Install') {
    $publisher.GacInstall($resolvedHook)
    Write-Host "Hook instalado no GAC: $resolvedHook"
}
else {
    $publisher.GacRemove($resolvedHook)
    Write-Host "Hook removido do GAC: $resolvedHook"
}
