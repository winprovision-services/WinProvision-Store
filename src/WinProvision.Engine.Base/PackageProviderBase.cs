using WinProvision.Contracts.Packages;
using WinProvision.Engine.Base.Caching;
using WinProvision.Engine.Base.Versioning;

namespace WinProvision.Engine.Base;

/// <summary>Coarse health state of a package provider, updated by its orchestrator after each probe.</summary>
public enum ProviderHealth
{
    Unknown = 0,
    Healthy = 1,
    Degraded = 2,
    Unavailable = 3
}

/// <summary>
/// Shared lifecycle for package providers: installed-snapshot caching with TTL, install idempotency checks,
/// and a health state. Concrete orchestrators supply the provider-specific queries; this base holds no
/// knowledge of any particular package manager.
/// </summary>
public abstract class PackageProviderBase
{
    private readonly object _healthLock = new();
    private ProviderHealth _health = ProviderHealth.Unknown;

    protected PackageProviderBase(string providerId, TimeSpan? snapshotTtl = null, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ProviderId = providerId;
        InstalledSnapshot = new SnapshotCache<IReadOnlyList<InstalledPackage>>(snapshotTtl, clock);
    }

    public string ProviderId { get; }

    /// <summary>Cache of the installed-packages listing; shared by queries and invalidated after mutations.</summary>
    public SnapshotCache<IReadOnlyList<InstalledPackage>> InstalledSnapshot { get; }

    public ProviderHealth Health
    {
        get
        {
            lock (_healthLock)
            {
                return _health;
            }
        }
    }

    protected void SetHealth(ProviderHealth health)
    {
        lock (_healthLock)
        {
            _health = health;
        }
    }

    /// <summary>
    /// Call after any install, upgrade or uninstall so the next listing reflects the change.
    /// </summary>
    protected void InvalidateSnapshot() => InstalledSnapshot.Invalidate();

    /// <summary>
    /// True when the package is already installed (and, if a version is requested, at that exact version).
    /// Lets an install be skipped safely when it is repeated.
    /// </summary>
    public static bool IsAlreadySatisfied(
        IEnumerable<InstalledPackage> installed,
        PackageIdentity identity,
        string? requestedVersion = null)
    {
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(identity);

        foreach (var package in installed)
        {
            if (!string.Equals(package.Identity.PackageId, identity.PackageId, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.IsNullOrWhiteSpace(requestedVersion))
                return true;

            if (VersionComparer.Compare(package.InstalledVersion, requestedVersion) == 0)
                return true;
        }

        return false;
    }
}
