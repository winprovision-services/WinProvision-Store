namespace WinProvision.Contracts.Packages;

public enum PackageScope
{
    Default = 0,
    User = 1,
    Machine = 2
}

public sealed record PackageIdentity(
    string ProviderId,
    string PackageId,
    string? Source = null);

public sealed record PackageSearchResult(
    PackageIdentity Identity,
    string Name,
    string Version,
    string? Publisher = null,
    string? Description = null);

public sealed record InstalledPackage(
    PackageIdentity Identity,
    string Name,
    string InstalledVersion,
    string? AvailableVersion = null,
    PackageScope Scope = PackageScope.Default);

public sealed record InstallRequest(
    PackageIdentity Identity,
    string? Version = null,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true,
    string? CustomArguments = null);

public sealed record UninstallRequest(
    PackageIdentity Identity,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true);
