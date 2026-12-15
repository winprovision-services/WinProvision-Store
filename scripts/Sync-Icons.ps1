# Sincroniza o catálogo semântico de ícones de src/Platform/Platform.Icons/Assets/Icons.
# Port adaptado de scripts/Sync-IconManifest.ps1 (repositório legado). Diferença deliberada: não gera constantes C#
# (IconKeys.g.cs), porque a camada de interface gráfica ainda não existe nesta etapa.
#   -Generate : valida as fontes e grava icon-manifest.json.
#   -Validate : falha se o manifesto gravado estiver desatualizado ou se alguma fonte violar o contrato.
[CmdletBinding()]
param([switch]$Generate, [switch]$Validate)

$ErrorActionPreference = 'Stop'
if ($Generate -eq $Validate) { throw 'Use exatamente um: -Generate ou -Validate.' }

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$root = Join-Path $repo 'src/Platform/Platform.Icons/Assets/Icons'
$definitions = Get-Content -Raw -Encoding utf8 (Join-Path $root 'icons.json') | ConvertFrom-Json -AsHashtable
$sources = Get-Content -Raw -Encoding utf8 (Join-Path $root 'icon-sources.json') | ConvertFrom-Json -AsHashtable
$errors = [Collections.Generic.List[string]]::new()

function Get-SvgPaintAnalysis([string]$Path) {
    [xml]$svg = Get-Content -Raw -LiteralPath $Path
    $colors = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $fixedOpacity = $false
    foreach ($element in @($svg.SelectNodes('//*'))) {
        foreach ($attribute in $element.Attributes) {
            if ($attribute.LocalName -in @('fill', 'stroke', 'stop-color', 'flood-color', 'color')) {
                $value = $attribute.Value.Trim()
                if ($value -notmatch '^(none|currentColor|inherit|transparent|url\()') { [void]$colors.Add($value) }
            }
            if ($attribute.LocalName -match 'opacity$' -and $attribute.Value.Trim() -notin @('1', '1.0', '1.00', '100%')) { $fixedOpacity = $true }
        }
        foreach ($declaration in ($element.GetAttribute('style') -split ';')) {
            if ($declaration -match '^\s*(fill|stroke|stop-color|flood-color|color)\s*:\s*([^;]+)') {
                $value = $Matches[2].Trim()
                if ($value -notmatch '^(none|currentColor|inherit|transparent|url\()') { [void]$colors.Add($value) }
            }
            if ($declaration -match 'opacity\s*:\s*(?!1(?:\.0+)?\s*(?:$)|100%)[^;]+') { $fixedOpacity = $true }
        }
    }
    return [pscustomobject]@{
        colors = @($colors)
        gradients = @($svg.SelectNodes('//*[local-name()="linearGradient" or local-name()="radialGradient"]')).Count
        fixedOpacity = $fixedOpacity
    }
}

# Chaves semânticas: únicas, no padrão do icons.schema.json, com desenho e mapeamento correspondentes.
$icons = @{}
foreach ($entry in $definitions.icons) {
    $key = [string]$entry.key
    if ($key -cnotmatch '^[a-z][a-z0-9.-]*$') { $errors.Add("Chave fora do padrão: $key"); continue }
    if ($icons.ContainsKey($key)) { $errors.Add("Chave duplicada: $key"); continue }
    $icons[$key] = $entry
}
$mappings = @{}
foreach ($entry in $sources.icons) {
    $key = [string]$entry.key
    if ($mappings.ContainsKey($key)) { $errors.Add("Mapeamento duplicado: $key"); continue }
    $mappings[$key] = $entry
}
foreach ($key in $icons.Keys) { if (-not $mappings.ContainsKey($key)) { $errors.Add("Desenho ausente: $key") } }
foreach ($key in $mappings.Keys) { if (-not $icons.ContainsKey($key)) { $errors.Add("Mapeamento órfão: $key") } }

$assetRoot = [IO.Path]::GetFullPath($root) + [IO.Path]::DirectorySeparatorChar
$declared = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$runtimeIcons = [Collections.Generic.List[object]]::new()

foreach ($entry in $definitions.icons) {
    if (-not $entry.ContainsKey('category') -or [string]$entry.category -notin @('INTERFACE', 'MARCA')) {
        $errors.Add("Categoria inválida ou ausente: $($entry.key)")
    }
}

foreach ($key in $icons.Keys | Sort-Object) {
    $mapping = $mappings[$key]
    $relative = [string]$mapping.path
    if ([IO.Path]::IsPathRooted($relative) -or $relative.Split('/') -contains '..') { $errors.Add("Caminho inválido: $relative"); continue }
    $absolute = [IO.Path]::GetFullPath((Join-Path $root $relative))
    if (-not $absolute.StartsWith($assetRoot, [StringComparison]::OrdinalIgnoreCase)) { $errors.Add("Caminho fora da raiz: $relative"); continue }
    if (-not (Test-Path -LiteralPath $absolute -PathType Leaf)) { $errors.Add("Arquivo ausente: $relative"); continue }
    try {
        [xml]$svg = Get-Content -Raw -LiteralPath $absolute
        if ($svg.DocumentElement.LocalName -ne 'svg' -or -not $svg.DocumentElement.HasAttribute('viewBox')) { throw 'SVG sem raiz ou viewBox' }
    } catch { $errors.Add("SVG inválido '$relative': $($_.Exception.Message)"); continue }
    [void]$declared.Add($absolute)
    $runtimeIcon = [ordered]@{ key=$key; path=$relative; style=[string]$mapping.style; size=[int]$icons[$key].size; colorRole=[string]$icons[$key].colorRole; category=[string]$icons[$key].category }
    if ([string]$runtimeIcon.category -eq 'INTERFACE' -and [string]$mapping.source -eq 'mcp') {
        $analysis = Get-SvgPaintAnalysis -Path $absolute
        if ($analysis.colors.Count -gt 1 -or $analysis.gradients -gt 0 -or $analysis.fixedOpacity) {
            $errors.Add("SVG INTERFACE não monocromático '$relative': colors=$($analysis.colors -join ','); gradients=$($analysis.gradients); fixedOpacity=$($analysis.fixedOpacity)")
        }
    }
    $runtimeIcons.Add($runtimeIcon)
}

foreach ($unused in $sources.unused) {
    $relative = [string]$unused.path
    $absolute = [IO.Path]::GetFullPath((Join-Path $root $relative))
    if (-not (Test-Path -LiteralPath $absolute -PathType Leaf)) { $errors.Add("Arquivo unused ausente: $relative") } else { [void]$declared.Add($absolute) }
}

$actual = @(Get-ChildItem $root -Recurse -File -Filter '*.svg')
foreach ($file in $actual) {
    if (-not $declared.Contains($file.FullName)) { $errors.Add("SVG sem declaração: $([IO.Path]::GetRelativePath($root, $file.FullName))") }
}
foreach ($alias in $sources.aliases.GetEnumerator()) {
    if (-not $icons.ContainsKey([string]$alias.Value)) { $errors.Add("Alias órfão '$($alias.Key)' -> '$($alias.Value)'") }
}
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }

$manifest = [ordered]@{ schemaVersion=1; icons=$runtimeIcons.ToArray(); aliases=$sources.aliases }
$json = ConvertTo-Json -InputObject $manifest -Depth 12
$output = Join-Path $root 'icon-manifest.json'

if ($Validate) {
    if (-not (Test-Path $output)) { throw 'Manifesto runtime ausente; execute -Generate.' }
    $current = Get-Content -Raw -Encoding utf8 $output | ConvertFrom-Json -AsHashtable | ConvertTo-Json -Depth 12
    if (($current -replace '\s','') -cne ($json -replace '\s','')) { throw 'Manifesto runtime desatualizado; execute -Generate.' }
    Write-Output "Manifesto validado: $($runtimeIcons.Count) chaves, $($actual.Count) SVGs, $($sources.aliases.Count) aliases."
} else {
    [IO.File]::WriteAllText($output, $json + "`n", [Text.UTF8Encoding]::new($false))
    Write-Output "Manifesto gerado: $($runtimeIcons.Count) chaves, $($actual.Count) SVGs, $($sources.aliases.Count) aliases."
}
