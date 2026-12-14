using System.Globalization;

namespace WinProvision.Engine.Base.Versioning;

/// <summary>
/// Tolerant semantic version ordering for package versions (e.g. <c>1.2.3</c>, <c>v2.0</c>, <c>1.0.0-beta.2</c>).
/// Rules: a leading <c>v</c> and build metadata (<c>+...</c>) are ignored; missing numeric segments count as zero;
/// numeric segments compare by value; a pre-release is lower than the matching release; <c>null</c> sorts lowest.
/// </summary>
public static class VersionComparer
{
    public static int Compare(string? left, string? right)
    {
        if (left is null || right is null)
            return (left is null ? 0 : 1).CompareTo(right is null ? 0 : 1);

        var a = Split(left);
        var b = Split(right);

        int core = CompareCore(a.Core, b.Core);
        if (core != 0)
            return core;

        return ComparePreRelease(a.PreRelease, b.PreRelease);
    }

    /// <summary>Returns the versions ordered from highest to lowest, without exact duplicates.</summary>
    public static IReadOnlyList<string> SortDescending(IEnumerable<string> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);

        var distinct = new HashSet<string>(versions, StringComparer.OrdinalIgnoreCase).ToList();
        distinct.Sort((x, y) => Compare(y, x));
        return distinct;
    }

    private static (string[] Core, string[] PreRelease) Split(string version)
    {
        var text = version.Trim();
        if (text.Length > 0 && (text[0] == 'v' || text[0] == 'V'))
            text = text[1..];

        int plus = text.IndexOf('+');
        if (plus >= 0)
            text = text[..plus];

        int dash = text.IndexOf('-');
        string corePart = dash >= 0 ? text[..dash] : text;
        string preRelease = dash >= 0 ? text[(dash + 1)..] : string.Empty;

        string[] core = corePart.Length == 0
            ? Array.Empty<string>()
            : corePart.Split('.', StringSplitOptions.None);
        string[] pre = preRelease.Length == 0
            ? Array.Empty<string>()
            : preRelease.Split('.', StringSplitOptions.None);

        return (core, pre);
    }

    private static int CompareCore(string[] a, string[] b)
    {
        int length = Math.Max(a.Length, b.Length);
        for (int i = 0; i < length; i++)
        {
            string x = i < a.Length ? a[i] : "0";
            string y = i < b.Length ? b[i] : "0";

            int comparison = CompareIdentifier(x, y);
            if (comparison != 0)
                return comparison;
        }

        return 0;
    }

    private static int ComparePreRelease(string[] a, string[] b)
    {
        // A release (no pre-release tag) is greater than any pre-release of the same core version.
        if (a.Length == 0 || b.Length == 0)
            return b.Length.CompareTo(a.Length);

        int shared = Math.Min(a.Length, b.Length);
        for (int i = 0; i < shared; i++)
        {
            int comparison = CompareIdentifier(a[i], b[i]);
            if (comparison != 0)
                return comparison;
        }

        return a.Length.CompareTo(b.Length);
    }

    private static int CompareIdentifier(string x, string y)
    {
        bool xNumeric = IsNumeric(x);
        bool yNumeric = IsNumeric(y);

        if (xNumeric && yNumeric)
            return CompareNumeric(x, y);

        // Numeric identifiers sort before alphanumeric ones (SemVer precedence rule).
        if (xNumeric != yNumeric)
            return xNumeric ? -1 : 1;

        return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNumeric(string value)
    {
        if (value.Length == 0)
            return false;

        foreach (var ch in value)
        {
            if (ch < '0' || ch > '9')
                return false;
        }

        return true;
    }

    private static int CompareNumeric(string x, string y)
    {
        // Compare by magnitude without parsing, so arbitrarily long segments cannot overflow.
        var xt = x.TrimStart('0');
        var yt = y.TrimStart('0');

        int byLength = xt.Length.CompareTo(yt.Length);
        if (byLength != 0)
            return byLength;

        return string.CompareOrdinal(xt, yt) switch
        {
            < 0 => -1,
            > 0 => 1,
            _ => 0
        };
    }
}
