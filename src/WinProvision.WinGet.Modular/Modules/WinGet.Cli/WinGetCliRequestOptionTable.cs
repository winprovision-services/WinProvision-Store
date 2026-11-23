using WinProvision.LiteralPolicy;

namespace WinProvision.Modules.WinGet.Cli;

[DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/search")]
internal static class WinGetCliRequestOptionTable
{
    public const string Id = "id";
    public const string Source = "source";
    public const string Version = "version";
    public const string Action = "action";
    public const string Prefix = "--";
}
