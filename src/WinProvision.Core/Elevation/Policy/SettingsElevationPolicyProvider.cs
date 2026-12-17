using WinProvision.Contracts.Settings;

namespace WinProvision.Core.Elevation;

/// <summary>Policy taken from <c>settings.json</c>. An unreadable file means "prohibited": it may hold a prohibition.</summary>
public sealed class SettingsElevationPolicyProvider(ISettingsStore settings) : IElevationPolicyProvider
{
    private readonly ISettingsStore _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    public async Task<ElevationPolicy> GetAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return new ElevationPolicy(Prohibited: true);

        var elevation = loaded.Value.Elevation;
        var mode = elevation.CacheOnce ? ElevationCacheMode.Session
            : elevation.CachePerBatch ? ElevationCacheMode.PerBatch
            : ElevationCacheMode.PerOperation;
        return new ElevationPolicy(elevation.Prohibited, mode);
    }
}
