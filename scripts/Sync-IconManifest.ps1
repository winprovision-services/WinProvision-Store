[CmdletBinding()]
param([switch]$Generate, [switch]$Validate)

$ErrorActionPreference = 'Stop'
if (-not $Generate -and -not $Validate) { throw 'Use -Generate ou -Validate.' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$root = Join-Path $repo 'src/WinProvision.Store/Assets/Icons'
$definitions = Get-Content -Raw (Join-Path $root 'icons.json') | ConvertFrom-Json -AsHashtable
$sources = Get-Content -Raw (Join-Path $root 'icon-sources.json') | ConvertFrom-Json -AsHashtable
$errors = [Collections.Generic.List[string]]::new()
function Get-SvgPaintAnalysis([string]$Path) {
    [xml]$svg = Get-Content -Raw -LiteralPath $Path
    $colors = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $fixedPaint = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $fixedOpacity = $false
    $elements = @($svg.SelectNodes('//*'))
    foreach ($element in $elements) {
        foreach ($attribute in $element.Attributes) {
            if ($attribute.LocalName -in @('fill', 'stroke', 'stop-color', 'flood-color', 'color')) {
                $value = $attribute.Value.Trim()
                if ($value -notmatch '^(none|currentColor|inherit|transparent|url\()') {
                    [void]$colors.Add($value)
                    [void]$fixedPaint.Add($value)
                }
            }
            if ($attribute.LocalName -match 'opacity$' -and $attribute.Value.Trim() -notin @('1', '1.0', '1.00', '100%')) { $fixedOpacity = $true }
        }
        foreach ($declaration in ($element.GetAttribute('style') -split ';')) {
            if ($declaration -match '^\s*(fill|stroke|stop-color|flood-color|color)\s*:\s*([^;]+)') {
                $value = $Matches[2].Trim()
                if ($value -notmatch '^(none|currentColor|inherit|transparent|url\()') {
                    [void]$colors.Add($value)
                    [void]$fixedPaint.Add($value)
                }
            }
            if ($declaration -match 'opacity\s*:\s*(?!1(?:\.0+)?\s*(?:$)|100%)[^;]+') { $fixedOpacity = $true }
        }
    }
    return [pscustomobject]@{
        colors = @($colors)
        fixedPaint = @($fixedPaint)
        gradients = @($svg.SelectNodes('//*[local-name()="linearGradient" or local-name()="radialGradient"]')).Count
        fixedOpacity = $fixedOpacity
    }
}
$icons = @{}
foreach ($entry in $definitions.icons) {
    if ($icons.ContainsKey([string]$entry.key)) { $errors.Add("Chave duplicada: $($entry.key)"); continue }
    $icons[[string]$entry.key] = $entry
}
$mappings = @{}
foreach ($entry in $sources.icons) {
    if ($mappings.ContainsKey([string]$entry.key)) { $errors.Add("Mapeamento duplicado: $($entry.key)"); continue }
    $mappings[[string]$entry.key] = $entry
}
foreach ($key in $icons.Keys) { if (-not $mappings.ContainsKey($key)) { $errors.Add("Desenho ausente: $key") } }
foreach ($key in $mappings.Keys) { if (-not $icons.ContainsKey($key)) { $errors.Add("Mapeamento órfão: $key") } }
$manifestAssets = [Collections.Generic.List[object]]::new()
$declaredAssets = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$assetRoot = [IO.Path]::GetFullPath($root) + [IO.Path]::DirectorySeparatorChar
foreach ($entry in $definitions.icons) {
    if (-not $entry.ContainsKey('category') -or [string]::IsNullOrWhiteSpace([string]$entry.category)) {
        $errors.Add("Categoria ausente: $($entry.key)")
    } elseif ([string]$entry.category -notin @('INTERFACE', 'MARCA')) {
        $errors.Add("Categoria inválida em $($entry.key): $($entry.category)")
    }
}
$brandAssets = [Collections.Generic.List[object]]::new()
foreach ($asset in $sources.assets) {
    if ([string]::IsNullOrWhiteSpace([string]$asset.category)) { $errors.Add("Categoria ausente: $($asset.path)"); continue }
    if ([string]$asset.category -notin @('INTERFACE', 'MARCA')) { $errors.Add("Categoria inválida em $($asset.path): $($asset.category)"); continue }
    $relative = [string]$asset.path
    if ([IO.Path]::IsPathRooted($relative) -or $relative.Split('/') -contains '..') { $errors.Add("Caminho de recurso inválido: $relative"); continue }
    $absolute = [IO.Path]::GetFullPath((Join-Path $root $relative))
    if (-not $absolute.StartsWith($assetRoot, [StringComparison]::OrdinalIgnoreCase)) { $errors.Add("Recurso fora da raiz: $relative"); continue }
    if (-not (Test-Path -LiteralPath $absolute -PathType Leaf)) { $errors.Add("Recurso ausente: $relative"); continue }
    if ($asset.ContainsKey('maxLogicalSize')) {
        $logicalSize = [int]$asset.maxLogicalSize
        $bytes = [IO.File]::ReadAllBytes($absolute)
        if ($logicalSize -le 0 -or $bytes.Length -lt 33 -or
            [Convert]::ToHexString($bytes, 0, 16) -ne '89504E470D0A1A0A0000000D49484452') {
            $errors.Add("PNG ou tamanho lógico inválido: $relative")
            continue
        }
        $width = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes, 16))
        $height = [Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bytes, 20))
        $minimum = 2L * $logicalSize
        if ($width -lt $minimum -or $height -lt $minimum) {
            $errors.Add("Bitmap abaixo de 2x: $relative ($width x $height px, mínimo $minimum x $minimum px)")
            continue
        }
    }
    [void]$declaredAssets.Add($absolute)
    $brandAssets.Add([ordered]@{ path=$relative; category=[string]$asset.category })
}
$declared = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$runtimeIcons = [Collections.Generic.List[object]]::new()
foreach ($key in $icons.Keys | Sort-Object) {
    $mapping = $mappings[$key]
    $relative = [string]$mapping.path
    if ([IO.Path]::IsPathRooted($relative) -or $relative.Split('/') -contains '..') { $errors.Add("Caminho inválido: $relative"); continue }
    $absolute = [IO.Path]::GetFullPath((Join-Path $root $relative))
    if (-not $absolute.StartsWith([IO.Path]::GetFullPath($root) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { $errors.Add("Caminho fora da raiz: $relative"); continue }
    if (-not (Test-Path -LiteralPath $absolute -PathType Leaf)) { $errors.Add("Arquivo ausente: $relative"); continue }
    try {
        [xml]$svg = Get-Content -Raw -LiteralPath $absolute
        if ($svg.DocumentElement.LocalName -ne 'svg' -or -not $svg.DocumentElement.HasAttribute('viewBox')) { throw 'SVG sem raiz ou viewBox' }
    } catch { $errors.Add("SVG inválido '$relative': $($_.Exception.Message)"); continue }
    [void]$declared.Add($absolute)
    $runtimeIcon = [ordered]@{ key=$key; path=$relative; style=[string]$mapping.style; size=[int]$icons[$key].size; colorRole=[string]$icons[$key].colorRole; category=[string]$icons[$key].category }
    if ([string]$runtimeIcon.category -eq 'INTERFACE' -and [string]$mapping.source -eq 'mcp') {
        $svgAnalysis = Get-SvgPaintAnalysis -Path $absolute
        if ($svgAnalysis.colors.Count -gt 1 -or $svgAnalysis.fixedPaint.Count -gt 0 -or $svgAnalysis.gradients -gt 0 -or $svgAnalysis.fixedOpacity) {
            $errors.Add("SVG INTERFACE não monocromático '$relative': colors=$($svgAnalysis.colors -join ','); fixedPaint=$($svgAnalysis.fixedPaint -join ','); gradients=$($svgAnalysis.gradients); fixedOpacity=$($svgAnalysis.fixedOpacity)")
        }
    }
    $runtimeIcons.Add($runtimeIcon)
}
foreach ($unused in $sources.unused) {
    $relative = [string]$unused.path
    $absolute = [IO.Path]::GetFullPath((Join-Path $root $relative))
    if (-not (Test-Path -LiteralPath $absolute -PathType Leaf)) { $errors.Add("Arquivo unused ausente: $relative") } else { [void]$declared.Add($absolute) }
}
$actual = Get-ChildItem $root -Recurse -File -Filter '*.svg'
foreach ($file in $actual) {
    if (-not $declared.Contains($file.FullName) -and -not $declaredAssets.Contains($file.FullName)) { $errors.Add("SVG sem declaração: $([IO.Path]::GetRelativePath($root, $file.FullName))") }
}
foreach ($alias in $sources.aliases.GetEnumerator()) { if (-not $icons.ContainsKey([string]$alias.Value)) { $errors.Add("Alias órfão '$($alias.Key)' -> '$($alias.Value)'") } }
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
$manifest = [ordered]@{ schemaVersion=1; icons=$runtimeIcons.ToArray(); assets=$brandAssets.ToArray(); aliases=$sources.aliases }
$output = Join-Path $root 'icon-manifest.json'
$keyLines = foreach ($icon in $runtimeIcons) {
    $name = (($icon.key -split '[.-]') | ForEach-Object { $_.Substring(0,1).ToUpperInvariant() + $_.Substring(1) }) -join ''
    "    public const string $name = `"$($icon.key)`";"
}
$keyNames = foreach ($icon in $runtimeIcons) {
    $parts = $icon.key -split '[.-]'
    (($parts | ForEach-Object { $_.Substring(0,1).ToUpperInvariant() + $_.Substring(1) }) -join '')
}
$keySource = @"
// <auto-generated />
// Generated by scripts/Sync-IconManifest.ps1. Do not edit by hand.
namespace WinProvision.Store.Icons;

public static class IconKeys
{
$($keyLines -join "`n")
    public static readonly string[] All = [$((($keyNames | ForEach-Object { "IconKeys.$_" }) -join ', '))];
}

public enum AppIconKey
{
    $($keyNames -join ",`n    ")
}
"@
$generatedDirectory = Join-Path $repo 'src/WinProvision.Store/Icons/Generated'
$keysOutput = Join-Path $generatedDirectory 'IconKeys.g.cs'
$json = ConvertTo-Json -InputObject $manifest -Depth 12
if ($Validate) {
    if (-not (Test-Path $output)) { throw 'Manifesto runtime ausente; execute -Generate.' }
    $current = Get-Content -Raw $output | ConvertFrom-Json -AsHashtable | ConvertTo-Json -Depth 12
    if (($current -replace '\s','') -cne ($json -replace '\s','')) { throw 'Manifesto runtime desatualizado; execute -Generate.' }
    if (-not (Test-Path $keysOutput) -or ((Get-Content -Raw $keysOutput) -replace '\s','') -cne ($keySource -replace '\s','')) { throw 'Constantes de chaves desatualizadas; execute -Generate.' }
    Write-Output "Manifesto validado: $($runtimeIcons.Count) chaves, $($actual.Count) SVGs (inclui unused), $($sources.aliases.Count) aliases."
} else {
    New-Item -ItemType Directory -Force $generatedDirectory | Out-Null
    Set-Content -LiteralPath $output -Value $json -Encoding utf8NoBOM
    Set-Content -LiteralPath $keysOutput -Value $keySource -Encoding utf8NoBOM
    Write-Output "Manifesto gerado: $($runtimeIcons.Count) chaves, $($actual.Count) SVGs (inclui unused), $($sources.aliases.Count) aliases."
}
