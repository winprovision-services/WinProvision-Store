function Get-WinGetComIdlSurface([string] $UpstreamRoot) {
    $paths = @(
        'src/Microsoft.Management.Deployment/PackageManager.idl'
        'src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl'
    )
    $pinnedHashes = @(
        '40371BAD9F2C7CCC693F8BBDC258FB51CF10E9117B72C6EF46273474F7C94CBA'
        'FC0E230D5ABE6DEFC71E60D3E88D72831CFCDF2B9F05D5CDFECA302C362E4F99'
    )
    $enums = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    [void] $enums.Add('Windows.Foundation.PropertyType')
    [void] $enums.Add('Windows.System.ProcessorArchitecture')
    $sources = for ($index = 0; $index -lt $paths.Count; $index++) {
        $path = $paths[$index]
        $text = (Get-Content -LiteralPath (Join-Path $UpstreamRoot $path) -Raw) -replace "\r\n", "`n"
        $hash = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData(
            [System.Text.Encoding]::UTF8.GetBytes($text)))
        if ($hash -ne $pinnedHashes[$index]) { throw "IDL hash mismatch for v1.29.380: $path ($hash)." }
        $content = $text -replace '(?m)//[^\r\n]*', ''
        foreach ($match in [regex]::Matches($content, '(?m)^    enum (\w+)')) {
            [void] $enums.Add($match.Groups[1].Value)
        }
        [pscustomobject]@{ Path = $path; Content = $content }
    }

    foreach ($source in $sources) {
        foreach ($type in [regex]::Matches($source.Content,
            '(?m)^    (?:runtimeclass|interface) (\w+)[^\r\n]*\r?\n    \{([\s\S]*?)^    \}')) {
            $owner = $type.Groups[1].Value
            $body = $type.Groups[2].Value
            $items = @(
                foreach ($member in [regex]::Matches($body, '(?m)^\s*event\s+([^;]+?)\s+(\w+)\s*;')) {
                    @{ Kind = 'Event'; Signature = $member.Groups[2].Value; ValueType = $member.Groups[1].Value }
                }
                if ($owner -notmatch '(Options|Arguments|Filter)$') {
                    foreach ($member in [regex]::Matches($body,
                        '(?m)^\s*([\w.<>,?\[\] ]+?)\s+(\w+)\s*\{\s*get\s*;\s*\}\s*;')) {
                        @{ Kind = 'ReadProperty'; Signature = $member.Groups[2].Value; ValueType = $member.Groups[1].Value }
                    }
                }
                $methods = foreach ($member in [regex]::Matches($body,
                    '(?m)^\s*([\w.<>,?\[\] ]+?)\s+(\w+)\s*\(([^()]*)\)\s*;')) {
                    [pscustomobject]@{
                        Name = $member.Groups[2].Value
                        ValueType = $member.Groups[1].Value
                        Parameters = ($member.Groups[3].Value.Trim() -replace '\s+', ' ')
                    }
                }
                foreach ($group in ($methods | Group-Object Name | Where-Object Count -gt 1)) {
                    foreach ($method in $group.Group) {
                        @{ Kind = 'Overload'; Signature = "$($method.Name)($($method.Parameters))"; ValueType = $method.ValueType }
                    }
                }
            )
            foreach ($item in $items) {
                $valueType = ($item.ValueType.Trim() -replace '^static\s+', '' -replace '\s+', ' ')
                [pscustomobject]@{
                    Owner = $owner
                    Kind = $item.Kind
                    Signature = $item.Signature
                    ValueType = $valueType
                    ReturnEnums = @([regex]::Matches($valueType, '[\w.]+') | ForEach-Object Value |
                        Where-Object { $enums.Contains($_) } | Sort-Object -Unique)
                    Path = $source.Path
                    Key = "$owner.$($item.Signature)"
                }
            }
        }
    }
}
