[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $SourceMarkdown,
    [Parameter(Mandatory)] [string] $OutputJson
)

$ErrorActionPreference = 'Stop'
$rows = [System.Collections.Generic.List[object]]::new()
foreach ($line in Get-Content -LiteralPath $SourceMarkdown) {
    if ($line -notmatch '^\|\s*(0x[0-9A-Fa-f]{8})\s*\|\s*(-?\d+)\s*\|\s*([^|]+)\s*\|\s*([^|]+)\|') { continue }

    $hex = $Matches[1].ToLowerInvariant()
    $decimal = [long]$Matches[2]
    $symbol = $Matches[3].Trim()
    $description = $Matches[4].Trim()
    $category = if ($symbol -match 'ALREADY_INSTALLED|ALREADY_EXISTS') { 'AlreadyInstalled' }
        elseif ($symbol -match 'REBOOT_REQUIRED|REBOOT_INITIATED') { 'RebootRequired' }
        elseif ($symbol -match 'CANCEL|CTRL_SIGNAL') { 'Cancelled' }
        elseif ($symbol -match 'REQUIRES_ADMIN|ACCESS_DENIED') { 'PrivilegeInsufficient' }
        elseif ($symbol -match '_(INSTALL_UPGRADE_NOT_SUPPORTED|UPDATE_NOT_APPLICABLE|UPDATE_INSTALL_TECHNOLOGY_MISMATCH|UPGRADE_VERSION_UNKNOWN|UPGRADE_VERSION_NOT_NEWER)$') { 'NoApplicableUpgrade' }
        elseif ($symbol -match 'NO_APPLICABLE_INSTALLER|NO_APPLICABLE_UPGRADE') { 'NoApplicableInstaller' }
        elseif ($symbol -match 'NO_APPLICATIONS_FOUND|NO_MANIFEST_FOUND') { 'PackageNotFound' }
        elseif ($symbol -match 'MULTIPLE_APPLICATIONS_FOUND') { 'AmbiguousMatch' }
        elseif ($symbol -match 'HASH_MISMATCH|INTEGRITY') { 'IntegrityFailure' }
        elseif ($symbol -match 'DOWNLOAD') { 'DownloadFailure' }
        elseif ($symbol -match 'AGREEMENT') { 'AgreementRequired' }
        elseif ($symbol -match 'AUTHENTICATION') { 'AuthenticationRequired' }
        elseif ($symbol -match 'POLICY|BLOCKED') { 'PolicyBlocked' }
        elseif ($symbol -match 'SOURCE|CATALOG') { 'CatalogOrSourceFailure' }
        elseif ($symbol -match 'MANIFEST|YAML') { 'ManifestFailure' }
        elseif ($symbol -match 'INVALID_CL_ARGUMENTS|INVALID_OPTIONS') { 'InvalidRequest' }
        elseif ($symbol -match '_(INSTALL|UNINSTALL|REPAIR|SHELLEXEC)(_|$)') { 'InstallerFailure' }
        elseif ($symbol -match 'INTERNAL|FAILED|ERROR') { 'InternalFailure' }
        else { 'Unknown' }

    $rows.Add([pscustomobject]@{ Hex = $hex; Decimal = $decimal; Symbol = $symbol; Description = $description; Category = $category })
}

if ($rows.Count -eq 0) { throw 'No official return-code rows were parsed.' }
$data = [pscustomobject]@{
    Source = 'https://github.com/microsoft/winget-cli/blob/v1.29.380/doc/windows/package-manager/winget/returnCodes.md'
    Revision = '000f6b55151cb0f1afd2933bb54c62a4724b9ca8'
    Entries = $rows
}
$fullOutput = [System.IO.Path]::GetFullPath($OutputJson)
[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($fullOutput)) | Out-Null
$json = ConvertTo-Json -InputObject $data -Depth 6
[System.IO.File]::WriteAllText($fullOutput, $json, [System.Text.UTF8Encoding]::new($false))
Write-Output "Generated $($rows.Count) documented WinGet CLI return-code rows."
