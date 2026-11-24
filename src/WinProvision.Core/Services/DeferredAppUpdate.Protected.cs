using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using WinProvision.Elevation;

namespace WinProvision.Core.Services;

public static partial class DeferredAppUpdate
{
    private const string StageMachineCommand = "--stage-protected-update";
    private const string RunMachineCommand = "--run-protected-update";
    private const string RestartMachineCommand = "--restart-protected-update";
    private const string StagePrefix = "WinProvision Update-";
    private const string StageMarker = "WINPROVISION_UPDATE_STAGED ";
    private const string StoreExecutable = "WinProvision.Store.exe";

    public static bool IsProtectedUpdateCommand(string command) =>
        command is StageMachineCommand or RunMachineCommand or RestartMachineCommand;

    internal static bool IsValidStageRequest(IReadOnlyList<string> arguments) =>
        arguments is [StageMachineCommand, var download, var pid]
        && Path.GetFileName(download) == download
        && download.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && string.Equals(Path.GetExtension(download), ".exe", StringComparison.OrdinalIgnoreCase)
        && TryGetDownloadDigest(download, out _)
        && int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out int parent) && parent > 0;

    private static async Task PrepareMachineAsync(string setupPath, string appPath, CancellationToken token)
    {
        string source = Path.GetFullPath(setupPath);
        string download = Path.GetFileName(source);
        if (!IsDirectChild(source, Path.GetTempPath()) || !TryGetDownloadDigest(download, out string hash))
            throw new InvalidDataException("O download não identifica o SHA-256 publicado.");
        VerifySetupIntegrity(source, hash);
        string coordinator = Path.Combine(AppContext.BaseDirectory, "cli", CoordinatorName);
        string parent = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        var command = new ElevatedCommand(coordinator, new[] { StageMachineCommand, download, parent }, ElevationCategory.AppUpdate);
        ElevationResult result = await ElevationRuntime.Current.RunAsync(command, cancellationToken: token).ConfigureAwait(false);
        if (!result.Success)
            throw new IOException($"Preparação da atualização recusada ({result.ExitCode}): {result.Error ?? result.StandardError}");
        token.ThrowIfCancellationRequested();

        string? stageId = result.StandardOutput.Split('\n', StringSplitOptions.TrimEntries)
            .FirstOrDefault(line => line.StartsWith(StageMarker, StringComparison.Ordinal))?[StageMarker.Length..];
        if (!Guid.TryParseExact(stageId, "N", out _))
            throw new InvalidDataException("O coordenador não confirmou a preparação protegida.");

        string waiterRoot = Path.Combine(Path.GetTempPath(), "WinProvisionUpdate", Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(Path.GetDirectoryName(coordinator)!, waiterRoot);
            using Process waiter = StartCoordinator(Path.Combine(waiterRoot, CoordinatorName),
                [RestartMachineCommand, stageId!, appPath], isolateOutput: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                           or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            CoreLog.Warning(exception, "DeferredUpdate.RestartWaiter");
        }
    }

    public static Task<int> RunProtectedUpdateCommandAsync(string[] args, CancellationToken token) => args switch
    {
        [StageMachineCommand, var download, var parent] when OperatingSystem.IsWindows() && IsValidStageRequest(args)
            => StageMachineAsync(Path.Combine(Path.GetTempPath(), download), int.Parse(parent, CultureInfo.InvariantCulture), token),
        [RunMachineCommand, var stage, var app, var parent, var hash]
            => RunStagedMachineAsync(stage, app, parent, hash, token),
        [RestartMachineCommand, var stage, var app] => RestartMachineAsync(stage, app, token),
        _ => Task.FromResult(1625)
    };

    [SupportedOSPlatform("windows")]
    private static async Task<int> StageMachineAsync(string source, int parentPid, CancellationToken token)
    {
        if (!ElevationRunner.IsCurrentProcessElevated()
            || Environment.ProcessPath is not { } coordinator
            || !ReleaseElevationPaths.IsProtected(coordinator, installationOnly: true)
            || !ElevationPathPolicy.IsExecutableUnderRoots(source, new[] { Path.GetTempPath() })
            || !TryGetDownloadDigest(source, out string hash))
            return 1625;

        string app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", StoreExecutable));
        using Process parent = Process.GetProcessById(parentPid);
        if (!string.Equals(parent.MainModule?.FileName, app, StringComparison.OrdinalIgnoreCase)
            || !ReleaseElevationPaths.IsProtected(app, installationOnly: true))
            return 1625;

        using var service = new AppUpdateService();
        var published = await service.CheckForUpdateAsync(token).ConfigureAwait(false);
        if (!DigestMatches(published, hash))
            published = await service.CheckForUpdateAsync(token, includePrereleases: true).ConfigureAwait(false);
        if (!DigestMatches(published, hash)) return 1625;

        string stageId = Guid.NewGuid().ToString("N");
        string root = GetStageDirectory(stageId)!;
        try
        {
            var operation = ProtectedPreparation.ReadAppUpdate();
            using var preparation = ProtectedPreparation.Create(root, allowObserver: true);
            string setup = preparation.Stage(operation, source, published.Sha256,
                path => ProtectedPreparation.CreateFile(path));
            if (!ReleaseElevationPaths.IsProtected(setup, installationOnly: true)) return 1625;

            string cli = Path.Combine(root, "cli");
            CopyProtectedCoordinator(AppContext.BaseDirectory, cli);
            string stagedCoordinator = Path.Combine(cli, CoordinatorName);
            if (!ReleaseElevationPaths.IsProtected(stagedCoordinator, installationOnly: true)) return 1625;
            using Process worker = StartCoordinator(stagedCoordinator,
                [RunMachineCommand, stageId, app, parentPid.ToString(CultureInfo.InvariantCulture), hash],
                isolateOutput: true);
            preparation.HandOff();
            Console.WriteLine(StageMarker + stageId);
            return 0;
        }
        catch (InvalidDataException)
        {
            return 1625;
        }
    }

    private static async Task<int> RunStagedMachineAsync(string stageId, string app, string parentId, string hash, CancellationToken token)
    {
        string? root = GetStageDirectory(stageId);
        if (!OperatingSystem.IsWindows() || root is null || !ElevationRunner.IsCurrentProcessElevated()
            || !string.Equals(Environment.ProcessPath, Path.Combine(root, "cli", CoordinatorName), StringComparison.OrdinalIgnoreCase)
            || !ReleaseElevationPaths.IsProtected(Environment.ProcessPath!, installationOnly: true))
            return 1625;

        ProtectedPreparation.RejectReparsePoints(root);
        var operation = ProtectedPreparation.ReadAppUpdate();
        string setup = Path.Combine(root, operation.Target);
        try
        {
            if (!ReleaseElevationPaths.IsProtected(app, installationOnly: true)
                || !string.Equals(Path.GetFileName(app), StoreExecutable, StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(parentId, NumberStyles.None, CultureInfo.InvariantCulture, out int parent) || parent <= 0)
                return 1625;

            ProtectedPreparation.RejectReparsePoints(setup);
            if (!ReleaseElevationPaths.IsProtected(setup, installationOnly: true)) return 1625;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(2));
            while (IsProcessAlive(parent))
                await Task.Delay(300, deadline.Token).ConfigureAwait(false);

            VerifySetupIntegrity(setup, hash);
            var command = new ElevatedCommand(setup, operation.BuildArguments(Path.GetDirectoryName(app)!),
                ElevationCategory.AppUpdate, workingDirectory: root, expectedSha256: hash);
            ElevationResult result = await ElevationRuntime.Current.RunAsync(command, cancellationToken: token).ConfigureAwait(false);
            if (result.ExitCode is 0 or 3010)
            {
                using var success = ProtectedPreparation.CreateFile(Path.Combine(root, "success"), allowObserver: true);
            }
            return result.ExitCode ?? 1627;
        }
        catch (InvalidDataException) { return 1625; }
        finally
        {
            TryDelete(setup);
            ScheduleCoordinatorCleanup(root, delayMilliseconds: 30000);
        }
    }

    private static async Task<int> RestartMachineAsync(string stageId, string app, CancellationToken token)
    {
        string? root = GetStageDirectory(stageId);
        if (root is null || ElevationRunner.IsCurrentProcessElevated()
            || !string.Equals(Path.GetFileName(app), StoreExecutable, StringComparison.OrdinalIgnoreCase))
            return 1625;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(10));
            string status = Path.Combine(root, "success");
            while (!File.Exists(status))
            {
                if (!Directory.Exists(root)) return 1627;
                await Task.Delay(500, deadline.Token).ConfigureAwait(false);
            }
            using var restarted = Process.Start(new ProcessStartInfo(app) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app)! });
            return restarted is null ? 1627 : 0;
        }
        finally
        {
            if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)) is { } parent
                && string.Equals(parent, Path.Combine(Path.GetTempPath(), "WinProvisionUpdate"), StringComparison.OrdinalIgnoreCase))
                ScheduleCoordinatorCleanup(AppContext.BaseDirectory);
        }
    }

    private static bool TryGetDownloadDigest(string path, out string digest)
    {
        digest = string.Empty;
        string[] parts = Path.GetFileNameWithoutExtension(path).Split('-');
        if (parts.Length < 3 || !Guid.TryParseExact(parts[^1], "N", out _)
            || parts[^2].Length != 64 || !parts[^2].All(Uri.IsHexDigit))
            return false;
        digest = parts[^2];
        return true;
    }

    private static bool DigestMatches(Models.AppUpdateCheckResult result, string hash) =>
        result.Success && result.UpdateAvailable && string.Equals(result.Sha256, hash, StringComparison.OrdinalIgnoreCase);

    private static string? GetStageDirectory(string stageId) => Guid.TryParseExact(stageId, "N", out Guid parsed)
        && ApplicationElevationProfile.ResolveRoot("ProgramFiles") is { } root
        ? Path.Combine(root, StagePrefix + parsed.ToString("N")) : null;

    private static Process StartCoordinator(string executable, IReadOnlyList<string> arguments, bool isolateOutput)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            RedirectStandardOutput = isolateOutput, RedirectStandardError = isolateOutput };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return Process.Start(start) ?? throw new IOException("O coordenador de atualização não iniciou.");
    }

    [SupportedOSPlatform("windows")]
    private static void CopyProtectedCoordinator(string source, string destination)
    {
        ProtectedPreparation.RejectReparsePoints(source);
        ProtectedPreparation.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0
                || !ReleaseElevationPaths.IsProtected(file, installationOnly: true))
                throw new InvalidDataException("A cópia do coordenador contém arquivos sem proteção.");
            using FileStream input = File.OpenRead(file);
            using FileStream output = ProtectedPreparation.CreateFile(Path.Combine(destination, Path.GetFileName(file)));
            input.CopyTo(output);
        }
        foreach (string directory in Directory.EnumerateDirectories(source))
            CopyProtectedCoordinator(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }
}
