using WinProvision.Engine.Base.NuGet;

namespace WinProvision.Engine.Base.PowerShell;

/// <summary>Validation and quoting of every value that goes into a PowerShell script.</summary>
public static class PowerShellSyntax
{
    public static bool IsValidPackageId(string? id) => NuGetLiteClient.IsValidPackageId(id);

    public static bool IsValidVersion(string? version) =>
        version is { Length: > 0 } && char.IsAsciiDigit(version[0])
        && version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+');

    public static bool IsValidSourceName(string? name) =>
        name is { Length: > 0 } && name[0] != '-' && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ' ');

    /// <summary>Single-quoted literal; PowerShell escapes its quote characters (including typographic ones) by doubling.</summary>
    public static string Literal(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return "'" + string.Concat(value.Select(c => c is '\'' or '‘' or '’' or '‚' or '‛' ? $"{c}{c}" : c.ToString())) + "'";
    }

    /// <summary>
    /// Splits user-supplied extra arguments. Only plain parameter names and values pass (plus <c>:$true</c>/<c>:$false</c>):
    /// anything PowerShell could interpret as code returns null, because these may run elevated and can come from a
    /// shared bundle.
    /// </summary>
    public static IReadOnlyList<string>? ParseCustomArguments(string? arguments)
    {
        var tokens = (arguments ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tokens.All(IsPlainToken) ? tokens : null;
    }

    private static bool IsPlainToken(string token)
    {
        foreach (var suffix in (string[])[":$true", ":$false"])
        {
            if (token.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                token = token[..^suffix.Length];
                break;
            }
        }

        return token.All(c => char.IsAsciiLetterOrDigit(c) || "-_.:\\".Contains(c));
    }
}
