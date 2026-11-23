param(
    [Parameter(Mandatory)][string[]] $Term,
    [version] $Through = '1.29.380'
)
$ErrorActionPreference = 'Stop'
for ($page = 1; ; $page++) {
    $releases = Invoke-RestMethod "https://api.github.com/repos/microsoft/winget-cli/releases?per_page=100&page=$page"
    foreach ($release in $releases) {
        $version = $null
        if ($release.draft -or $release.prerelease -or
            -not [version]::TryParse($release.tag_name.TrimStart('v'), [ref] $version) -or $version -gt $Through) { continue }
        foreach ($termValue in $Term) {
            foreach ($line in ($release.body -split '\r?\n')) {
                if ($line.Contains($termValue, [StringComparison]::OrdinalIgnoreCase)) {
                    [pscustomobject]@{ Term=$termValue; Version=$version; Source=$release.html_url; Candidate=$line.Trim() }
                }
            }
        }
    }
    if ($releases.Count -lt 100) { break }
}
