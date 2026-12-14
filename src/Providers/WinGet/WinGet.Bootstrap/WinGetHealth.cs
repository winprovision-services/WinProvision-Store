using WinProvision.Contracts.Execution;

namespace WinProvision.Providers.WinGet.Bootstrap;

/// <summary>Coarse WinGet health state for the current execution context.</summary>
public enum WinGetHealth
{
    /// <summary>User context, <c>winget.exe</c> registered and its sources respond.</summary>
    Healthy = 0,

    /// <summary>User context without a registered <c>winget.exe</c> (fresh install, LTSC, Sandbox).</summary>
    MissingInUser = 1,

    /// <summary>User context where <c>winget.exe</c> exists but <c>winget source list</c> fails.</summary>
    BrokenSources = 2,

    /// <summary><c>NT AUTHORITY\SYSTEM</c> (SetupComplete): the MSIX client is unusable, only <c>pinget.exe</c> applies.</summary>
    RunningAsSystem = 3
}

/// <summary>Result of a WinGet probe: the health state plus the facts behind it.</summary>
public sealed record WinGetProbe(WinGetHealth Health, PrivilegeLevel Privilege, bool PingetReady)
{
    /// <summary>True when WinGet operations can proceed in the current context.</summary>
    public bool IsUsable => Health switch
    {
        WinGetHealth.Healthy => true,
        WinGetHealth.RunningAsSystem => PingetReady,
        _ => false
    };
}

/// <summary>
/// Pure decision table turning observed facts into a <see cref="WinGetProbe"/>. Holds no I/O so every scenario is unit-testable.
/// </summary>
public static class WinGetHealthEvaluator
{
    public static WinGetProbe Evaluate(PrivilegeLevel privilege, bool wingetPresent, bool sourcesHealthy, bool pingetReady)
    {
        if (privilege == PrivilegeLevel.System)
            return new WinGetProbe(WinGetHealth.RunningAsSystem, privilege, pingetReady);

        if (!wingetPresent)
            return new WinGetProbe(WinGetHealth.MissingInUser, privilege, pingetReady);

        if (!sourcesHealthy)
            return new WinGetProbe(WinGetHealth.BrokenSources, privilege, pingetReady);

        return new WinGetProbe(WinGetHealth.Healthy, privilege, pingetReady);
    }
}
