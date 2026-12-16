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
    IReadOnlyList<PackageSource>? Sources = null)
{
    public string? Author { get; init; }
    public string? LicenseUrl { get; init; }
    public string? ManifestUrl { get; init; }
    public string? InstallerType { get; init; }
    public string? InstallerUrl { get; init; }
    public string? InstallerSha256 { get; init; }
    public string? ReleaseDate { get; init; }
    public string? ReleaseNotes { get; init; }
    public string? ReleaseNotesUrl { get; init; }
    public IReadOnlyList<string> Dependencies { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed record InstallRequest(
    PackageIdentity Identity,
    string? Version = null,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true,
    string? CustomArguments = null,
    bool Force = false)
{
    /// <summary>Executa o provedor como administrador (UAC). Provedores sem suporte ignoram.</summary>
    public bool RunElevated { get; init; }

    public bool SkipHashCheck { get; init; }
    public bool PreRelease { get; init; }
    public string? Architecture { get; init; }
    public string? InstallLocation { get; init; }

    /// <summary>Argumentos crus para a linha de comando do gerenciador (preenchidos pelo pipeline de opções).</summary>
    public IReadOnlyList<string> ExtraArguments { get; init; } = [];

    /// <summary>Opções escolhidas pelo chamador; nulo usa as salvas do pacote.</summary>
    public InstallOptions? Options { get; init; }
}

public sealed record UninstallRequest(
    PackageIdentity Identity,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true)
{
    /// <summary>Executa o provedor como administrador (UAC). Provedores sem suporte ignoram.</summary>
    public bool RunElevated { get; init; }

    /// <summary>Remove só esta versão, quando o provedor mantém várias (módulos PowerShell); nulo remove o pacote.</summary>
    public string? Version { get; init; }

    /// <summary>Remove também os dados do pacote, quando o provedor suportar.</summary>
    public bool RemoveData { get; init; }

    public IReadOnlyList<string> ExtraArguments { get; init; } = [];

    public InstallOptions? Options { get; init; }
}
