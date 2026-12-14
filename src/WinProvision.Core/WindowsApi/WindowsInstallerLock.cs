// Adaptado de UniGetUI (MIT License) — Copyright (c) 2025 Martí Climent.
// Origem: UniGetUI.PackageEngine.Managers.WinGet/Helpers/WindowsInstallerLock.cs
// Mudanças: namespace WinProvision.Core, API pública restrita a WaitBeforeRetryAsync, ganchos de teste internos.
// Ver THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Waits until the Windows Installer service (<c>Global\_MSIExecute</c>) is free before retrying an MSI-based operation.
/// Uses LibraryImport (source-generated marshalling) so it stays NativeAOT-compatible.
/// </summary>
public static partial class WindowsInstallerLock
{
    private const string MutexName = @"Global\_MSIExecute";
    private const uint Synchronize = 0x00100000;
    private const int ErrorFileNotFound = 2;
    private const int ErrorAccessDenied = 5;

    internal static readonly TimeSpan SettleDelay = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan UnknownStateDelay = TimeSpan.FromSeconds(30);
    internal const int ConsecutiveFreeProbes = 2;

    // Test hooks: production uses the real mutex probe and Task.Delay.
    internal static Func<bool?> ProbeBusy { get; set; } = ProbeMutex;
    internal static Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>
    /// Returns when the installer mutex is free (two consecutive free probes), when its state is unknown
    /// (after a fixed back-off), or after <c>MaxWait</c> elapses.
    /// </summary>
    public static async Task WaitBeforeRetryAsync(CancellationToken cancellationToken = default)
    {
        await Delay(SettleDelay, cancellationToken).ConfigureAwait(false);

        var waited = TimeSpan.Zero;
        var freeProbes = 0;
        while (waited < MaxWait)
        {
            switch (ProbeBusy())
            {
                case null:
                    await Delay(UnknownStateDelay, cancellationToken).ConfigureAwait(false);
                    return;
                case false:
                    if (++freeProbes >= ConsecutiveFreeProbes)
                        return;
                    break;
                default:
                    freeProbes = 0;
                    break;
            }

            await Delay(PollInterval, cancellationToken).ConfigureAwait(false);
            waited += PollInterval;
        }
    }

    /// <summary>
    /// true = busy, false = free, null = unknown (access/other error).
    /// </summary>
    internal static bool? ProbeMutex()
    {
        var handle = OpenMutex(Synchronize, false, MutexName);
        if (handle != 0)
        {
            CloseHandle(handle);
            return true;
        }

        return Marshal.GetLastPInvokeError() switch
        {
            ErrorFileNotFound => false,
            ErrorAccessDenied => true,
            _ => null,
        };
    }

    [LibraryImport("kernel32.dll", EntryPoint = "OpenMutexW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenMutex(
        uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        string name);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
