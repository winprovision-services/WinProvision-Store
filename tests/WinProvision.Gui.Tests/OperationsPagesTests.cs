// Testes das telas Gerenciadores, LAN e Provisionamento (BLOCO-35), com motores, LAN e runner falsos.
using System.Net;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Lan;
using WinProvision.Gui.Features.Managers;
using WinProvision.Gui.Features.Provisioning;
using WinProvision.Orchestration;
using WinProvision.Platform.LanDistribution;
using WinProvision.Providers.Provisioning.Orchestrator;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class OperationsPagesTests : IDisposable
{
    private const string SampleProfile = """
        {
          "schemaVersion": 1,
          "packages": [ { "provider": "winget", "id": "Git.Git" } ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-ops-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task ManagersHealthContinuesAfterOneEngineFails()
    {
        var engines = new FakeEngines
        {
            Health = new Dictionary<string, OperationResult<bool>>
            {
                ["winget"] = OperationResults.Ok(true),
                ["msstore"] = OperationResults.Fail<bool>(OperationErrorCode.ProviderUnavailable, "store ausente"),
                ["choco"] = OperationResults.Ok(true),
            },
        };
        var vm = new ManagersViewModel(engines);

        await vm.RefreshAsync();

        Assert.Equal(3, engines.HealthChecks.Count);
        Assert.True(vm.Managers.Single(r => r.ProviderId == "winget").IsHealthy);
        Assert.False(vm.Managers.Single(r => r.ProviderId == "msstore").IsHealthy);
        Assert.Equal("store ausente", vm.Managers.Single(r => r.ProviderId == "msstore").StatusText);
        Assert.Equal("2 de 3 gerenciador(es) pronto(s).", vm.StatusMessage);
    }

    [Fact]
    public async Task RepairCallsEngineThenChecksHealthAgain()
    {
        var engines = new FakeEngines();
        var vm = new ManagersViewModel(engines);
        var row = vm.Managers.Single(r => r.ProviderId == "choco");

        await vm.RepairAsync(row);

        var expectedRepairs = new List<string> { "choco" };
        var expectedChecks = new List<string> { "winget", "msstore", "choco" };
        Assert.Equal(expectedRepairs, engines.Repairs);
        Assert.Equal(expectedChecks, engines.HealthChecks);
        Assert.Contains("reparo concluído", vm.StatusMessage);
    }

    [Fact]
    public async Task SourcesReportUnsupportedProviderWithoutList()
    {
        var engines = new FakeEngines
        {
            Sources = OperationResults.Fail<IReadOnlyList<PackageSource>>(OperationErrorCode.NotSupported, "sem fontes"),
        };
        var vm = new ManagersViewModel(engines) { SelectedManager = new ManagerHealthRow("msstore", "Microsoft Store", _ => Task.CompletedTask) };

        await vm.LoadSourcesAsync();

        Assert.Empty(vm.Sources);
        Assert.Equal("sem fontes", vm.StatusMessage);
    }

    [Fact]
    public async Task LanSendRejectsMissingTargetWithoutCallingService()
    {
        var lan = new FakeLan();
        var vm = new LanViewModel(lan, _root, _root) { SendFiles = "a.exe" };

        await vm.SendAsync();

        Assert.Empty(lan.Sends);
        Assert.Contains("destino", vm.StatusMessage);
    }

    [Fact]
    public async Task LanSendSplitsFilesAndReportsCount()
    {
        var lan = new FakeLan();
        var vm = new LanViewModel(lan, _root, _root)
        {
            SendTarget = " 192.168.0.10 ",
            SendFiles = "C:/x/a.exe; C:/x/b.msi ;",
            SendPin = "  ",
        };

        await vm.SendAsync();

        var call = Assert.Single(lan.Sends);
        Assert.Equal("192.168.0.10", call.Target);
        var expectedFiles = new List<string> { "C:/x/a.exe", "C:/x/b.msi" };
        Assert.Equal(expectedFiles, call.Files);
        Assert.Null(call.Pin);
        Assert.Equal("Enviado: 2 arquivo(s).", vm.StatusMessage);
    }

    [Fact]
    public async Task LanDiscoverMapsPeersToRows()
    {
        var info = new LanDeviceInfo("PC-SALA", "2.0", "WinProvision", "desktop", "fp", 53317, "http", true, true);
        var lan = new FakeLan
        {
            Peers = OperationResults.Ok<IReadOnlyList<LanPeer>>([new LanPeer(info, IPAddress.Parse("192.168.0.20"), DateTimeOffset.UtcNow)]),
        };
        var vm = new LanViewModel(lan, _root, _root);

        await vm.DiscoverAsync();

        var row = Assert.Single(vm.Peers);
        Assert.Equal("PC-SALA", row.Alias);
        Assert.Equal("192.168.0.20", row.Target);
        Assert.Equal(53317, row.Port);
    }

    [Fact]
    public async Task LanManualAddressAddsDeviceAndRejectsGarbage()
    {
        var vm = new LanViewModel(new FakeLan(), _root, _root) { ManualAddress = "pc" };
        Assert.False(await vm.AddManualAsync());
        Assert.Empty(vm.Peers);

        vm.ManualAddress = "192.168.0.30:5000";
        Assert.True(await vm.AddManualAsync());
        await vm.DiscoverAsync();

        Assert.Equal("192.168.0.30:5000", Assert.Single(vm.Peers).Address);

        await vm.RemoveManualAsync(vm.Peers[0]);
        await vm.DiscoverAsync();
        Assert.Empty(vm.Peers);
    }

    [Fact]
    public async Task LanQuickSendNeedsDestinationAndExpandsFolders()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "pacote", "sub")).FullName;
        File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
        var lan = new FakeLan();
        var vm = new LanViewModel(lan, _root, _root);

        await vm.SendPathsAsync([folder]);
        Assert.Empty(lan.Sends);

        vm.SelectedPeer = new LanPeerRow("PC", "192.168.0.9", 53317, "x");
        await vm.SendPathsAsync([Path.Combine(_root, "pacote")]);

        var call = Assert.Single(lan.Sends);
        Assert.Equal("192.168.0.9:53317", call.Target);
        Assert.Equal("a.txt", Path.GetFileName(Assert.Single(call.Files)));
    }

    [Fact]
    public async Task LanServeRefusesToStartWhenRequiredPinIsMissing()
    {
        var lan = new FakeLan();
        var vm = new LanViewModel(lan, _root, _root) { RequirePin = true };

        await vm.StartServeAsync();

        Assert.Equal(0, lan.ServeCalls);
    }

    [Fact]
    public async Task LanServeRejectsInvalidPortBeforeListening()
    {
        var lan = new FakeLan();
        var vm = new LanViewModel(lan, _root, _root) { ShareDirectory = _root, ServePort = "70000" };

        await vm.StartServeAsync();

        Assert.Equal(0, lan.ServeCalls);
        Assert.False(vm.IsServing);
        Assert.Contains("Porta inválida", vm.StatusMessage);
    }

    [Fact]
    public async Task ProvisioningLoadsProfileAndSummarizesIt()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "perfil.json");
        await File.WriteAllTextAsync(path, SampleProfile);
        var vm = new ProvisioningViewModel((_, _, _) => Task.FromResult(OperationResult.Ok()));

        await vm.LoadAsync(path);

        Assert.Equal(path, vm.FilePath);
        var row = Assert.Single(vm.Packages);
        Assert.Equal("Git.Git", row.Id);
        Assert.Equal("1 pacote(s) · 0 ajuste(s) · remoção Appx: 0 · Office: não", vm.Summary);
    }

    [Fact]
    public void ProvisioningAddAndRemovePackageUpdatesProfileText()
    {
        var vm = new ProvisioningViewModel((_, _, _) => Task.FromResult(OperationResult.Ok()));
        vm.ProfileText = SampleProfile;

        vm.NewProvider = "msstore";
        vm.NewId = "9NBLGGH4NNS1";
        vm.AddPackage();
        Assert.Equal(2, vm.Packages.Count);
        Assert.Contains("9NBLGGH4NNS1", vm.ProfileText);

        vm.NewProvider = "apt";
        vm.NewId = "nope";
        vm.AddPackage();
        Assert.Equal(2, vm.Packages.Count);
        Assert.Contains("Provedor inválido", vm.StatusMessage);

        vm.RemovePackage(vm.Packages[0]);
        Assert.Single(vm.Packages);
        Assert.Equal("9NBLGGH4NNS1", vm.Packages[0].Id);
    }

    [Fact]
    public void ProvisioningRejectsInvalidJsonWithoutChangingProfile()
    {
        var vm = new ProvisioningViewModel((_, _, _) => Task.FromResult(OperationResult.Ok()));
        vm.ProfileText = SampleProfile;
        vm.ParseText();
        vm.ProfileText = "{ isto não é json";

        Assert.False(vm.ParseText());
        Assert.Single(vm.Packages);
        Assert.Contains("JSON inválido", vm.StatusMessage);
    }

    [Fact]
    public async Task ProvisioningRunsInteractivePhaseAndSkipsEmptyProfile()
    {
        ProvisioningProfile? ran = null;
        ExecutionPhase? phase = null;
        var vm = new ProvisioningViewModel((profile, p, _) =>
        {
            ran = profile;
            phase = p;
            return Task.FromResult(OperationResult.Ok());
        });

        vm.ProfileText = """{ "schemaVersion": 1 }""";
        await vm.RunAsync();
        Assert.Null(ran);
        Assert.Contains("vazio", vm.StatusMessage);

        vm.ProfileText = SampleProfile;
        await vm.RunAsync();
        Assert.NotNull(ran);
        Assert.Equal(ExecutionPhase.Interactive, phase);
        Assert.Equal("Perfil executado com sucesso.", vm.StatusMessage);
    }

    /// <summary>Motores falsos: registra chamadas e devolve resultados configurados.</summary>
    private sealed class FakeEngines : IEngineManagement
    {
        public IReadOnlyList<string> KnownProviders { get; } = ["winget", "msstore", "choco"];

        public Task<ManagerExecutableInfo> GetInfoAsync(string providerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ManagerExecutableInfo(null, string.Empty));

        public Task<OperationResult> AddSourceAsync(string providerId, string name, string url, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> RemoveSourceAsync(string providerId, string name, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Dictionary<string, OperationResult<bool>> Health { get; init; } = new();

        public List<string> HealthChecks { get; } = [];

        public List<string> Repairs { get; } = [];

        public OperationResult<IReadOnlyList<PackageSource>> Sources { get; init; } =
            OperationResults.Ok<IReadOnlyList<PackageSource>>([]);

        public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken = default)
        {
            HealthChecks.Add(providerId);
            return Task.FromResult(Health.TryGetValue(providerId, out var value) ? value : OperationResults.Ok(true));
        }

        public Task<OperationResult> RepairAsync(string providerId, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            Repairs.Add(providerId);
            return Task.FromResult(OperationResult.Ok());
        }

        public Task<OperationResult<IReadOnlyList<PackageSource>>> GetSourcesAsync(string providerId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Sources);
    }

    /// <summary>LAN falsa: registra envios e devolve peers configurados.</summary>
    private sealed class FakeLan : ILanDistributionService
    {
        public OperationResult<IReadOnlyList<LanPeer>> Peers { get; init; } = OperationResults.Ok<IReadOnlyList<LanPeer>>([]);

        public List<(string Target, IReadOnlyList<string> Files, string? Pin)> Sends { get; } = [];

        public int ServeCalls { get; private set; }

        public Task<OperationResult<IReadOnlyList<LanPeer>>> DiscoverAsync(CancellationToken ct) => Task.FromResult(Peers);

        public Task<OperationResult<LanSendResult>> SendAsync(string target, IReadOnlyList<string> filePaths, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct)
        {
            Sends.Add((target, filePaths, pin));
            return Task.FromResult(OperationResults.Ok(new LanSendResult("s1", filePaths.Count)));
        }

        public Task<OperationResult<string>> PullAsync(string target, string fileNameOrSha256, string? outDirectory, string? pin, IProgress<OperationProgress>? progress, CancellationToken ct) =>
            Task.FromResult(OperationResults.Ok("x"));

        public Task<OperationResult<int>> ServeAsync(LanServeRequest request, Action<string> status, CancellationToken ct)
        {
            ServeCalls++;
            return Task.FromResult(OperationResults.Ok(0));
        }
    }
}
