using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.LanDistribution;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class LanDistributionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-lan-{Guid.NewGuid():N}");
    private readonly string _receive;
    private readonly string _source;

    public LanDistributionTests()
    {
        _receive = Path.Combine(_root, "receive");
        _source = Path.Combine(_root, "source");
        Directory.CreateDirectory(_source);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task InfoEndpointReturnsIdentityAndProtocolVersion()
    {
        var identity = LanNodeIdentity.Create("Servidor-Teste", "PC-Lab");
        await using var server = StartServer(identity);
        using var http = new HttpClient();
        var client = new LanTransferClient(http);

        var info = await client.GetInfoAsync(BaseUri(server.Port), CancellationToken.None);

        Assert.True(info.IsSuccess, info.Message);
        Assert.Equal(identity.Fingerprint, info.Value!.Fingerprint);
        Assert.Equal(server.Port, info.Value.Port);
        Assert.Equal("2.0", info.Value.Version);
        Assert.Equal("http", info.Value.Protocol);
    }

    [Fact]
    public async Task SendFilesStreamsAndVerifiesEveryFile()
    {
        var large = RandomNumberGenerator.GetBytes(700_000);
        var small = Encoding.UTF8.GetBytes("instalador de teste");
        var largePath = WriteSource("grande.bin", large);
        var smallPath = WriteSource("pequeno.txt", small);

        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();
        var client = new LanTransferClient(http);
        var progress = new Recorder();

        var result = await client.SendFilesAsync(
            BaseUri(server.Port), Sender().ToInfo(0, false), [largePath, smallPath], null, progress, CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(2, result.Value!.FilesSent);
        Assert.Equal(100, progress.Values[^1].Percentage);
        Assert.Equal(large.Length + small.Length, progress.Values[^1].BytesProcessed);
        Assert.Equal(large, File.ReadAllBytes(Path.Combine(_receive, "grande.bin")));
        Assert.Equal(small, File.ReadAllBytes(Path.Combine(_receive, "pequeno.txt")));
        Assert.Empty(Directory.GetFiles(_receive, ".part-*"));
    }

    [Fact]
    public async Task SendFilesRequiresPinWhenServerDefinesOne()
    {
        var path = WriteSource("protegido.txt", Encoding.UTF8.GetBytes("segredo"));
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"), pin: "424242");
        using var http = new HttpClient();
        var client = new LanTransferClient(http);

        var withoutPin = await client.SendFilesAsync(BaseUri(server.Port), Sender().ToInfo(0, false), [path], null, progress: null, CancellationToken.None);
        var withPin = await client.SendFilesAsync(BaseUri(server.Port), Sender().ToInfo(0, false), [path], "424242", progress: null, CancellationToken.None);

        Assert.False(withoutPin.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, withoutPin.ErrorCode);
        Assert.True(withPin.IsSuccess, withPin.Message);
        Assert.True(File.Exists(Path.Combine(_receive, "protegido.txt")));
    }

    [Theory]
    [InlineData("..\\evil.txt")]
    [InlineData("../evil.txt")]
    [InlineData("CON")]
    [InlineData("nested/name.txt")]
    [InlineData("bad:stream.txt")]
    [InlineData("trailing.")]
    public async Task PrepareUploadRejectsUnsafeFileNamesWithoutWriting(string fileName)
    {
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();
        var body = Manifest(fileName, 3, Sha256(Encoding.UTF8.GetBytes("abc")));

        var status = await PostPrepareAsync(http, server.Port, body);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(Directory.GetFiles(_receive));
    }

    [Fact]
    public async Task UploadWithoutSha256IsAcceptedAsSentByPhones()
    {
        var data = Encoding.UTF8.GetBytes("foto do celular");
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();
        var prepared = await PrepareAsync(http, server.Port, Manifest("foto.jpg", data.Length, null));

        using var content = new ByteArrayContent(data);
        using var response = await http.PostAsync(new Uri(BaseUri(server.Port),
            $"{LanProtocol.UploadPath}?sessionId={prepared!.SessionId}&fileId=f1&token={prepared.Files["f1"]}"), content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(_receive, "foto.jpg")));
    }

    [Theory]
    [InlineData(0, HttpStatusCode.OK)]
    [InlineData(-1, HttpStatusCode.BadRequest)]
    [InlineData(1, HttpStatusCode.BadRequest)]
    public async Task ChunkedRequestsFromPhonesAreAcceptedOnlyWithTheAnnouncedSize(int sizeError, HttpStatusCode expected)
    {
        var data = RandomNumberGenerator.GetBytes(200_000);
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();
        using var manifest = new ByteArrayContent(Manifest("foto.jpg", data.Length + sizeError, null));
        using var prepare = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUri(server.Port), LanProtocol.PrepareUploadPath)) { Content = manifest };
        prepare.Headers.TransferEncodingChunked = true;
        using var prepareResponse = await http.SendAsync(prepare);
        var prepared = JsonSerializer.Deserialize(await prepareResponse.Content.ReadAsByteArrayAsync(), LanJsonContext.Default.LanPrepareUploadResponse)!;

        using var content = new ByteArrayContent(data);
        using var upload = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUri(server.Port),
            $"{LanProtocol.UploadPath}?sessionId={prepared.SessionId}&fileId=f1&token={prepared.Files["f1"]}")) { Content = content };
        upload.Headers.TransferEncodingChunked = true;
        using var response = await http.SendAsync(upload);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
            Assert.Equal(data, File.ReadAllBytes(Path.Combine(_receive, "foto.jpg")));
        else
            Assert.Empty(Directory.GetFiles(_receive));
    }

    [Fact]
    public async Task SecureNodeReceivesOverHttpsAndStillOverHttp()
    {
        var identity = LanNodeIdentity.CreateSecure("Receptor", "PC");
        await using var server = StartServer(identity);
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(2));
        registry.Upsert(identity.ToInfo(server.Port, false), IPAddress.Loopback, DateTimeOffset.UtcNow);
        using var https = LanTransferClient.CreateHttpClient(registry);
        var source = WriteSource("seguro.txt", Encoding.UTF8.GetBytes("por tls"));

        var sent = await new LanTransferClient(https).SendFilesAsync(
            registry.Snapshot(DateTimeOffset.UtcNow)[0].BaseUri, Sender().ToInfo(0, false), [source], null, null, CancellationToken.None);
        using var http = new HttpClient();
        var plain = await new LanTransferClient(http).GetInfoAsync(BaseUri(server.Port), CancellationToken.None);

        Assert.True(sent.IsSuccess, sent.Message);
        Assert.Equal("por tls", File.ReadAllText(Path.Combine(_receive, "seguro.txt")));
        Assert.True(plain.IsSuccess, plain.Message);
        Assert.Equal("https", plain.Value!.Protocol);
    }

    [Fact]
    public void SecureIdentitySurvivesRestartAndRecoversFromDamagedFile()
    {
        var path = Path.Combine(_root, "identity.bin");
        var protector = new WinProvision.Core.Security.DpapiDataProtector();

        var first = LanNodeIdentity.CreateSecure("PC", "PC", path, protector);
        var again = LanNodeIdentity.CreateSecure("PC", "PC", path, protector);
        File.WriteAllBytes(path, [1, 2, 3]);
        var renewed = LanNodeIdentity.CreateSecure("PC", "PC", path, protector);

        Assert.Equal(first.Fingerprint, again.Fingerprint);
        Assert.NotEqual(first.Fingerprint, renewed.Fingerprint);
    }

    [Fact]
    public async Task HttpsClientPresentsItsCertificate()
    {
        var phone = LanNodeIdentity.CreateSecure("Celular", "Android");
        var pc = LanNodeIdentity.CreateSecure("PC", "PC");
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var presented = Task.Run(async () =>
        {
            using var socket = await listener.AcceptTcpClientAsync();
            string? hash = null;
            await using var tls = new System.Net.Security.SslStream(socket.GetStream(), false, (_, certificate, _, _) =>
            {
                hash = certificate?.GetCertHashString(HashAlgorithmName.SHA256);
                return certificate is not null;
            });
            await tls.AuthenticateAsServerAsync(new System.Net.Security.SslServerAuthenticationOptions
            {
                ServerCertificate = phone.Certificate,
                ClientCertificateRequired = true,
            });
            return hash;
        });
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(2));
        registry.Upsert(phone.ToInfo(port, false), IPAddress.Loopback, DateTimeOffset.UtcNow);
        using var http = LanTransferClient.CreateHttpClient(registry, pc.Certificate);

        await new LanTransferClient(http).GetInfoAsync(registry.Snapshot(DateTimeOffset.UtcNow)[0].BaseUri, CancellationToken.None);

        Assert.Equal(pc.Fingerprint, await presented);
        listener.Stop();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IncomingFilesAreOnlyWrittenWhenAccepted(bool accept)
    {
        LanIncomingRequest? asked = null;
        await using var server = new LanTransferServer(new LanServerOptions
        {
            Identity = LanNodeIdentity.Create("Receptor", "PC"),
            ReceiveDirectory = _receive,
            Port = 0,
            Approve = (request, _) => { asked = request; return Task.FromResult(accept); },
        });
        Assert.True(server.Start().IsSuccess);
        using var http = new HttpClient();
        var source = WriteSource("aceite.txt", Encoding.UTF8.GetBytes("abc"));

        var sent = await new LanTransferClient(http).SendFilesAsync(
            BaseUri(server.Port), Sender().ToInfo(0, false), [source], null, null, CancellationToken.None);

        Assert.Equal(accept, sent.IsSuccess);
        Assert.Equal("aceite.txt", Assert.Single(asked!.Files).FileName);
        Assert.Equal(accept, File.Exists(Path.Combine(_receive, "aceite.txt")));
    }

    [Fact]
    public async Task UnansweredRequestIsDeclined()
    {
        await using var server = new LanTransferServer(new LanServerOptions
        {
            Identity = LanNodeIdentity.Create("Receptor", "PC"),
            ReceiveDirectory = _receive,
            Port = 0,
            Approve = (_, _) => new TaskCompletionSource<bool>().Task,
            ApprovalTimeout = TimeSpan.FromMilliseconds(200),
        });
        Assert.True(server.Start().IsSuccess);
        using var http = new HttpClient();

        var status = await PostPrepareAsync(http, server.Port, Manifest("a.txt", 1, null));

        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task SenderBecomesAKnownPeer()
    {
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(2));
        await using var server = new LanTransferServer(
            new LanServerOptions { Identity = LanNodeIdentity.Create("Receptor", "PC"), ReceiveDirectory = _receive, Port = 0 }, registry);
        Assert.True(server.Start().IsSuccess);
        using var http = new HttpClient();
        var phone = new LanDeviceInfo("Celular", "2.1", "Android", "mobile", "AB12", 53317, "https", false, null);
        var files = new Dictionary<string, LanFileManifestEntry> { ["f1"] = new("f1", "a.txt", 1, "text/plain", null) };

        await PrepareAsync(http, server.Port, JsonSerializer.SerializeToUtf8Bytes(
            new LanPrepareUploadRequest(phone, files), LanJsonContext.Default.LanPrepareUploadRequest));

        Assert.Equal("Celular", Assert.Single(registry.Snapshot(DateTimeOffset.UtcNow)).Info.Alias);
    }

    [Fact]
    public void HttpsPeerIsAcceptedAndOnlyItsCertificateIsTrusted()
    {
        var phone = new LanDeviceInfo("Celular", "2.1", "Android", "mobile", "AB12", 53317, "https", false, true);
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(2));

        Assert.True(LanProtocol.ValidatePeer(phone).IsSuccess);
        registry.Upsert(phone, IPAddress.Loopback, DateTimeOffset.UtcNow);

        Assert.Equal("https", registry.Snapshot(DateTimeOffset.UtcNow)[0].BaseUri.Scheme);
        Assert.True(LanTransferClient.IsAnnouncedCertificate(registry, "ab12"));
        Assert.False(LanTransferClient.IsAnnouncedCertificate(registry, "CD34"));
    }

    [Fact]
    public async Task UploadWithWrongSha256IsRejectedAndLeavesNoFile()
    {
        var data = Encoding.UTF8.GetBytes("conteudo real");
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();

        var prepared = await PrepareAsync(http, server.Port, Manifest("arquivo.txt", data.Length, Sha256(Encoding.UTF8.GetBytes("outro conteudo"))));
        var status = await UploadAsync(http, server.Port, prepared!, "arquivo.txt", data);

        Assert.Equal(HttpStatusCode.UnprocessableContent, status);
        Assert.Empty(Directory.GetFiles(_receive));
    }

    [Fact]
    public async Task UploadWithDivergentContentLengthIsRejected()
    {
        var declared = Encoding.UTF8.GetBytes("0123456789");
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();

        var prepared = await PrepareAsync(http, server.Port, Manifest("curto.txt", 10, Sha256(declared)));
        var status = await UploadAsync(http, server.Port, prepared!, "curto.txt", Encoding.UTF8.GetBytes("01234"));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(Directory.GetFiles(_receive));
    }

    [Fact]
    public async Task ReplayAfterCompletedSessionIsRefused()
    {
        var data = Encoding.UTF8.GetBytes("unico");
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();

        var prepared = await PrepareAsync(http, server.Port, Manifest("unico.txt", data.Length, Sha256(data)));
        var first = await UploadAsync(http, server.Port, prepared!, "unico.txt", data);
        var second = await UploadAsync(http, server.Port, prepared!, "unico.txt", data);

        Assert.Equal(HttpStatusCode.OK, first);
        Assert.Equal(HttpStatusCode.Forbidden, second); // sessão concluída é removida: reenvio não tem sessão
    }

    [Fact]
    public async Task CancelInvalidatesSessionAndBlocksLateUploads()
    {
        var data = Encoding.UTF8.GetBytes("cancelado");
        await using var server = StartServer(LanNodeIdentity.Create("Receptor", "PC"));
        using var http = new HttpClient();
        var client = new LanTransferClient(http);

        var prepared = await PrepareAsync(http, server.Port, Manifest("cancelado.txt", data.Length, Sha256(data)));
        var cancel = await client.CancelAsync(BaseUri(server.Port), prepared!.SessionId, CancellationToken.None);
        var status = await UploadAsync(http, server.Port, prepared, "cancelado.txt", data);

        Assert.True(cancel.IsSuccess, cancel.Message);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Empty(Directory.GetFiles(_receive));
    }

    [Fact]
    public async Task RegisterFallbackReturnsServerInfoAndRemembersPeer()
    {
        var registry = new LanPeerRegistry(TimeSpan.FromMinutes(5));
        var serverIdentity = LanNodeIdentity.Create("Servidor", "PC");
        await using var server = StartServer(serverIdentity, registry: registry);
        using var http = new HttpClient();
        var discovery = new LanPeerDiscovery(Sender(), registry, port: LanProtocol.DefaultPort);

        var probe = await discovery.ProbeAsync(new LanTransferClient(http), BaseUri(server.Port), CancellationToken.None);

        Assert.True(probe.IsSuccess, probe.Message);
        Assert.Equal(serverIdentity.Fingerprint, probe.Value!.Info.Fingerprint);
        Assert.Contains(registry.Snapshot(DateTimeOffset.UtcNow), peer => peer.Info.Fingerprint == serverIdentity.Fingerprint);
    }

    [Fact]
    public async Task SeedDownloadIsAcceptedOnlyWhenHashMatches()
    {
        var content = RandomNumberGenerator.GetBytes(200_000);
        var seedPath = WriteSource("instalador-cache.msi", content);
        var destination = Path.Combine(_root, "downloads");
        await using var server = StartServer(LanNodeIdentity.Create("Semeador", "PC"), allowSeed: true);
        var seed = await server.RegisterSeedAsync("instalador-1", seedPath);
        Assert.True(seed.IsSuccess, seed.Message);

        using var http = new HttpClient();
        var client = new LanTransferClient(http);
        var expected = new LanSeedDescriptor("instalador-1", seed.Value!.FileName, seed.Value.Size, seed.Value.Sha256);

        var progress = new Recorder();
        var good = await client.DownloadSeedAsync(BaseUri(server.Port), expected, destination, null, progress, CancellationToken.None);
        var bad = await client.DownloadSeedAsync(
            BaseUri(server.Port),
            expected with { FileName = "bad.msi", Sha256 = Sha256(Encoding.UTF8.GetBytes("outro")) },
            destination,
            null,
            progress: null, CancellationToken.None);

        Assert.True(good.IsSuccess, good.Message);
        Assert.Equal(content.Length, progress.Values[^1].BytesProcessed);
        Assert.Equal(content, File.ReadAllBytes(good.Value!));
        Assert.False(bad.IsSuccess);
        Assert.Equal(OperationErrorCode.HashMismatch, bad.ErrorCode);
        Assert.False(File.Exists(Path.Combine(destination, "bad.msi")));
        Assert.Empty(Directory.GetFiles(destination, ".part-*"));
    }

    [Fact]
    public async Task SendToUnreachablePeerReportsNetworkUnavailable()
    {
        var path = WriteSource("sem-rede.txt", Encoding.UTF8.GetBytes("x"));
        using var http = new HttpClient();
        var client = new LanTransferClient(http);

        var result = await client.SendFilesAsync(new Uri("http://127.0.0.1:1/"), Sender().ToInfo(0, false), [path], null, progress: null, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.NetworkUnavailable, result.ErrorCode);
    }

    [Theory]
    [InlineData("documento.pdf", true)]
    [InlineData("a b.txt", true)]
    [InlineData("..", false)]
    [InlineData("../x", false)]
    [InlineData("..\\x", false)]
    [InlineData("pasta/x", false)]
    [InlineData("CON.txt", false)]
    [InlineData("com1", false)]
    [InlineData("bad:name", false)]
    [InlineData("fim.", false)]
    [InlineData(" espaco", false)]
    [InlineData("", false)]
    public void FileNameValidationBlocksTraversalAndReservedNames(string name, bool expected)
    {
        Assert.Equal(expected, LanProtocol.IsSafeFileName(name));
    }

    [Fact]
    public void AnnouncementParsingAcceptsValidPeerAndRejectsInvalidOnes()
    {
        var valid = Encode(LanNodeIdentity.Create("Vizinho", "PC").ToInfo(53317, false, announce: true));
        var unknownProtocol = Encode(LanNodeIdentity.Create("Vizinho", "PC").ToInfo(53317, false) with { Protocol = "ftp" });
        var oldVersion = Encode(LanNodeIdentity.Create("Vizinho", "PC").ToInfo(53317, false) with { Version = "1.0" });
        var oversized = new byte[LanProtocol.MaxAnnouncementBytes + 1];
        var garbage = Encoding.UTF8.GetBytes("{nao-e-json");

        Assert.True(LanPeerDiscovery.ParseAnnouncement(valid).IsSuccess);
        Assert.False(LanPeerDiscovery.ParseAnnouncement(unknownProtocol).IsSuccess);
        Assert.False(LanPeerDiscovery.ParseAnnouncement(oldVersion).IsSuccess);
        Assert.False(LanPeerDiscovery.ParseAnnouncement(oversized).IsSuccess);
        Assert.False(LanPeerDiscovery.ParseAnnouncement(garbage).IsSuccess);
    }

    [Fact]
    public void RegistryExpiresPeersAfterTtl()
    {
        var registry = new LanPeerRegistry(TimeSpan.FromSeconds(30));
        var info = LanNodeIdentity.Create("Peer", "PC").ToInfo(53317, false);
        var seen = DateTimeOffset.UtcNow;
        registry.Upsert(info, IPAddress.Loopback, seen);

        Assert.Single(registry.Snapshot(seen.AddSeconds(10)));
        Assert.Empty(registry.Snapshot(seen.AddSeconds(31)));
    }

    /// <summary>Guarda os avisos na hora (Progress&lt;T&gt; os entregaria depois).</summary>
    private sealed class Recorder : IProgress<OperationProgress>
    {
        public List<OperationProgress> Values { get; } = [];

        public void Report(OperationProgress value) => Values.Add(value);
    }

    private static LanNodeIdentity Sender() => LanNodeIdentity.Create("Remetente", "PC-Origem");

    private LanTransferServer StartServer(
        LanNodeIdentity identity,
        string? pin = null,
        bool allowSeed = false,
        LanPeerRegistry? registry = null)
    {
        var server = new LanTransferServer(
            new LanServerOptions
            {
                Identity = identity,
                ReceiveDirectory = _receive,
                Port = 0,
                BindAddress = IPAddress.Loopback,
                Pin = pin,
                AllowSeed = allowSeed,
            },
            registry);

        var started = server.Start();
        Assert.True(started.IsSuccess, started.Message);
        return server;
    }

    private string WriteSource(string name, byte[] content)
    {
        var path = Path.Combine(_source, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static Uri BaseUri(int port) => new($"http://127.0.0.1:{port}/");

    private static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static byte[] Manifest(string fileName, long size, string? sha256)
    {
        var info = Sender().ToInfo(0, false);
        var entry = new LanFileManifestEntry("f1", fileName, size, "application/octet-stream", sha256);
        return JsonSerializer.SerializeToUtf8Bytes(
            new LanPrepareUploadRequest(info, new Dictionary<string, LanFileManifestEntry> { ["f1"] = entry }),
            LanJsonContext.Default.LanPrepareUploadRequest);
    }

    private static byte[] Encode(LanDeviceInfo info) =>
        JsonSerializer.SerializeToUtf8Bytes(info, LanJsonContext.Default.LanDeviceInfo);

    private static async Task<HttpStatusCode> PostPrepareAsync(HttpClient http, int port, byte[] manifest)
    {
        using var content = new ByteArrayContent(manifest);
        using var response = await http.PostAsync(new Uri($"http://127.0.0.1:{port}{LanProtocol.PrepareUploadPath}"), content);
        return response.StatusCode;
    }

    private static async Task<LanPrepareUploadResponse?> PrepareAsync(HttpClient http, int port, byte[] manifest)
    {
        using var content = new ByteArrayContent(manifest);
        using var response = await http.PostAsync(new Uri($"http://127.0.0.1:{port}{LanProtocol.PrepareUploadPath}"), content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(), LanJsonContext.Default.LanPrepareUploadResponse);
    }

    private static async Task<HttpStatusCode> UploadAsync(
        HttpClient http,
        int port,
        LanPrepareUploadResponse prepared,
        string fileName,
        byte[] body)
    {
        var fileId = "f1";
        var token = prepared.Files[fileId];
        var uri = new Uri($"http://127.0.0.1:{port}{LanProtocol.UploadPath}?sessionId={prepared.SessionId}&fileId={fileId}&token={token}");
        using var content = new ByteArrayContent(body);
        using var response = await http.PostAsync(uri, content);
        return response.StatusCode;
    }
}
