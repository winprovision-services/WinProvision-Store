using System.Net;
using System.Text;
using WinProvision.Platform.Icons;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class PackageIconRepositoryTests : IDisposable
{
    private const string Index = """
        {"version":3,"icons":{
          "winget:Google.Chrome":"winget/g/google/chrome/icon-1.png",
          "msstore:9NKSQGP7F2NH":"msstore/9/x/icon-2.png",
          "choco:git":"choco/g/git/icon-3.png",
          "unigetui:vlc":"unigetui/v/vlc/icon-4.png",
          "winget:Bad.Path":"../../evil.png",
          "winget:Bad.Url":"https://evil/x.png"}}
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-icons-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("winget", "google.chrome", "winget", "winget/g/google/chrome/icon-1.png")]
    [InlineData("winget", "9NKSQGP7F2NH", "msstore", "msstore/9/x/icon-2.png")]
    [InlineData("chocolatey", "git.install", null, "choco/g/git/icon-3.png")]
    [InlineData("chocolatey", "vlc", null, "unigetui/v/vlc/icon-4.png")]
    [InlineData("winget", "Other.Vlc", "winget", null)]
    [InlineData("winget", "Bad.Path", "winget", null)]
    [InlineData("winget", "Bad.Url", "winget", null)]
    public void Find_resolve_o_caminho_do_pacote(string provider, string id, string? source, string? expected) =>
        Assert.Equal(expected, PackageIconIndex.Parse(Encoding.UTF8.GetBytes(Index)).Find(provider, id, source));

    [Fact]
    public async Task GetPathAsync_baixa_indice_e_icone_uma_unica_vez()
    {
        var handler = new FakeCdn();
        using var repository = new PackageIconRepository(
            new BoundedIconCache(Path.Combine(_root, "icons")), Path.Combine(_root, "index.json"), handler);

        var first = await repository.GetPathAsync("winget", "Google.Chrome", "winget");
        var second = await repository.GetPathAsync("winget", "Google.Chrome", "winget");

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Equal(["/v3/index.json", "/v3/winget/g/google/chrome/icon-1.png"], handler.Requests);
    }

    [Fact]
    public async Task GetPathAsync_sem_rede_devolve_nulo()
    {
        using var repository = new PackageIconRepository(
            new BoundedIconCache(Path.Combine(_root, "icons")), Path.Combine(_root, "index.json"), new FakeCdn { Offline = true });

        Assert.Null(await repository.GetPathAsync("winget", "Google.Chrome", "winget"));
    }

    [Fact]
    public async Task GetFileAsync_baixa_de_novo_e_usa_o_cache_sem_rede()
    {
        var handler = new FakeCdn();
        using var repository = new PackageIconRepository(
            new BoundedIconCache(Path.Combine(_root, "icons")), Path.Combine(_root, "index.json"), handler);

        var first = await repository.GetFileAsync("office/media/word.png");

        Assert.NotNull(first);
        Assert.Equal(first, await repository.GetFileAsync("office/media/word.png"));
        Assert.Equal(["/v3/office/media/word.png", "/v3/office/media/word.png"], handler.Requests);
        handler.Offline = true;
        Assert.Equal(first, await repository.GetFileAsync("office/media/word.png"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class FakeCdn : HttpMessageHandler
    {
        public bool Offline { get; set; }
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline)
                throw new HttpRequestException("sem rede");

            Requests.Add(request.RequestUri!.AbsolutePath);
            var body = request.RequestUri.AbsolutePath.EndsWith(".json", StringComparison.Ordinal) ? Index : "png";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
