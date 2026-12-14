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

/// <summary>
/// A package source (repository/feed) known to a provider, e.g. WinGet "winget"/"msstore" or a Chocolatey feed.
/// </summary>
public sealed record PackageSource(
    string ProviderId,
    string Name,
    string? Url = null,
    bool IsTrusted = false);

/// <summary>
/// Full metadata for a single package, returned by show/details queries.
/// </summary>
public sealed record PackageDetails(
    PackageIdentity Identity,
    string Name,
    string Version,
    string? Publisher = null,
    string? Description = null,
    string? Homepage = null,
    string? License = null,
    IReadOnlyList<PackageSource>? Sources = null);

public sealed record InstallRequest(
    PackageIdentity Identity,
    string? Version = null,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true,
    string? CustomArguments = null,
    bool Force = false);

public sealed record UninstallRequest(
    PackageIdentity Identity,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true);
