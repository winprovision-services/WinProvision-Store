// Testes das opções de instalação, da página Coleções e dos diálogos de dados (BLOCO-34), com provedor falso.
using WinProvision.Core.Storage;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Features.Discover;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class BundlesAndOptionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-bundles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void OptionsMapToInstallRequestAndDropBlankFields()
    {
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1");
        var options = new InstallOptions("  1.2  ", PackageScope.Machine, Silent: false, Force: true, CustomArguments: " --x ");

        var request = options.ToInstallRequest(row);

        Assert.Equal("1.2", request.Version);
        Assert.Equal(PackageScope.Machine, request.Scope);
        Assert.False(request.Silent);
        Assert.True(request.Force);
        Assert.Equal("--x", request.CustomArguments);

        var blank = InstallOptions.Default.ToInstallRequest(row);
        Assert.Null(blank.Version);
        Assert.Null(blank.CustomArguments);
        Assert.True(blank.Silent, "o padrão segue o motor, que instala em silêncio");
    }

    [Fact]
    public async Task DiscoverInstallPassesChosenOptionsToProvider()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new DiscoverPackagesService(orchestrator, new BoundedIconCache(_root));
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1");

        var outcome = await service.InstallAsync(row, new InstallOptions("2.0", Force: true), CancellationToken.None);

        var sent = Assert.Single(provider.Installs);
        Assert.Equal("2.0", sent.Version);
        Assert.True(sent.Force);
        Assert.True(outcome.Result.IsSuccess);
    }

    [Fact]
    public async Task UpdateWithOptionsIgnoresExactVersion()
    {
        var provider = new FakeProvider("fake");
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = new UpdatesPackagesService(orchestrator, new IgnoredUpdatesStore(Path.Combine(_root, "i.json")), new BoundedIconCache(_root));
        var row = new PackageRow(new PackageIdentity("fake", "a", "winget"), "A", "1", "1.1");

        await service.UpgradeAsync(row, new InstallOptions("9.9", Silent: false), CancellationToken.None);

        var sent = Assert.Single(provider.Upgrades);
        Assert.Null(sent.Version);
        Assert.False(sent.Silent);
    }

    private static readonly string[] UntrustedBundle =
    [
        """{"export_version":3,"packages":[""",
        """{"Id":"a","Name":"A","Version":"1","Source":"winget","ManagerName":"WinGet",""",
        """ "InstallationOptions":{"SkipHashCheck":true,"PreInstallCommand":"calc","CustomParameters_Install":["/x"],"Version":"1\u0026calc"}},""",
        """{"Id":"b","Name":"B","Version":"2","Source":"msstore","ManagerName":"WinGet"},""",
        """{"Id":"c","Name":"C","Version":"3","Source":"main","ManagerName":"Scoop"}]}""",
    ];

    private static BundlesService OpenedService(MultiProviderOrchestrator orchestrator, string json)
    {
        var read = BundlesService.Read(System.Text.Encoding.UTF8.GetBytes(json));
        Assert.True(read.IsSuccess, read.Message);
        var service = new BundlesService(orchestrator);
        service.Open(read.Value!);
        return service;
    }

    [Fact]
    public void ImportStripsCommandsAndArgumentsAndKeepsIncompatiblePackages()
    {
        var json = string.Concat(UntrustedBundle);
        var report = BundlesService.Read(System.Text.Encoding.UTF8.GetBytes(json)).Value!.Report;
        var service = OpenedService(new MultiProviderOrchestrator(new ProviderRegistry()), json);

        Assert.True(report.HasHighRisk);
        Assert.False(service.HasUnsavedChanges);
        Assert.Equal(["winget", "msstore", "main"], service.Rows.Select(row => row.Identity.ProviderId));
        Assert.Equal(PackageRowState.Incompatible, service.Rows[2].State);

        var saved = System.Text.Encoding.UTF8.GetString(service.Serialize());
        Assert.DoesNotContain("calc", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("/x", saved, StringComparison.Ordinal);
        Assert.Contains("SkipHashCheck", saved, StringComparison.Ordinal);

        var reread = OpenedService(new MultiProviderOrchestrator(new ProviderRegistry()), saved);
        Assert.Equal(["winget", "msstore", "main"], reread.Rows.Select(row => row.Identity.ProviderId));
    }

    [Fact]
    public void AddingAndRemovingMarksUnsavedChanges()
    {
        var service = new BundlesService(new MultiProviderOrchestrator(new ProviderRegistry()));
        var row = new PackageRow(new PackageIdentity("winget", "Git.Git", "winget"), "Git", "2.45");

        service.Add([row, row]);
        Assert.Single(service.Rows);
        Assert.True(service.HasChangesToLose);

        service.MarkSaved();
        service.SetOptions(service.Rows[0], new InstallOptions("2.44", Silent: false));
        Assert.True(service.HasUnsavedChanges);
        Assert.Equal("2.44", service.GetOptions(service.Rows[0]).Version);
        Assert.False(service.GetOptions(service.Rows[0]).Silent);

        service.Remove([row]);
        Assert.Empty(service.Rows);
        Assert.False(service.HasChangesToLose);
    }

    [Fact]
    public void ScriptRefusesValuesThatCmdWouldInterpret()
    {
        var safe = new PackageRow(new PackageIdentity("winget", "Git.Git", "winget"), "O'Git", "1");
        var unsafeId = new PackageRow(new PackageIdentity("winget", "a&calc", "winget"), "Bad", "1");

        Assert.Null(BundleInstallScript.Command(unsafeId, InstallOptions.Default, skipHash: false));
        var script = BundleInstallScript.Generate(
        [
            (safe, BundleInstallScript.Command(safe, InstallOptions.Default, skipHash: false)),
            (unsafeId, null),
        ]);
        Assert.Contains("winget.exe install --id \"Git.Git\"", script, StringComparison.Ordinal);
        Assert.Contains("O''Git", script, StringComparison.Ordinal);
        Assert.DoesNotContain("--id \"a&calc", script, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadRejectsInvalidJsonAndOversizedFiles()
    {
        Assert.False(BundlesService.Read("{ não é json"u8.ToArray()).IsSuccess);

        var rejected = BundlesService.Read(new byte[BundlesService.MaxBundleBytes + 1]);
        Assert.False(rejected.IsSuccess);
        Assert.Contains("16 MB", rejected.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstallRunsInOrderAndSkipsIncompatiblePackages()
    {
        var provider = new FakeProvider("winget") { FailIds = ["b"] };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = OpenedService(orchestrator, """
            {"export_version":3,"packages":[
              {"Id":"a","ManagerName":"WinGet","Source":"winget"},
              {"Id":"b","ManagerName":"WinGet","Source":"winget","InstallationOptions":{"SkipHashCheck":true}},
              {"Id":"c","ManagerName":"Scoop","Source":"main"}]}
            """);

        var outcomes = await service.InstallAsync(service.Rows, CancellationToken.None);

        Assert.Equal(["a", "b"], provider.Installs.Select(request => request.Identity.PackageId));
        Assert.True(provider.Installs[1].SkipHashCheck);
        Assert.False(outcomes[1].Result.IsSuccess);
    }

    [Fact]
    public async Task InstalledPackagesAreSkippedUnlessTheOptionIsOn()
    {
        var provider = new FakeProvider("winget") { FailIds = [] };
        using var orchestrator = new MultiProviderOrchestrator(RegistryWith(provider));
        var service = OpenedService(orchestrator, """
            {"export_version":3,"packages":[{"Id":"a","ManagerName":"WinGet","Source":"winget"}]}
            """);

        await service.InstallAsync(service.Rows, CancellationToken.None);
        Assert.Single(provider.Installs);

        // Já instalado: sem a opção, nada acontece.
        await service.InstallAsync(service.Rows, CancellationToken.None);
        Assert.Single(provider.Installs);

        // Com a opção, reinstala; se falhar, continua marcado como instalado.
        service.IncludeInstalled = () => true;
        await service.InstallAsync(service.Rows, CancellationToken.None);
        Assert.Equal(2, provider.Installs.Count);

        provider.FailIds.Add("a");
        await service.InstallAsync(service.Rows, CancellationToken.None);
        Assert.Equal(3, provider.Installs.Count);
        Assert.Equal(PackageRowState.AlreadyInstalled, service.Rows[0].State);
    }

    [Fact]
    public void InstallInstalledOptionDefaultsOffAndRoundTripsThroughCatalog()
    {
        Assert.False(new WinProvision.Contracts.Settings.AppSettings().Interface.InstallInstalledInBundles);
        Assert.True(WinProvision.Platform.Settings.SettingCatalog.TryFind("interface.installInstalledInBundles", out var definition));
        var on = WinProvision.Platform.Settings.SettingCatalog.Apply(new WinProvision.Contracts.Settings.AppSettings(), definition, "true").Value!;
        Assert.True(on.Interface.InstallInstalledInBundles);
    }

    private static ProviderRegistry RegistryWith(IPackageProvider provider)
    {
        var registry = new ProviderRegistry();
        registry.Register(provider.ProviderId, () => provider);
        return registry;
    }

    private sealed class FakeProvider(string providerId) : IPackageProvider
    {
        public string ProviderId { get; } = providerId;

        public HashSet<string> FailIds { get; init; } = [];

        public List<InstallRequest> Installs { get; } = [];

        public List<InstallRequest> Upgrades { get; } = [];

        public Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(true));

        public Task<OperationResult<IReadOnlyList<PackageSearchResult>>> SearchAsync(string query, int limit = 25, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<PackageSearchResult>>([]));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetInstalledAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

        public Task<OperationResult<IReadOnlyList<InstalledPackage>>> GetUpgradesAsync(bool includeUnknown = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledPackage>>([]));

        public Task<OperationResult> InstallAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Installs.Add(request);
            return Task.FromResult(FailIds.Contains(request.Identity.PackageId)
                ? OperationResult.Fail(OperationErrorCode.ProviderUnavailable, "falhou de propósito")
                : OperationResult.Ok());
        }

        public Task<OperationResult> UpgradeAsync(InstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Upgrades.Add(request);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult> UninstallAsync(UninstallRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());
    }
}
