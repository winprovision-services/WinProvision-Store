using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.LanDistribution;
using Xunit;

namespace WinProvision.Platform.Tests;

/// <summary>Comportamentos do LocalSend v2 e respostas de erro do servidor.</summary>
public sealed class LanInteropTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-lan-{Guid.NewGuid():N}");

    public LanInteropTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("GET", "/api/localsend/v2/nada", "", 404)]
    [InlineData("GET", "/api/localsend/v2/register", "", 405)]
    [InlineData("POST", "/api/localsend/v2/register", "{", 400)]
    [InlineData("POST", "/api/localsend/v2/cancel", "", 400)]
    [InlineData("GET", "/api/localsend/v2/seeds", "", 403)]
    [InlineData("POST", "/api/localsend/v2/prepare-upload", """{"files":{"a":{"id":"a","fileName":"..\\x.exe","size":1,"fileType":"x"}}}""", 400)]
    public async Task ErroVemComoJsonComMensagem(string method, string path, string body, int status)
    {
        await using var server = StartServer();
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), Url(server, path));
        if (body.Length > 0)
            request.Content = new StringContent(body);

        using var response = await http.SendAsync(request);

        Assert.Equal(status, (int)response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.NotEmpty(json.RootElement.GetProperty("message").GetString()!);
    }

    [Fact]
    public async Task TresPinsErradosBloqueiamOEndereco()
    {
        await using var server = StartServer(pin: "1234");
        using var http = new HttpClient();
        var statuses = new List<int>();
        foreach (var query in new[] { "", "?pin=0000", "?pin=0001", "?pin=0002", "?pin=1234" })
        {
            using var response = await http.PostAsync(Url(server, LanProtocol.PrepareUploadPath + query), new StringContent("{}"));
            statuses.Add((int)response.StatusCode);
        }

        Assert.Equal([401, 401, 401, 401, 429], statuses);
    }

    [Fact]
    public async Task CancelarDuranteAPerguntaRecusaOEnvio()
    {
        var asked = new TaskCompletionSource();
        await using var server = StartServer(approve: async (_, ct) =>
        {
            asked.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return true;
        });
        using var http = new HttpClient();
        const string body = """{"files":{"a":{"id":"a","fileName":"x.txt","size":1,"fileType":"text/plain"}}}""";
        var prepare = http.PostAsync(Url(server, LanProtocol.PrepareUploadPath), new StringContent(body));
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));

        using var cancel = await http.PostAsync(Url(server, LanProtocol.CancelPath), content: null);
        using var response = await prepare.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task InfoSemPortaNemProtocoloUsaOsDaConexao()
    {
        using var peer = new FakePeer("""{"alias":"Celular","version":"2.1","fingerprint":"abc"}""");
        using var http = new HttpClient();

        var info = await new LanTransferClient(http).GetInfoAsync(peer.Url, CancellationToken.None);

        Assert.True(info.IsSuccess, info.Message);
        Assert.Equal(peer.Url.Port, info.Value!.Port);
        Assert.Equal("http", info.Value.Protocol);
    }

    [Fact]
    public async Task DestinoQueNaoPedeArquivoNaoEFalha()
    {
        using var peer = new FakePeer(body: "", status: "204 No Content");
        using var http = new HttpClient();
        var path = Path.Combine(_root, "a.txt");
        await File.WriteAllTextAsync(path, "a");
        var sender = LanNodeIdentity.Create("Eu", "PC").ToInfo(LanProtocol.DefaultPort, download: false);

        var result = await new LanTransferClient(http).SendFilesAsync(peer.Url, sender, [path], null, null, CancellationToken.None);

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(0, result.Value!.FilesSent);
    }

    private LanTransferServer StartServer(string? pin = null, Func<LanIncomingRequest, CancellationToken, Task<bool>>? approve = null)
    {
        var server = new LanTransferServer(new LanServerOptions
        {
            Identity = LanNodeIdentity.Create("Servidor", "PC"),
            ReceiveDirectory = Path.Combine(_root, "receive"),
            BindAddress = IPAddress.Loopback,
            Port = 0,
            Pin = pin,
            Approve = approve,
        });
        Assert.True(server.Start().IsSuccess);
        return server;
    }

    private static Uri Url(LanTransferServer server, string path) => new($"http://127.0.0.1:{server.Port}{path}");

    /// <summary>Responde a um único pedido com um corpo fixo, como um peer de terceiros.</summary>
    private sealed class FakePeer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public FakePeer(string body, string status = "200 OK")
        {
            _listener.Start();
            Url = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");
            _ = ServeAsync($"HTTP/1.1 {status}\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}");
        }

        public Uri Url { get; }

        public void Dispose() => _listener.Stop();

        private async Task ServeAsync(string response)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            var buffer = new byte[16 * 1024];
            var read = await stream.ReadAsync(buffer);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(response));
            client.Client.Shutdown(SocketShutdown.Send);
            while (read > 0)
                read = await stream.ReadAsync(buffer);
        }
    }
}
