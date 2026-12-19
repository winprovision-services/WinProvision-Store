using System.Net;
using WinProvision.Platform.LanDistribution;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class LanUploadSessionStoreTests
{
    private static readonly IPAddress Sender = IPAddress.Parse("10.0.0.2");
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly LanUploadSessionStore _store = new();

    [Fact]
    public void SessaoExpiradaECanceladaQuandoOutraAbre()
    {
        var old = Open(Now);

        Open(Now + LanUploadSessionStore.SessionTtl + TimeSpan.FromSeconds(1));

        Assert.True(old.Cancellation.IsCancellationRequested);
        Assert.Equal(403, Status(() => Claim(old, "token", Sender)));
    }

    [Fact]
    public void LimiteDeSessoesResponde429()
    {
        for (var i = 0; i < LanUploadSessionStore.MaxActiveSessions; i++)
            Open(Now);

        Assert.Equal(429, Status(() => Open(Now)));
    }

    [Fact]
    public void OutroEnderecoNaoEnviaNemCancela()
    {
        var session = Open(Now);
        var other = IPAddress.Parse("10.0.0.3");

        Assert.Equal(403, Status(() => Claim(session, "token", other)));
        Assert.Equal(403, Status(() => _store.Cancel(session.Id, other)));
        Assert.False(session.Cancellation.IsCancellationRequested);
    }

    [Fact]
    public void ArquivoLiberadoPodeSerTentadoDeNovo()
    {
        var session = Open(Now);
        var (_, file) = Claim(session, "token", Sender);
        Assert.Equal(409, Status(() => Claim(session, "token", Sender)));

        _store.Release(file);

        Assert.Same(file, Claim(session, "token", Sender).File);
    }

    private UploadSession Open(DateTimeOffset now) =>
        _store.Open(new Dictionary<string, PendingFile> { ["a"] = new("a.txt", 1, null, "token") }, now, Sender);

    private (UploadSession Session, PendingFile File) Claim(UploadSession session, string token, IPAddress sender) =>
        _store.Claim(session.Id, "a", token, sender, _ => { });

    private static int Status(Action action) => Assert.Throws<LanHttpException>(action).StatusCode;
}
