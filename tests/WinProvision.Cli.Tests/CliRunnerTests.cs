using WinProvision.Cli.Output;
using WinProvision.Cli.Runtime;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Cli.Tests;

public sealed class CliRunnerTests
{
    private static readonly PackageSearchResult GitResult = new(
        new PackageIdentity("winget", "Git.Git"), "Git", "2.45.0");

    [Fact]
    public async Task SearchReturnsJsonEnvelopeWithItems()
    {
        var harness = Build(new FakeProvider("winget", [GitResult]));

        var code = await harness.Runner.RunAsync(["search", "git", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("\"command\":\"search\"", harness.Output.ToString());
        Assert.Contains("\"id\":\"Git.Git\"", harness.Output.ToString());
    }

    [Fact]
    public async Task SearchWithNoMatchesFailsWithExitOne()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["search", "nada"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("Nenhum pacote encontrado.", harness.Error.ToString());
    }

    [Fact]
    public async Task ExactSearchFiltersByNameOrId()
    {
        var harness = Build(new FakeProvider("winget", [GitResult]));

        var code = await harness.Runner.RunAsync(["search", "Git", "--exact", "--json"]);
        var miss = await harness.Runner.RunAsync(["search", "Gi", "--exact", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(ExitCodes.Failure, miss);
    }

    [Fact]
    public async Task ListWithEmptyInstalledSucceeds()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["list"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("Nenhum pacote instalado encontrado.", harness.Output.ToString());
    }

    [Fact]
    public async Task InstallOnUnregisteredSourceFailsCleanly()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["install", "Some.App", "--source", "msstore", "--json"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("\"exitCode\":1", harness.Output.ToString());
        Assert.Contains("ProviderUnavailable", harness.Output.ToString());
    }

    [Fact]
    public async Task InstallSucceedsThroughOrchestrator()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["install", "Git.Git", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("\"status\":\"success\"", harness.Output.ToString());
    }

    [Fact]
    public async Task UnknownCommandIsUsageError()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["frobnicate"]);

        Assert.Equal(ExitCodes.Usage, code);
        Assert.Contains("erro de sintaxe", harness.Error.ToString());
    }

    [Fact]
    public async Task HelpPrintsUsageAndSucceeds()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["--help"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("winprovision search", harness.Output.ToString());
    }

    [Fact]
    public async Task KnownErrorCodeTranslates()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["error", "0x8A150014"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("NoApplicationsFound", harness.Output.ToString());
    }

    [Fact]
    public async Task UnknownErrorCodeFails()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["error", "0x12345678"]);

        Assert.Equal(ExitCodes.Failure, code);
    }

    [Fact]
    public async Task SourceAddIsDelegatedToTheProviderThatSupportsSources()
    {
        var provider = new FakeProvider("winget", []);
        var harness = Build(provider);

        var code = await harness.Runner.RunAsync(["source", "add", "--name", "x", "--url", "https://example.invalid", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("add:x", provider.SourceCalls);
    }

    [Fact]
    public async Task ShowVersionsListsEveryVersionTheProviderOffers()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["show", "Some.App", "--versions", "--json"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("2.0.0", harness.Output.ToString());
        Assert.Contains("1.0.0", harness.Output.ToString());
    }

    [Fact]
    public async Task UpgradeAllForwardsIncludeUnknownToTheProvider()
    {
        var provider = new FakeProvider("winget", []);
        var harness = Build(provider);

        await harness.Runner.RunAsync(["upgrade", "--all", "--include-unknown", "--json"]);

        Assert.True(provider.LastIncludeUnknown);
    }

    [Fact]
    public async Task InstallForwardsForceToTheProvider()
    {
        var provider = new FakeProvider("winget", []);
        var harness = Build(provider);

        await harness.Runner.RunAsync(["install", "Some.App", "--force", "--json"]);

        Assert.True(provider.LastInstall?.Force);
    }

    [Fact]
    public async Task SourceListShowsRegisteredProviders()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["source", "list"]);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Contains("winget", harness.Output.ToString());
    }

    [Fact]
    public async Task DoctorFailsWhenToolsFolderIsMissing()
    {
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["doctor"]);

        Assert.Equal(ExitCodes.Failure, code);
        Assert.Contains("missing", harness.Output.ToString());
    }

    [Fact]
    public async Task DoctorValidatesEachRequiredToolIndividually()
    {
        // Tools/ inexistente: cada ferramenta obrigatória precisa aparecer como item próprio, não agregada.
        var harness = Build(new FakeProvider("winget", []));

        var code = await harness.Runner.RunAsync(["doctor", "--json"]);

        Assert.Equal(ExitCodes.Failure, code);
        var output = harness.Output.ToString();
        foreach (var tool in ToolCatalog.Required)
            Assert.Contains($"\"{tool}\"", output);
        Assert.Equal(ToolCatalog.Required.Count, output.Split("\"kind\":\"tool\"").Length - 1);
    }

    [Fact]
    public async Task ApplyWithoutProvisioningEngineFails()
    {
        var profile = Path.Combine(Path.GetTempPath(), $"wp-cli-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(profile, "{\"schemaVersion\":1}");
        try
        {
            var harness = Build(new FakeProvider("winget", []));

            var code = await harness.Runner.RunAsync(["apply", profile, "--phase", "setup-complete"]);

            Assert.Equal(ExitCodes.Failure, code);
            Assert.Contains("indisponível", harness.Error.ToString());
        }
        finally
        {
            File.Delete(profile);
        }
    }

    [Fact]
    public async Task ApplyMalformedProfileIsUsageError()
    {
        var profile = Path.Combine(Path.GetTempPath(), $"wp-cli-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(profile, "{ isto não é json");
        try
        {
            var harness = Build(new FakeProvider("winget", []));

            var code = await harness.Runner.RunAsync(["apply", profile, "--phase", "interactive"]);

            Assert.Equal(ExitCodes.Usage, code);
        }
        finally
        {
            File.Delete(profile);
        }
    }

    private static Harness Build(params IPackageProvider[] providers)
    {
        var registry = new ProviderRegistry();
        foreach (var provider in providers)
            registry.Register(provider.ProviderId, () => provider);

        var orchestrator = new MultiProviderOrchestrator(registry);
        var toolsRoot = Path.Combine(Path.GetTempPath(), $"wp-tools-missing-{Guid.NewGuid():N}");
        var services = new CliServices(
            registry,
            orchestrator,
            new FakeEngines(),
            Provisioning: null,
            Environment: new ExecutionEnvironment(),
            ToolsRoot: toolsRoot,
            Tools: new ToolRegistry(toolsRoot, "win-x64"),
            LogDirectory: null,
            ExecutablePath: "winprovision.exe");

        var output = new StringWriter();
        var error = new StringWriter();
        return new Harness(new CliRunner(services, output, error), output, error);
    }

    private sealed record Harness(CliRunner Runner, StringWriter Output, StringWriter Error);

    private sealed class FakeEngines : ICliEngines
    {
        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult.Ok());
    }

    private sealed class FakeProvider(string providerId, IReadOnlyList<PackageSearchResult> catalog)
        : IPackageProvider, IPackageSourceProvider, IPackageDetailsProvider
    {
        public string ProviderId { get; } = providerId;

        public List<string> SourceCalls { get; } = [];

        public bool LastIncludeUnknown { get; private set; }

        public InstallRequest? LastInstall { get; private set; }

        public Task<OperationResult<IReadOnlyList<string>>> ListVersionsAsync(PackageIdentity identity, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<string>>(["2.0.0", "1.0.0"]));

        public Task<OperationResult<PackageDetails>> GetDetailsAsync(PackageIdentity identity, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Fail<PackageDetails>(OperationErrorCode.NotSupported, "não usado neste teste."));

        public Task<OperationResult<IReadOnlyList<PackageSource>>> GetSourcesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSource>>([]));

        public Task<OperationResult> AddSourceAsync(string name, string url, CancellationToken cancellationToken = default)
        {
            SourceCalls.Add($"add:{name}");
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> RemoveSourceAsync(string name, CancellationToken cancellationToken = default)
        {
            SourceCalls.Add($"remove:{name}");
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> ResetSourcesAsync(CancellationToken cancellationToken = default)
        {
            SourceCalls.Add("reset");
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(string query, int limit = 25, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(catalog));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>(Array.Empty<InstalledPackage>()));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(bool includeUnknown = false, CancellationToken cancellationToken = default)
        {
            LastIncludeUnknown = includeUnknown;
            return Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>(Array.Empty<InstalledPackage>()));
        }

        public Task<OperationResult> InstallAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            LastInstall = request;
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> UpgradeAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> UninstallAsync(UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());
    }
}
