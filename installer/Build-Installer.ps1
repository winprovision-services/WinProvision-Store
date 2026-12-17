<#
.SYNOPSIS
    Publica o aplicativo (NativeAOT) e gera o MSI e o .sha256 em artifacts/installer.
.EXAMPLE
    pwsh -File installer/Build-Installer.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version = '1.0.0',
    # Certificado de assinatura de código (no repositório do usuário). Sem ele o MSI sai sem assinatura.
    [string] $CertificateThumbprint
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$publish = Join-Path $root 'artifacts\installer-publish'
$output = Join-Path $root 'artifacts\installer'

# O compilador NativeAOT procura o vswhere no PATH.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish (Join-Path $root 'src\WinProvision.Gui\WinProvision.Gui.csproj') -c Release -r win-x64 -p:Platform=x64 --self-contained -p:Version=$Version -o $publish
if ($LASTEXITCODE) { throw 'Falha ao publicar o aplicativo.' }

dotnet build (Join-Path $PSScriptRoot 'WinProvision.Installer.wixproj') -c Release -p:ProductVersion=$Version -p:AppPublishDir=$publish -o $output
if ($LASTEXITCODE) { throw 'Falha ao gerar o instalador.' }

$msi = Get-ChildItem $output -Recurse -Filter "WinProvisionStore-$Version-x64.msi" | Select-Object -First 1
# A descrição da assinatura é o nome que o UAC mostra ao abrir o MSI. Assinar antes de calcular o SHA-256.
if ($CertificateThumbprint) {
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object FullName | Select-Object -Last 1
    if (-not $signtool) { throw 'signtool.exe não encontrado (instale o Windows SDK).' }
    & $signtool.FullName sign /sha1 $CertificateThumbprint /d 'WinProvision Store' /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $msi.FullName
    if ($LASTEXITCODE) { throw 'Falha ao assinar o instalador.' }
}

$hash = (Get-FileHash $msi.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content "$($msi.FullName).sha256" "$hash  $($msi.Name)" -Encoding ascii
Write-Host "Instalador: $($msi.FullName)"
