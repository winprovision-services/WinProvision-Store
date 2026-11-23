param(
    [Parameter(Mandatory)][string] $Repository,
    [Parameter(Mandatory)][string[]] $Symbol,
    [version] $Through = '1.29.380',
    [switch] $StableOnly
)
$ErrorActionPreference = 'Stop'
$remaining = [Collections.Generic.HashSet[string]]::new([string[]]$Symbol, [StringComparer]::Ordinal)
$tags = foreach ($tag in (git -C $Repository tag --list)) {
    if ($tag -match '^v(\d+\.\d+\.\d+)(-preview)?$' -and [version]$Matches[1] -le $Through) {
        [pscustomobject]@{ Tag=$tag; Version=[version]$Matches[1]; Prerelease=[bool]$Matches[2] }
    }
}
if ($LASTEXITCODE -ne 0) { throw "git tag exit=$LASTEXITCODE" }
$path = 'src/AppInstallerCLICore/Argument.cpp'
foreach ($entry in ($tags | Sort-Object Version,@{Expression={$_.Prerelease};Descending=$true})) {
    if ($StableOnly -and $entry.Prerelease) { continue }
    $lines = @(git -C $Repository show "$($entry.Tag):$path" 2>&1)
    if ($LASTEXITCODE -ne 0) {
        if ($lines -notmatch 'does not exist in|exists on disk, but not in') {
            throw ($lines -join [Environment]::NewLine)
        }
        continue
    }
    for ($index=0; $index -lt $lines.Count; $index++) {
        if ($lines[$index] -match '^\s*case (?:Execution::)?Args::Type::(\w+):') {
            $name = $Matches[1]
            if (!$remaining.Contains($name) -or $index + 1 -ge $lines.Count) { continue }
            if ($lines[$index+1] -notmatch '\breturn\s*(?:\{\s*type,\s*|Argument\s*\{\s*)"([^"]+)"') { continue }
            $remaining.Remove($name) | Out-Null
            [pscustomobject]@{ Symbol=$name; Argument=$Matches[1]; Tag=$entry.Tag; Line=($index+1);
                Source="https://github.com/microsoft/winget-cli/blob/$($entry.Tag)/$path#L$($index+1)" }
        }
    }
    if ($remaining.Count -eq 0) { break }
}
foreach ($name in $remaining) {
    [pscustomobject]@{ Symbol=$name; Tag=$null; Source=$null; State='HIPÓTESE' }
}
