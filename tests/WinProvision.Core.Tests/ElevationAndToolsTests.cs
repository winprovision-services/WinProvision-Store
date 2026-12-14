using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class GsudoElevationServiceTests
{
    private static readonly IReadOnlyList<string> Args = ["install", "git", "-y"];

    private sealed class FixedEnvironment(PrivilegeLevel privilege) : IExecutionEnvironment
    {
        public ExecutionContextInfo GetCurrent(ExecutionPhase? explicitPhase = null) =>
            new(ExecutionPhase.Interactive, privilege, IsInteractiveSession: true, Architecture: "X64");
    }

    private sealed class FixedToolLocator(IReadOnlyDictionary<string, OperationResult<ToolLocation>> tools) : IToolLocator
    {
        public Task<OperationResult<ToolLocation>> ResolveAsync(string toolName, CancellationToken cancellationToken = default) =>
            Task.FromResult(tools.TryGetValue(toolName, out var result)
                ? result
                : OperationResults.Fail<ToolLocation>(OperationErrorCode.ProviderUnavailable, $"'{toolName}' ausente."));
    }

    private static ToolLocation Gsudo() =>
        new("gsudo", "2.6.1.2", @"C:\Tools\gsudo\win-x64\WinProvision Elevator.exe", new string('a', 64));

    private static GsudoElevationService Build(PrivilegeLevel privilege, bool interactive, bool gsudoAvailable) =>
        new(
            new FixedEnvironment(privilege),
            new FixedToolLocator(gsudoAvailable
                ? new Dictionary<string, OperationResult<ToolLocation>> { ["gsudo"] = OperationResults.Ok(Gsudo()) }
                : new Dictionary<string, OperationResult<ToolLocation>>()),
            () => interactive);

    [Theory]
    [InlineData(PrivilegeLevel.Administrator)]
    [InlineData(PrivilegeLevel.System)]
    public async Task ElevatedCallersRunTheProgramDirectly(PrivilegeLevel privilege)
    {
        var result = await Build(privilege, interactive: true, gsudoAvailable: true).PrepareAsync("choco.exe", Args);

        Assert.True(result.IsSuccess);
        Assert.Equal("choco.exe", result.Value!.FileName);
        Assert.Equal(Args, result.Value.Arguments);
    }

    [Fact]
    public async Task StandardUserInInteractiveSessionIsWrappedByVerifiedGsudo()
    {
        var result = await Build(PrivilegeLevel.StandardUser, interactive: true, gsudoAvailable: true)
            .PrepareAsync("choco.exe", Args);

        Assert.True(result.IsSuccess);
        Assert.Equal(@"C:\Tools\gsudo\win-x64\WinProvision Elevator.exe", result.Value!.FileName);
        Assert.Equal(["choco.exe", "install", "git", "-y"], result.Value.Arguments);
    }

    [Fact]
    public async Task StandardUserOutsideInteractiveSessionRequiresElevation()
    {
        var result = await Build(PrivilegeLevel.StandardUser, interactive: false, gsudoAvailable: true)
            .PrepareAsync("choco.exe", Args);

        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.ElevationRequired, result.ErrorCode);
    }

    [Fact]
    public async Task StandardUserWithoutVerifiedGsudoRequiresElevation()
    {
        var result = await Build(PrivilegeLevel.StandardUser, interactive: true, gsudoAvailable: false)
            .PrepareAsync("choco.exe", Args);

        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.ElevationRequired, result.ErrorCode);
        Assert.Contains("gsudo", result.Message);
    }
}

/// <summary>Checks the external tools shipped in the repository's <c>Tools/</c> folder against their manifests.</summary>
public sealed class RepositoryToolsTests
{
    private static string FindRepositoryTools()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "Tools");
            if (File.Exists(Path.Combine(candidate, "gsudo", "tool.json")))
                return candidate;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("Pasta Tools/ do repositório não encontrada a partir do diretório de saída.");
    }

    [Fact]
    public async Task EveryRequiredToolResolvesWithItsDeclaredSha256()
    {
        var registry = new ToolRegistry(FindRepositoryTools(), "win-x64");

        foreach (var name in ToolCatalog.Required)
        {
            var result = await registry.ResolveAsync(name);

            Assert.True(result.IsSuccess, $"{name}: {result.Message}");
            Assert.Equal(64, result.Value!.Sha256.Length);
            Assert.True(File.Exists(result.Value.ExecutablePath), result.Value.ExecutablePath);
        }
    }

    [Fact]
    public void RequiredToolsAreTheFiveShippedUtilities()
    {
        Assert.Equal(["gsudo", "winget-interop", "aria2", "pinget", "7zip-extra"], ToolCatalog.Required);
    }
}
