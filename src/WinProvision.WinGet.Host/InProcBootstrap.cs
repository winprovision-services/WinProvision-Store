using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace WinProvision.WinGet.Host;

internal static class InProcBootstrap
{
    internal const int DllInitializationFailed = unchecked((int)0x8007045A);
    private const int TimeoutHResult = unchecked((int)0x800705B4);

    internal static T Run<T>(Func<T> load)
    {
        // The Local namespace is scoped to the interactive session.
        string logs = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "WinGet", "defaultState"));
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(logs.ToUpperInvariant())));
        string name = @"Local\WinProvision.WinGet.InProc." + hash;
        TimeSpan timeout = TimeSpan.FromSeconds(30);
        var elapsed = Stopwatch.StartNew();
        Mutex? mutex = null;
        try
        {
            while (elapsed.Elapsed < timeout)
            {
                try
                {
                    mutex = new Mutex(false, name);
                    break;
                }
                catch (UnauthorizedAccessException)
                {
                    // Mandatory integrity can prevent opening a mutex created by another host.
                    // Never bypass the lock while that object still exists.
                    Thread.Sleep(50);
                }
            }

            if (mutex is null)
                throw new COMException("Timed out opening the WinGet InProc bootstrap mutex.", TimeoutHResult);

            bool acquired;
            try { acquired = mutex.WaitOne(TimeSpan.FromMilliseconds(Math.Max(0, (timeout - elapsed.Elapsed).TotalMilliseconds))); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired)
                throw new COMException("Timed out waiting for the WinGet InProc bootstrap mutex.", TimeoutHResult);

            try { return LoadWithRetry(load, operationNotStarted: true); }
            finally
            {
                // The upstream file name has millisecond precision. Keep adjacent
                // initializations out of the same clock tick.
                Thread.Sleep(16);
                mutex.ReleaseMutex();
            }
        }
        finally { mutex?.Dispose(); }
    }

    internal static T LoadWithRetry<T>(Func<T> load, bool operationNotStarted)
    {
        try { return load(); }
        catch (COMException exception) when (operationNotStarted && exception.HResult == DllInitializationFailed)
        {
            Thread.Sleep(32);
            return load();
        }
    }
}
