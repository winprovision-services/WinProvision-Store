using System.Net;
using System.Security.Cryptography;
using System.Text;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Lan;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Download;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

/// <summary>BLOCO-27: o cache LAN é consultado antes da internet, e qualquer falha cai no download HTTP.</summary>
public sealed class LanFallbackTests : IDisposable
{
    private static readonly Uri Source = new("https://example.invalid/pkg.bin");
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("instalador-lan-teste");

    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Destination => System.IO.Path.Combine(_temp.Path, "out", "pkg.bin");

    private ToolRegistry Tools => new(System.IO.Path.Combine(_temp.Path, "Tools"), "win-x64");

    private static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public async Task LanHitIsPublishedWithoutTouchingTheInternet()
    {
        var http = new CountingHttpHandler(HttpStatusCode.OK, Payload);
        var lan = new FakeLanCache((_, path) => WriteAndSucceed(path, Payload));
        using var service = new DownloadService(Tools, new FakeAria2Runner([]), http, lan);

        var result = await service.DownloadAsync(new DownloadRequest(Source, Destination, Sha256Hex(Payload), Payload.Length));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(1, lan.Calls);
        Assert.Equal(0, http.Requests);
        Assert.Equal(Payload, File.ReadAllBytes(Destination));
        Assert.False(File.Exists(Destination + ".partial"));
    }

    [Fact]
    public async Task LanPayloadWithWrongHashIsDiscardedAndInternetIsUsed()
    {
        var tampered = (byte[])Payload.Clone();
        tampered[0] ^= 0xFF; // mesmo tamanho, conteúdo adulterado
        var http = new CountingHttpHandler(HttpStatusCode.OK, Payload);
        var lan = new FakeLanCache((_, path) => WriteAndSucceed(path, tampered));
        using var service = new DownloadService(Tools, new FakeAria2Runner([]), http, lan);

        var result = await service.DownloadAsync(new DownloadRequest(Source, Destination, Sha256Hex(Payload), Payload.Length));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(1, lan.Calls);
        Assert.Equal(1, http.Requests);
        Assert.Equal(Payload, File.ReadAllBytes(Destination));
        Assert.False(File.Exists(Destination + ".partial"));
    }

    [Fact]
    public async Task OfflineLanPeersFallBackToInternet()
    {
        var http = new CountingHttpHandler(HttpStatusCode.OK, Payload);
        var lan = new FakeLanCache((_, _) => OperationResults.Fail<string>(OperationErrorCode.NetworkUnavailable, "nenhum peer LAN com seed disponível."));
        using var service = new DownloadService(Tools, new FakeAria2Runner([]), http, lan);

        var result = await service.DownloadAsync(new DownloadRequest(Source, Destination, Sha256Hex(Payload), Payload.Length));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(1, http.Requests);
        Assert.Equal(Payload, File.ReadAllBytes(Destination));
    }

    [Fact]
    public async Task LanIsNotConsultedWithoutAKnownSize()
    {
        var http = new CountingHttpHandler(HttpStatusCode.OK, Payload);
        var lan = new FakeLanCache((_, path) => WriteAndSucceed(path, Payload));
        using var service = new DownloadService(Tools, new FakeAria2Runner([]), http, lan);

        var result = await service.DownloadAsync(new DownloadRequest(Source, Destination, Sha256Hex(Payload)));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(0, lan.Calls);
        Assert.Equal(1, http.Requests);
    }

    [Fact]
    public async Task DownloadWithoutLanCacheBehavesAsBefore()
    {
        var http = new CountingHttpHandler(HttpStatusCode.OK, Payload);
        using var service = new DownloadService(Tools, new FakeAria2Runner([]), http);

        var result = await service.DownloadAsync(new DownloadRequest(Source, Destination, Sha256Hex(Payload), Payload.Length));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(1, http.Requests);
    }

    private static OperationResult<string> WriteAndSucceed(string path, byte[] bytes)
    {
        File.WriteAllBytes(path, bytes);
        return OperationResults.Ok(path, "obtido da LAN.");
    }

    /// <summary>Cache LAN falso: registra as consultas e delega o comportamento ao teste.</summary>
    private sealed class FakeLanCache(Func<LanPayloadQuery, string, OperationResult<string>> behavior) : ILanPeerCache
    {
        public int Calls { get; private set; }

        public Task<OperationResult<string>> TryFetchAsync(LanPayloadQuery query, string destinationPath, CancellationToken cancellationToken = default)
        {
            Calls++;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destinationPath)!);
            return Task.FromResult(behavior(query, destinationPath));
        }
    }

    /// <summary>Serve um corpo fixo e conta as requisições HTTP recebidas.</summary>
    private sealed class CountingHttpHandler(HttpStatusCode status, byte[] body) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }
}
