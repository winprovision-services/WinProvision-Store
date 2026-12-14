namespace WinProvision.Contracts.Execution;

/// <summary>
/// Identifies the Windows provisioning or interactive phase in which the host is running.
/// </summary>
public enum ExecutionPhase
{
    Interactive = 0,
    SetupComplete = 1,
    FirstLogon = 2
}

/// <summary>
/// Current security privilege level of the running process.
/// </summary>
public enum PrivilegeLevel
{
    StandardUser = 0,
    Administrator = 1,
    System = 2
}

/// <summary>
/// Immutable snapshot describing the runtime environment for providers and orchestrators.
/// </summary>
public sealed record ExecutionContextInfo(
    ExecutionPhase Phase,
    PrivilegeLevel Privilege,
    bool IsInteractiveSession,
    string Architecture);
