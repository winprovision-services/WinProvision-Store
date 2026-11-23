using WinProvision.Providers.WinGet.Cli.Parsing;

namespace WinProvision.Store.Services;

internal static class UninstallInventoryGuard
{
    internal const int AmbiguousCode = unchecked((int)0xA0040002);
    internal const int UnconfirmedCode = unchecked((int)0xA0040003);

    internal static int Check(string id, bool listed, string output)
    {
        if (!listed || !WinGetCliUpgradeTableParser.TryParse(output, out var rows, false, true))
            return UnconfirmedCode;

        int matches = rows.Count(row => string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase));
        return matches > 1 ? AmbiguousCode : matches == 1 && rows.Count == 1 ? 0 : UnconfirmedCode;
    }
}
