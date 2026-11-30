using System.Text.RegularExpressions;

namespace WinProvision.Copy;

public static partial class CopyRules
{
    public static bool Fits(CopyRole role, string model) => role switch
    {
        CopyRole.Title => Words().Count(model) <= 4,
        CopyRole.Action => Words().Count(model) <= 2,
        CopyRole.MenuAction => Words().Count(model) <= 3,
        CopyRole.Subtitle => model.Length <= 60,
        CopyRole.Status => model.Length <= 30,
        CopyRole.Hint => model.Length <= 50,
        CopyRole.DialogMessage => true,
        CopyRole.TechnicalDetail => true,
        _ => false
    };

    public static bool HasRestrictedTerm(CopyRole role, string model) =>
        role != CopyRole.TechnicalDetail && RestrictedTerms().IsMatch(model);

    [GeneratedRegex(@"\{\w+\}|[\p{L}\p{N}]+(?:-[\p{L}\p{N}]+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    [GeneratedRegex(@"\b(?:WinGet CLI|WinGet COM|Elevator|CLI|(?-i:COM)|hash|ACL|PID|STDERR|fallback|HRESULT|SHA-256|Force Uninstall)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex RestrictedTerms();
}
