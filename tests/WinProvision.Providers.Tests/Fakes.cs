using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using WinProvision.Providers.WinGet.Interop;

namespace WinProvision.Providers.Tests;

internal sealed class FakeProcessRunner(Func<ProcessRunOptions, ProcessRunResult> handler) : IProcessRunner
{
    public List<ProcessRunOptions> Calls { get; } = [];

    public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
    {
        Calls.Add(options);
        return Task.FromResult(handler(options));
    }
}

internal sealed class FakeToolLocator : IToolLocator
{
    public Dictionary<string, OperationResult<ToolLocation>> Tools { get; } = new();

    public Task<OperationResult<ToolLocation>> ResolveAsync(string toolName, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tools.TryGetValue(toolName, out var result)
            ? result
            : OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, $"'{toolName}' ausente."));
}

internal sealed class FakeWinGetFiles : IWinGetFileProbe
{
    public string WindowsAppsDirectory { get; } = Path.Combine("C:", "fake", "WindowsApps");

    public string TempDirectory { get; } = Path.Combine("C:", "fake", "Temp");

    public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> DeletedDirectories { get; } = [];

    public bool LockCache { get; set; }

    public string WinGetAlias => Path.Combine(WindowsAppsDirectory, WinGetClient.WinGetExecutableName);

    public bool FileExists(string path) => ExistingFiles.Contains(path);

    public void DeleteDirectoryIfExists(string path)
    {
        if (LockCache)
            throw new IOException("cache em uso");
        DeletedDirectories.Add(path);
    }
}

internal sealed class FakeExecutionEnvironment(PrivilegeLevel privilege) : IExecutionEnvironment
{
    public ExecutionContextInfo GetCurrent(ExecutionPhase? explicitPhase = null) =>
        new(explicitPhase ?? (privilege == PrivilegeLevel.System ? ExecutionPhase.SetupComplete : ExecutionPhase.Interactive),
            privilege,
            IsInteractiveSession: privilege != PrivilegeLevel.System,
            Architecture: "X64");
}
