param([Parameter(Mandatory)][string] $UpstreamRoot)
$ErrorActionPreference = 'Stop'
$source = Join-Path $UpstreamRoot 'src'
$document = Join-Path $UpstreamRoot 'doc/windows/package-manager/winget/returnCodes.md'
$symbols = @(Get-Content -LiteralPath $document | ForEach-Object {
    if ($_ -match '^\|\s*0x[\da-f]+\s*\|\s*-?\d+\s*\|\s*(\w+)') { $Matches[1] }
})
$pattern = '\b(?:' + ($symbols -join '|') + ')\b'
$sites = @{}
& rg --json --glob '*.cpp' --glob '*.h' $pattern $source | ForEach-Object {
    $event = ConvertFrom-Json $_
    if ($event.type -ne 'match') { return }
    $data = $event.data
    $file = [IO.Path]::GetRelativePath($UpstreamRoot, $data.path.text).Replace('\', '/')
    foreach ($symbol in ($data.submatches.match.text | Select-Object -Unique)) {
        if (-not $sites.ContainsKey($symbol)) { $sites[$symbol] = [Collections.Generic.List[object]]::new() }
        $sites[$symbol].Add([pscustomobject]@{ File=$file; Line=$data.line_number; Text=$data.lines.text.Trim() })
    }
}
if ($LASTEXITCODE -gt 1) { throw "rg returned $LASTEXITCODE" }
foreach ($symbol in $symbols) {
    [pscustomobject]@{ Symbol=$symbol; References=@($sites[$symbol] | ForEach-Object { $_ }) }
}
