// Comportamento adaptado de UniGetUI (MIT) — Copyright (c) 2025 Martí Climent. Ver THIRD-PARTY-NOTICES.md (BLOCO-46).
namespace WinProvision.Core.Elevation;

/// <summary>How long one UAC consent stays valid.</summary>
public enum ElevationCacheMode
{
    PerOperation = 0,
    PerBatch = 1,
    Session = 2
}

/// <summary>Effective elevation rules for the next request.</summary>
public sealed record ElevationPolicy(bool Prohibited = false, ElevationCacheMode CacheMode = ElevationCacheMode.PerOperation);

/// <summary>Reads the current rules on every request, so a change in Settings applies without restarting.</summary>
public interface IElevationPolicyProvider
{
    Task<ElevationPolicy> GetAsync(CancellationToken cancellationToken = default);
}
