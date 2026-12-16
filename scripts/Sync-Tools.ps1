<#
.SYNOPSIS
    Baixa de fontes oficiais as ferramentas de Tools/ (aria2, pinget, 7zip-extra), grava LICENSE.txt
    e registra o SHA-256 de cada binário no tool.json correspondente.

.DESCRIPTION
    Para cada ferramenta: baixa o asset oficial (HTTPS) para uma pasta temporária, extrai o executável
    (quando vier em .zip), copia para Tools/<nome>/<runtime>/, baixa a licença original e atualiza
    "binaries", "sha256", "version" e "status" no tool.json. Nenhum binário é aceito sem hash registrado.

    As URLs abaixo devem ser conferidas na primeira execução: o script falha de forma explícita se
    um download não responder, e não grava nada para a ferramenta afetada.

.PARAMETER ToolsRoot
    Pasta Tools/ de destino. Padrão: ..\Tools em relação a este script.

.PARAMETER Only
    Sincroniza apenas as ferramentas informadas (ex.: -Only aria2).

.EXAMPLE
    pwsh -File scripts/Sync-Tools.ps1 -Only aria2
#>
[CmdletBinding()]
param(
    [string] $ToolsRoot = (Join-Path $PSScriptRoot '..\Tools'),
    [string[]] $Only
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$ToolsRoot = (Resolve-Path -LiteralPath $ToolsRoot).Path
$workRoot = Join-Path $env:TEMP 'winprovision-sync'
New-Item -ItemType Directory -Force -Path $workRoot | Out-Null

# Cada entrada: URL oficial do asset x64, caminho do executável dentro do asset (ou $null se o asset já é o exe), e licença.
$catalog = @(
    @{
        Name       = 'aria2'
        Version    = '1.37.0'
        Url        = 'https://github.com/aria2/aria2/releases/download/release-1.37.0/aria2-1.37.0-win-64bit-build1.zip'
        EntryPath  = 'aria2-1.37.0-win-64bit-build1/aria2c.exe'
        Executable = 'aria2c.exe'
        Runtime    = 'win-x64'
        LicenseUrl = 'https://raw.githubusercontent.com/aria2/aria2/release-1.37.0/COPYING'
    },
    @{
        Name       = 'pinget'
        Version    = '0.15.0'
        Url        = 'https://github.com/Devolutions/pinget/releases/download/v0.15.0/pinget-windows-x64.zip'
        EntryPath  = 'pinget.exe'
        Executable = 'pinget.exe'
        Runtime    = 'win-x64'
        LicenseUrl = 'https://raw.githubusercontent.com/Devolutions/pinget/v0.15.0/LICENSE'
    },
    @{
        Name       = 'pinget'
        Version    = '0.15.0'
        Url        = 'https://github.com/Devolutions/pinget/releases/download/v0.15.0/pinget-windows-arm64.zip'
        EntryPath  = 'pinget.exe'
        Executable = 'pinget.exe'
        Runtime    = 'win-arm64'
        LicenseUrl = 'https://raw.githubusercontent.com/Devolutions/pinget/v0.15.0/LICENSE'
    },
    @{
        Name       = '7zip-extra'
        Version    = '24.09'
        Url        = 'https://www.7-zip.org/a/7zr.exe'
        EntryPath  = $null
        Executable = '7zr.exe'
        Runtime    = 'win-x64'
        LicenseUrl = 'https://www.7-zip.org/license.txt'
    }
)

if ($Only) {
    # Aceita -Only aria2,pinget (lista separada por vírgula, vinda da linha de comando) ou -Only aria2 -Only pinget.
    $wanted = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $catalog = $catalog | Where-Object { $wanted -contains $_.Name }
}

foreach ($tool in $catalog) {
    Write-Host "==> $($tool.Name) $($tool.Version)" -ForegroundColor Cyan
    $toolDir    = Join-Path $ToolsRoot $tool.Name
    $runtimeDir = Join-Path $toolDir $tool.Runtime
    $manifestPath = Join-Path $toolDir 'tool.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { throw "tool.json ausente em $toolDir" }

    $stage = Join-Path $workRoot "$($tool.Name)-$($tool.Runtime)"
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $stage | Out-Null

    $downloaded = Join-Path $stage (Split-Path -Leaf $tool.Url)
    Invoke-WebRequest -Uri $tool.Url -OutFile $downloaded -UseBasicParsing

    if ($tool.EntryPath -and [IO.Path]::GetExtension($downloaded) -eq '.zip') {
        $extracted = Join-Path $stage 'extract'
        Expand-Archive -LiteralPath $downloaded -DestinationPath $extracted -Force
        $source = Join-Path $extracted $tool.EntryPath
    }
    else {
        $source = $downloaded
    }
    if (-not (Test-Path -LiteralPath $source)) { throw "Executável '$($tool.EntryPath)' não encontrado no asset de $($tool.Name)." }

    New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null
    $target = Join-Path $runtimeDir $tool.Executable
    Copy-Item -LiteralPath $source -Destination $target -Force

    $licensePath = Join-Path $toolDir 'LICENSE.txt'
    Invoke-WebRequest -Uri $tool.LicenseUrl -OutFile $licensePath -UseBasicParsing

    $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()

    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
    $manifest['version'] = $tool.Version
    # Mescla por runtime: não apaga binários/hashes de outras arquiteturas já registrados.
    if ($null -eq $manifest['binaries']) { $manifest['binaries'] = @{} }
    if ($null -eq $manifest['sha256']) { $manifest['sha256'] = @{} }
    $manifest['binaries'][$tool.Runtime] = "$($tool.Runtime)/$($tool.Executable)"
    $manifest['sha256'][$tool.Runtime] = $hash
    $manifest['status']   = 'provisioned'
    $json = $manifest | ConvertTo-Json -Depth 8
    [IO.File]::WriteAllText($manifestPath, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))

    Write-Host "    $($tool.Runtime)/$($tool.Executable)  sha256=$hash" -ForegroundColor Green
}

Write-Host 'Sincronização concluída. Rode dotnet test WinProvision.Next.slnx para validar.' -ForegroundColor Cyan
