using System.Net;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.LanDistribution;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class LanPeerResolverTests
{
    private readonly LanPeerRegistry _registry = new(TimeSpan.FromMinutes(2));

    [Fact]
    public async Task UrlDiretaNaoFazBusca()
    {
        var scanner = new FakeScanner(_registry);

        var result = await Resolve(scanner, "https://10.0.0.5:5000/qualquer/coisa");

        Assert.Equal("https://10.0.0.5:5000/", result.Value!.ToString());
        Assert.Equal(0, scanner.Scans);
    }

    [Fact]
    public async Task IpConhecidoUsaOEsquemaAnunciadoSemBusca()
    {
        _registry.Upsert(Info("Celular", "https"), IPAddress.Parse("10.0.0.7"), DateTimeOffset.UtcNow);
        var scanner = new FakeScanner(_registry);

        var result = await Resolve(scanner, "10.0.0.7");

        Assert.Equal("https://10.0.0.7:53317/", result.Value!.ToString());
        Assert.Equal(0, scanner.Scans);
    }

    [Fact]
    public async Task IpDesconhecidoSemRespostaCaiEmHttp()
    {
        var scanner = new FakeScanner(_registry);

        var result = await Resolve(scanner, "10.0.0.9:6000");

        Assert.Equal("http://10.0.0.9:6000/", result.Value!.ToString());
        Assert.Equal(1, scanner.Scans);
    }

    [Fact]
    public async Task AliasIgnoraMaiusculas()
    {
        var scanner = new FakeScanner(_registry, (Info("Notebook"), "10.0.0.3"));

        var result = await Resolve(scanner, "notebook");

        Assert.Equal("http://10.0.0.3:53317/", result.Value!.ToString());
    }

    [Fact]
    public async Task AliasRepetidoPedeOIp()
    {
        var scanner = new FakeScanner(_registry, (Info("PC", fingerprint: "a"), "10.0.0.3"), (Info("PC", fingerprint: "b"), "10.0.0.4"));

        var result = await Resolve(scanner, "PC");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Theory]
    [InlineData("[fd00::1]:6000", "http://[fd00::1]:6000/")]
    [InlineData("[fd00::1]", "http://[fd00::1]:53317/")]
    [InlineData("fd00::1", "http://[fd00::1]:53317/")]
    public async Task Ipv6UsaColchetesEPortaInformada(string target, string expected)
    {
        var result = await Resolve(new FakeScanner(_registry), target);

        Assert.Equal(expected, result.Value!.ToString());
    }

    private Task<OperationResult<Uri>> Resolve(FakeScanner scanner, string target) =>
        new LanPeerResolver(_registry, scanner).ResolveAsync(target, CancellationToken.None);

    private static LanDeviceInfo Info(string alias, string protocol = "http", string fingerprint = "fp") =>
        new(alias, "2.0", "PC", "desktop", fingerprint, 53317, protocol, false, null);

    private sealed class FakeScanner(LanPeerRegistry registry, params (LanDeviceInfo Info, string Address)[] found) : ILanPeerScanner
    {
        public int Scans { get; private set; }

        public Task<OperationResult<IReadOnlyList<LanPeer>>> ScanAsync(CancellationToken ct)
        {
            Scans++;
            foreach (var (info, address) in found)
                registry.Upsert(info, IPAddress.Parse(address), DateTimeOffset.UtcNow);
            return Task.FromResult(OperationResults.Ok(registry.Snapshot(DateTimeOffset.UtcNow)));
        }
    }
}
