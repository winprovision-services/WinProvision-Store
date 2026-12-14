using WinProvision.Contracts.Execution;

namespace WinProvision.Providers.MicrosoftStore.Bootstrap;

/// <summary>Coarse Microsoft Store health state for the current execution context.</summary>
public enum StoreHealth
{
    /// <summary>User context where <c>store.exe</c> is registered and can run.</summary>
    Available = 0,

    /// <summary>User context without a registered <c>store.exe</c> (LTSC, stripped images, Sandbox).</summary>
    MissingInUser = 1,

    /// <summary><c>NT AUTHORITY\SYSTEM</c> (Session 0, SetupComplete): Store licensing needs a user session, so operations are deferred.</summary>
    RunningAsSystem = 2
}

/// <summary>Result of a Store probe: the health state plus the facts behind it.</summary>
public sealed record StoreProbe(StoreHealth Health, PrivilegeLevel Privilege)
{
    public bool IsUsable => Health == StoreHealth.Available;
}

/// <summary>Pure decision table turning observed facts into a <see cref="StoreProbe"/>. Holds no I/O, so every scenario is testable.</summary>
public static class StoreHealthEvaluator
{
    public static StoreProbe Evaluate(PrivilegeLevel privilege, bool storePresent)
    {
        if (privilege == PrivilegeLevel.System)
            return new StoreProbe(StoreHealth.RunningAsSystem, privilege);

        return new StoreProbe(storePresent ? StoreHealth.Available : StoreHealth.MissingInUser, privilege);
    }
}
