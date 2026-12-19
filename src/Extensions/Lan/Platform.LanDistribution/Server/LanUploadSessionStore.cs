using System.Net;
using System.Security.Cryptography;

namespace WinProvision.Platform.LanDistribution;

internal enum LanFileState
{
    Pending,
    InProgress,
    Received,
}

internal sealed class PendingFile(string fileName, long size, string? sha256, string token)
{
    public string FileName { get; } = fileName;

    public long Size { get; } = size;

    public string? Sha256 { get; } = sha256;

    public string Token { get; } = token;

    /// <summary>Alterado só pelo <see cref="LanUploadSessionStore"/>, sob o lock dele.</summary>
    public LanFileState State { get; set; } = LanFileState.Pending;
}

internal sealed class UploadSession(string id, Dictionary<string, PendingFile> files, DateTimeOffset createdUtc, IPAddress? sender)
{
    /// <summary>Só este endereço envia ou cancela a sessão.</summary>
    public IPAddress? Sender { get; } = sender;

    public string Id { get; } = id;

    public Dictionary<string, PendingFile> Files { get; } = files;

    public DateTimeOffset CreatedUtc { get; } = createdUtc;

    public CancellationTokenSource Cancellation { get; } = new();
}

/// <summary>Sessões de recebimento: limite de sessões ativas, expiração por TTL e um token por arquivo. Thread-safe.</summary>
internal sealed class LanUploadSessionStore
{
    public const int MaxActiveSessions = 8;
    public static readonly TimeSpan SessionTtl = TimeSpan.FromHours(1);

    private readonly Lock _sync = new();
    private readonly Dictionary<string, UploadSession> _sessions = new(StringComparer.Ordinal);

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    /// <summary>Abre uma sessão, descartando antes as expiradas. Lotada, responde 429.</summary>
    public UploadSession Open(Dictionary<string, PendingFile> files, DateTimeOffset now, IPAddress? sender)
    {
        var session = new UploadSession(NewToken(), files, now, sender);
        lock (_sync)
        {
            PruneLocked(now);
            if (_sessions.Count >= MaxActiveSessions)
                throw new LanHttpException(429, "muitas sessões de recebimento ativas");
            _sessions[session.Id] = session;
        }

        return session;
    }

    /// <summary>
    /// Reserva um arquivo para transferência. <paramref name="validate"/> roda antes da reserva e, se lançar, o arquivo
    /// continua pendente.
    /// </summary>
    public (UploadSession Session, PendingFile File) Claim(
        string sessionId, string fileId, string token, IPAddress? sender, Action<PendingFile> validate)
    {
        lock (_sync)
        {
            if (!_sessions.TryGetValue(sessionId, out var session))
                throw new LanHttpException(403, "sessão inválida ou cancelada");
            if (!Equals(session.Sender, sender))
                throw new LanHttpException(403, "sessão de outro endereço");
            if (!session.Files.TryGetValue(fileId, out var file) || !LanRequestGuards.SecretMatches(file.Token, token))
                throw new LanHttpException(403, "token de arquivo inválido");
            if (file.State != LanFileState.Pending)
                throw new LanHttpException(409, "arquivo já recebido ou em transferência");

            validate(file);
            file.State = LanFileState.InProgress;
            return (session, file);
        }
    }

    /// <summary>Marca o arquivo como recebido; o último encerra a sessão.</summary>
    public void MarkReceived(UploadSession session, PendingFile file)
    {
        lock (_sync)
        {
            file.State = LanFileState.Received;
            if (session.Files.Values.All(f => f.State == LanFileState.Received))
                _sessions.Remove(session.Id);
        }
    }

    /// <summary>Devolve um arquivo cuja transferência falhou, para permitir nova tentativa.</summary>
    public void Release(PendingFile file)
    {
        lock (_sync)
        {
            if (file.State == LanFileState.InProgress)
                file.State = LanFileState.Pending;
        }
    }

    /// <summary>Encerra a sessão e interrompe os uploads em andamento (o parcial é apagado pelo próprio upload).</summary>
    public void Cancel(string sessionId, IPAddress? sender)
    {
        UploadSession? session;
        lock (_sync)
        {
            if (!_sessions.TryGetValue(sessionId, out session))
                return;
            if (!Equals(session.Sender, sender))
                throw new LanHttpException(403, "sessão de outro endereço");
            _sessions.Remove(sessionId);
        }

        session.Cancellation.Cancel();
    }

    public void CancelAll()
    {
        lock (_sync)
        {
            foreach (var session in _sessions.Values)
                session.Cancellation.Cancel();
            _sessions.Clear();
        }
    }

    private void PruneLocked(DateTimeOffset now)
    {
        foreach (var expired in _sessions.Where(pair => now - pair.Value.CreatedUtc > SessionTtl).Select(pair => pair.Key).ToList())
        {
            _sessions[expired].Cancellation.Cancel();
            _sessions.Remove(expired);
        }
    }
}
