using System.Runtime.InteropServices;
using System.Security.Principal;
using WinProvision.Contracts.Execution;

namespace WinProvision.Core.Elevation;

/// <summary>
/// Provides the current Windows execution context (privilege, interactive session, provisioning phase).
/// </summary>
public interface IExecutionEnvironment
{
    ExecutionContextInfo GetCurrent(ExecutionPhase? explicitPhase = null);
}

public sealed class ExecutionEnvironment : IExecutionEnvironment
{
    public ExecutionContextInfo GetCurrent(ExecutionPhase? explicitPhase = null)
    {
        var privilege = DetectPrivilegeLevel();
        var isInteractive = Environment.UserInteractive && privilege != PrivilegeLevel.System;
        var phase = explicitPhase ?? (privilege == PrivilegeLevel.System
            ? ExecutionPhase.SetupComplete
            : ExecutionPhase.Interactive);

        return new ExecutionContextInfo(
            phase,
            privilege,
            isInteractive,
            RuntimeInformation.OSArchitecture.ToString());
    }

    private static PrivilegeLevel DetectPrivilegeLevel()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.IsSystem)
            return PrivilegeLevel.System;

        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator)
            ? PrivilegeLevel.Administrator
            : PrivilegeLevel.StandardUser;
    }
}
