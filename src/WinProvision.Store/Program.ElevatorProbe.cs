using WinProvision.Core.Services;
using WinProvision.Elevation;
using WinProvision.Store.Services;

namespace WinProvision.Store;

internal static partial class Program
{
    private static async Task ProbeElevatorReadAsync(string reportPath)
    {
        using var report = new StreamWriter(new FileStream(Path.GetFullPath(reportPath), FileMode.CreateNew, FileAccess.Write));
        void Record(string message) => report.WriteLine(message);
        Record($"caller-pid={Environment.ProcessId} caller-elevated={ElevationRunner.IsCurrentProcessElevated()}");
        if (ElevationRunner.IsCurrentProcessElevated())
        {
            Record("status=Rejected reason=caller-already-elevated");
            return;
        }

        var runner = ElevationRuntime.CreateDefaultRunner(Record, () => new ElevationPreferencesService().AllowElevation,
            ApplicationElevationProfile.Create(Record, ElevationPolicyMode.Enforce));
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            string target = Path.Combine(AppContext.BaseDirectory, "winget-worker", "WinProvision.WinGet.Worker.exe");
            var command = new ElevatedCommand(target, new[] { "--probe" }, ElevationCategory.PackageManager,
                expectedSha256: ModularWinGetStoreAdapter.WorkerFingerprint);
            ElevationResult result = await runner.RunAsync(command, cancellationToken: timeout.Token).ConfigureAwait(false);
            bool response = result.StandardOutput.Split('\n', StringSplitOptions.TrimEntries)
                .Any(line => line.StartsWith("WINPROVISION_RESULT ", StringComparison.Ordinal));
            Record($"status={result.Status} raw={result.ExitCode} child-pid={result.ChildProcessId} token-elevation={result.ChildTokenElevation} result-frame={response} reason={result.Error}");
        }
        finally
        {
            if (runner is IElevationCacheManager cache) await cache.StopAsync().ConfigureAwait(false);
            Record("operation=search package-mutation=false");
            Record("uac-windows=operator-observation");
        }
    }
}
