using WinProvision.LiteralPolicy;

namespace WinProvision.Packages.Contracts;

[DocumentedTable("https://learn.microsoft.com/en-us/windows/package-manager/winget/source")]
public static class PackageSourceDefaults
{
    public const string DefaultSource = "winget";
    public const string IdOption = "id";
    public const string QueryOption = "query";
}
