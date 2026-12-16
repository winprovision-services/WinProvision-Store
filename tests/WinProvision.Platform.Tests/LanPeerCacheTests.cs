using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using WinProvision.Contracts.Lan;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Platform.LanDistribution;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

/// <summary>BLOCO-27: cache LAN por SHA-256, catálogo de seeds e serviço de <c>winprovision lan</c> sobre loopback.</summary>
public sealed class LanPeerCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-lancache-{Guid.NewGuid():N}");

    public LanPeerCacheTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task FetchesFromSeedPeerAndVerifiesHash()
    {
        var payload = RandomNumberGenerator.GetBytes(300_000);
        var source = WriteSource("pkg.bin", payload);
        await using var server = await StartSeedServerAsync(source, fileId: null);
        var cache = CacheFor(enabled: true, PeerRegistryFor(server.Info, IPAddress.Loopback));
        var destination = Path.Combine(_root, "out", "pkg.bin.partial");

        var result = await cache.TryFetchAsync(new LanPayloadQuery(Sha256Hex(payload), "pkg.bin", payload.Length), destination);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(payload, File.ReadAllBytes(destination));
    }

    [Fact]
    public async Task DisabledSettingsNeverContactPeers()
    {
        var payload = RandomNumberGenerator.GetBytes(1_000);
        var source = WriteSource("pkg.bin", payload);
        await using var server = await StartSeedServerAsync(source, fileId: null);
        var cache = CacheFor(enabled: false, PeerRegistryFor(server.Info, IPAddress.Loopback));
        var destination = Path.Combine(_root, "out", "pkg.bin.partial");

        var result = await cache.TryFetchAsync(new LanPayloadQuery(Sha256Hex(payload), "pkg.bin", payload.Length), destination);

        Assert.Equal(OperationErrorCode.NotSupported, result.ErrorCode);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task PeerServingWrongContentIsRejectedAndLeavesNoFile()
    {
        var served = RandomNumberGenerator.GetBytes(4_096);
        var expected = RandomNumberGenerator.GetBytes(4_096);
        var source = WriteSource("pkg.bin", served);
        var expectedHash = Sha256Hex(expected);
        await using var server = await StartSeedServerAsync(source, fileId: expectedHash); // anuncia o hash errado
        var cache = CacheFor(enabled: true, PeerRegistryFor(server.Info, IPAddress.Loopback));
        var destination = Path.Combine(_root, "out", "pkg.bin.partial");

        var result = await cache.TryFetchAsync(new LanPayloadQuery(expectedHash, "pkg.bin", served.Length), destination);

        Assert.False(result.IsSuccess);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task OfflinePeerReportsNetworkUnavailable()
    {
        var port = FreeTcpPort();
        var ghost = LanNodeIdentity.Create("Fantasma", "PC").ToInfo(port, download: true);
        var cache = CacheFor(enabled: true, PeerRegistryFor(ghost, IPAddress.Loopback));
        var destination = Path.Combine(_root, "out", "pkg.bin.partial");

        var result = await cache.TryFetchAsync(new LanPayloadQuery(new string('a', 64), "pkg.bin", 10), destination);

        Assert.Equal(OperationErrorCode.NetworkUnavailable, result.ErrorCode);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task RefreshRunsOnlyWhenTableIsEmptyAndWithinCooldown()
    {
        var refreshes = 0;
        var cache = new LanPeerCache(
            new FakeSettings(enabled: true),
            new LanPeerRegistry(TimeSpan.FromMinutes(5)),
            new LanTransferClient(new HttpClient()),
            _ =>
            {
                refreshes++;
                return Task.CompletedTask;
            },
            refreshCooldown: TimeSpan.FromHours(1));
        var query = new LanPayloadQuery(new string('b', 64), "pkg.bin", 10);

        await cache.TryFetchAsync(query, Path.Combine(_root, "a.partial"));
        await cache.TryFetchAsync(query, Path.Combine(_root, "b.partial"));

        Assert.Equal(1, refreshes);
    }

    [Fact]
    public async Task SeedCatalogListsEntriesWithoutLocalPaths()
    {
        var payload = RandomNumberGenerator.GetBytes(2_048);
        var source = WriteSource("pkg.bin", payload);
        await using var server = await StartSeedServerAsync(source, fileId: null);
        using var http = new HttpClient();
        var client = new LanTransferClient(http);

        var catalog = await client.ListSeedsAsync(BaseUri(server.Port), pin: null, CancellationToken.None);

        Assert.True(catalog.IsSuccess, catalog.Message);
        var entry = Assert.Single(catalog.Value!);
        Assert.Equal("pkg.bin", entry.FileName);
        Assert.Equal(Sha256Hex(payload), entry.Sha256);
        Assert.Equal(payload.Length, entry.Size);
        Assert.Equal(Sha256Hex(payload), entry.FileId); // seed endereçado pelo conteúdo
    }

    [Fact]
    public async Task ServicePullByNameDownloadsAndVerifies()
    {
        var payload = RandomNumberGenerator.GetBytes(50_000);
        var source = WriteSource("instalador.exe", payload);
        await using var server = await StartSeedServerAsync(source, fileId: null);
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(5));
        var service = new LanDistributionService(
            LanNodeIdentity.Create("Receptor", "PC"),
            registry,
            new LanTransferClient(new HttpClient()),
            Path.Combine(_root, "lan"));
        var outDirectory = Path.Combine(_root, "saida");

        var pulled = await service.PullAsync($"127.0.0.1:{server.Port}", "instalador.exe", outDirectory, pin: null, progress: null, CancellationToken.None);

        Assert.True(pulled.IsSuccess, pulled.Message);
        Assert.Equal(payload, File.ReadAllBytes(pulled.Value!));

        var missing = await service.PullAsync($"127.0.0.1:{server.Port}", "inexistente.exe", outDirectory, pin: null, progress: null, CancellationToken.None);
        Assert.Equal(OperationErrorCode.PackageNotFound, missing.ErrorCode);
    }

    [Fact]
    public void LanIsDisabledByDefaultInSettings()
    {
        Assert.True(SettingCatalog.TryFind("lan.enabled", out var definition));
        Assert.Equal("false", definition.Read(new AppSettings()));

        var enabled = definition.Write(new AppSettings(), "true");
        Assert.True(enabled.IsSuccess);
        Assert.Equal("true", definition.Read(enabled.Value!));
    }

    private string WriteSource(string name, byte[] payload)
    {
        var share = Path.Combine(_root, "share");
        Directory.CreateDirectory(share);
        var path = Path.Combine(share, name);
        File.WriteAllBytes(path, payload);
        return path;
    }

    /// <summary>Sobe um servidor em loopback com o arquivo registrado como seed (por <paramref name="fileId"/> ou pelo SHA-256).</summary>
    private async Task<LanTransferServer> StartSeedServerAsync(string source, string? fileId)
    {
        var server = new LanTransferServer(new LanServerOptions
        {
            Identity = LanNodeIdentity.Create("Semeador", "PC"),
            ReceiveDirectory = Path.Combine(_root, "recebidos"),
            Port = 0,
            BindAddress = IPAddress.Loopback,
            AllowSeed = true,
        });
        var started = server.Start();
        Assert.True(started.IsSuccess, started.Message);

        var registered = fileId is null
            ? await server.RegisterContentSeedAsync(source)
            : await server.RegisterSeedAsync(fileId, source);
        Assert.True(registered.IsSuccess, registered.Message);
        return server;
    }

    private static LanPeerCache CacheFor(bool enabled, LanPeerRegistry registry) =>
        new(new FakeSettings(enabled), registry, new LanTransferClient(new HttpClient()));

    private static LanPeerRegistry PeerRegistryFor(LanDeviceInfo info, IPAddress address)
    {
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(5));
        registry.Upsert(info, address, DateTimeOffset.UtcNow);
        return registry;
    }

    private static Uri BaseUri(int port) => LanProtocol.BuildBaseUri(IPAddress.Loopback, port);

    private static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class FakeSettings(bool enabled) : ISettingsStore
    {
        private readonly AppSettings _settings = new() { Lan = new LanSettings { Enabled = enabled } };

        public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(_settings));

        public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Fail<AppSettings>(OperationErrorCode.NotSupported, "não usado neste teste."));
    }
}
