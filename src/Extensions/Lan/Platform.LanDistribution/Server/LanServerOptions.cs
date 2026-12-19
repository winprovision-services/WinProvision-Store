using System.Net;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Configuração do servidor LAN. Padrões seguros: recebimento ligado, Seed e PIN desligados.</summary>
public sealed record LanServerOptions
{
    public required LanNodeIdentity Identity { get; init; }

    /// <summary>Pasta de recebimento; arquivos só são gravados aqui, com nome validado.</summary>
    public required string ReceiveDirectory { get; init; }

    public int Port { get; init; } = LanProtocol.DefaultPort;

    public IPAddress BindAddress { get; init; } = IPAddress.Any;

    /// <summary>PIN opcional (4 a 16 caracteres) exigido em <c>prepare-upload</c> e <c>download</c>.</summary>
    public string? Pin { get; init; }

    public bool AcceptUploads { get; init; } = true;

    /// <summary>Quando verdadeiro, serve os arquivos registrados com <c>RegisterSeedAsync</c>.</summary>
    public bool AllowSeed { get; init; }

    /// <summary>Pergunta se o envio deve ser aceito. <c>null</c> aceita tudo (CLI sem interação).</summary>
    public Func<LanIncomingRequest, CancellationToken, Task<bool>>? Approve { get; init; }

    /// <summary>Sem resposta nesse prazo, o envio é recusado.</summary>
    public TimeSpan ApprovalTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public long MaxFileBytes { get; init; } = LanProtocol.DefaultMaxFileBytes;
}
