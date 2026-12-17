<#
.SYNOPSIS
    Publica o aplicativo (NativeAOT) e gera o MSI e o .sha256 em artifacts/installer.
.EXAMPLE
    pwsh -File installer/Build-Installer.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param([ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version = '1.0.0')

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
$hash = (Get-FileHash $msi.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content "$($msi.FullName).sha256" "$hash  $($msi.Name)" -Encoding ascii
Write-Host "Instalador: $($msi.FullName)"
