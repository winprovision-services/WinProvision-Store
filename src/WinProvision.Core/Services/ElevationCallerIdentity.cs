using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using WinProvision.Elevation;

namespace WinProvision.Core.Services;

internal static class ElevationCallerIdentity
{
    private const uint TokenQuery = 0x0008;
    private const int TokenSessionId = 12;

    public static bool IsExpected(IEnumerable<string> roots)
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } executable
            || !ElevationPathPolicy.IsExecutableUnderRoots(executable, roots)) return false;
        using Process process = Process.GetCurrentProcess();
        if (!OpenProcessToken(process.SafeHandle, TokenQuery, out SafeAccessTokenHandle token)) return false;
        using (token)
        using (var processIdentity = new WindowsIdentity(token.DangerousGetHandle()))
        using (var effectiveIdentity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query))
        {
            return processIdentity.User is { } sid
                && effectiveIdentity.User is { } effectiveSid
                && sid.Equals(effectiveSid)
                && GetTokenInformation(effectiveIdentity.AccessToken, TokenSessionId, out int sessionId, sizeof(int), out _)
                && sessionId == process.SessionId;
        }
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass,
        out int information, int length, out int returnedLength);
}
