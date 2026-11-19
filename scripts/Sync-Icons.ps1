[CmdletBinding(DefaultParameterSetName = 'Validate')]
param(
    [Parameter(ParameterSetName = 'Validate', Mandatory = $true)] [switch] $Validate,
    [Parameter(ParameterSetName = 'Generate', Mandatory = $true)] [switch] $Generate
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$iconsRoot = Join-Path $repo 'src/WinProvision.Store/Assets/Icons'
$configPath = Join-Path $iconsRoot 'icons.json'
$libraryPath = Join-Path $iconsRoot 'fluent/library.json'
$generated = Join-Path $repo 'src/WinProvision.Store/Icons/Generated'
$icons = Get-Content -Raw $configPath | ConvertFrom-Json -AsHashtable
$library = Get-Content -Raw $libraryPath | ConvertFrom-Json -AsHashtable

function Escape-CsString([string] $Value) {
    return ConvertTo-Json -InputObject $Value -Compress
}

$errors = [System.Collections.Generic.List[string]]::new()
if ($icons.schemaVersion -ne 1 -or $library.schemaVersion -ne 1) { $errors.Add('A versão do JSON de ícones não é suportada.') }
if ($icons.activeLibrary -ne 'fluent') { $errors.Add('Esta entrega deve usar a biblioteca Fluent.') }
$functions = @{}
foreach ($entry in $icons.icons) {
    $key = [string]$entry.key
    if ([string]::IsNullOrWhiteSpace($key) -or $functions.ContainsKey($key)) { $errors.Add("Chave vazia ou duplicada: '$key'."); continue }
    if ($entry.size -notin 16,20,24) { $errors.Add("Tamanho inválido em '$key': $($entry.size).") }
    if ($entry.colorRole -notin 'primary','secondary','tertiary','accent','success','warning','critical','onAccent') { $errors.Add("Papel de cor inválido em '$key': $($entry.colorRole).") }
    $functions[$key] = $entry
}
$drawings = @{}
foreach ($entry in $library.icons) {
    $key = [string]$entry.key
    $path = [string]$entry.file
    if (-not $functions.ContainsKey($key)) { $errors.Add("Desenho sem função registrada: '$key'.") }
    if ($drawings.ContainsKey($key)) { $errors.Add("Chave de desenho duplicada: '$key'."); continue }
    if ([IO.Path]::IsPathRooted($path) -or $path.Contains('..')) { $errors.Add("Caminho não permitido em '$key': '$path'."); continue }
    $fullPath = Join-Path (Join-Path $iconsRoot 'fluent') $path
    if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) { $errors.Add("SVG ausente para '$key': '$path'."); continue }
    try {
        $xml = [System.Xml.XmlDocument]::new()
        $xml.XmlResolver = $null
        $xml.Load($fullPath)
        $root = $xml.DocumentElement
        if ($root.LocalName -ne 'svg' -or $root.GetAttribute('viewBox') -ne '0 0 24 24') { throw 'O SVG precisa ter viewBox 0 0 24 24.' }
        $paths = [System.Collections.Generic.List[object]]::new()
        foreach ($node in $root.SelectNodes("//*[local-name()='path']")) {
            if ($node.HasAttribute('transform') -or $node.HasAttribute('style')) { throw 'transform e style em path não são aceitos.' }
            $d = $node.GetAttribute('d')
            if ([string]::IsNullOrWhiteSpace($d)) { throw 'path sem atributo d.' }
            if ([regex]::IsMatch($d, '[^AaCcHhLlMmQqSsVvZz0-9eE+.,\s-]')) { throw 'O path usa caracteres ou comandos SVG não suportados.' }
            $rule = $node.GetAttribute('fill-rule')
            if ([string]::IsNullOrWhiteSpace($rule)) { $rule = 'nonzero' }
            if ($rule -notin 'nonzero','evenodd') { throw "fill-rule não suportado: $rule" }
            $paths.Add(@{ data = $d; fillRule = $rule })
        }
        if ($paths.Count -eq 0) { throw 'O SVG precisa conter ao menos um path.' }
        if (@($paths | ForEach-Object { $_.fillRule } | Sort-Object -Unique).Count -gt 1) { throw 'Um desenho não pode misturar regras de preenchimento.' }
        if ($root.SelectNodes("//*[local-name()='g' and @transform] | //*[(local-name()='svg' or local-name()='path') and @transform]").Count -gt 0) { throw 'transform não é aceito nesta versão do gerador.' }
        $drawings[$key] = @{ entry = $entry; paths = $paths.ToArray() }
    } catch { $errors.Add("SVG inválido em '$key': $($_.Exception.Message)") }
}
foreach ($key in $functions.Keys) { if (-not $drawings.ContainsKey($key)) { $errors.Add("A função '$key' não tem desenho Fluent.") } }
if (-not (Test-Path (Join-Path $iconsRoot 'fluent/LICENSE'))) { $errors.Add('A licença MIT dos ícones Fluent está ausente.') }
$declaredFiles = @($library.icons | ForEach-Object { [IO.Path]::GetFullPath((Join-Path (Join-Path $iconsRoot 'fluent') $_.file)) })
$actualFiles = @(Get-ChildItem (Join-Path $iconsRoot 'fluent') -Recurse -File -Filter '*.svg' | ForEach-Object { $_.FullName })
foreach ($file in $actualFiles) { if ($file -notin $declaredFiles) { $errors.Add("SVG não utilizado: $([IO.Path]::GetRelativePath((Join-Path $iconsRoot 'fluent'), $file)).") } }
if ($errors.Count -gt 0) { throw ($errors -join [Environment]::NewLine) }

if ($Validate) {
    if (-not (Test-Path $generated)) { throw 'Os arquivos gerados não existem. Execute scripts/Sync-Icons.ps1 -Generate.' }
    $before = Get-Content -Raw (Join-Path $generated 'AppIcons.g.cs')
    $beforeGeometries = Get-Content -Raw (Join-Path $generated 'Geometries.fluent.g.cs')
    # Regenerate in memory and compare without writing to detect stale generated files.
    $Generate = $true
    $validateOnly = $true
}

if ($Generate) {
    $definitions = [System.Collections.Generic.List[string]]::new()
    foreach ($entry in $icons.icons) {
        $key = [string]$entry.key
        $drawing = $drawings[$key]
        $paths = @($drawing.paths | ForEach-Object { "new AppIconPath($((Escape-CsString $_.data)), AppIconFillRule.$($_.fillRule))" }) -join ', '
        $definitions.Add("        [$((Escape-CsString $key))] = new AppIconDefinition($($entry.size), AppIconColorRole.$($entry.colorRole), [$paths]),")
    }
    $source = @"
// <auto-generated />
// Generated by scripts/Sync-Icons.ps1. Do not edit by hand.
namespace WinProvision.Store.Icons.Generated;

internal enum AppIconColorRole { primary, secondary, tertiary, accent, success, warning, critical, onAccent }
internal enum AppIconFillRule { nonzero, evenodd }
internal sealed record AppIconPath(string Data, AppIconFillRule FillRule);
internal sealed record AppIconDefinition(int Size, AppIconColorRole ColorRole, AppIconPath[] Paths);
internal static class AppIcons
{
    internal static readonly System.Collections.Generic.IReadOnlyDictionary<string, AppIconDefinition> All =
        new System.Collections.Generic.Dictionary<string, AppIconDefinition>(System.StringComparer.Ordinal)
    {
$($definitions -join "`n")
    };
}
"@
    $geometryCases = [System.Collections.Generic.List[string]]::new()
    foreach ($key in $functions.Keys | Sort-Object) {
        $array = @($drawings[$key].paths | ForEach-Object { "new AppIconPath($((Escape-CsString $_.data)), AppIconFillRule.$($_.fillRule))" }) -join ', '
        $geometryCases.Add("            [$((Escape-CsString $key))] = [$array],")
    }
    $geometrySource = @"
// <auto-generated />
// Generated by scripts/Sync-Icons.ps1. Do not edit by hand.
namespace WinProvision.Store.Icons.Generated;

internal static class AppIconGeometryData
{
    internal static readonly System.Collections.Generic.IReadOnlyDictionary<string, AppIconPath[]> All =
        new System.Collections.Generic.Dictionary<string, AppIconPath[]>(System.StringComparer.Ordinal)
    {
$($geometryCases -join "`n")
    };
}
"@
    if ($validateOnly) {
        $normalizeNewlines = { param([string] $Text) $Text.Replace("`r`n", "`n").TrimEnd("`n") }
        $normalizedBefore = & $normalizeNewlines $before
        $normalizedSource = & $normalizeNewlines $source
        $normalizedBeforeGeometries = & $normalizeNewlines $beforeGeometries
        $normalizedGeometrySource = & $normalizeNewlines $geometrySource
        if ($normalizedBefore -cne $normalizedSource -or $normalizedBeforeGeometries -cne $normalizedGeometrySource) {
            $sourceDifference = -1
            for ($index = 0; $index -lt [Math]::Min($normalizedBefore.Length, $normalizedSource.Length); $index++) {
                if ($normalizedBefore[$index] -cne $normalizedSource[$index]) { $sourceDifference = $index; break }
            }
            $geometryDifference = -1
            for ($index = 0; $index -lt [Math]::Min($normalizedBeforeGeometries.Length, $normalizedGeometrySource.Length); $index++) {
                if ($normalizedBeforeGeometries[$index] -cne $normalizedGeometrySource[$index]) { $geometryDifference = $index; break }
            }
            throw "Arquivos gerados desatualizados. AppIcons diff=$sourceDifference ($($normalizedBefore.Length)/$($normalizedSource.Length)); geometries diff=$geometryDifference ($($normalizedBeforeGeometries.Length)/$($normalizedGeometrySource.Length)). Execute -Generate."
        }
        Write-Output "Ícones validados: $($icons.icons.Count) funções, $($library.icons.Count) desenhos, arquivos gerados atualizados."
    } else {
        New-Item -ItemType Directory -Force $generated | Out-Null
        Set-Content -LiteralPath (Join-Path $generated 'AppIcons.g.cs') -Value $source -Encoding utf8NoBOM
        Set-Content -LiteralPath (Join-Path $generated 'Geometries.fluent.g.cs') -Value $geometrySource -Encoding utf8NoBOM
        Write-Output "Ícones gerados: $($icons.icons.Count) funções, $($library.icons.Count) desenhos."
    }
}

