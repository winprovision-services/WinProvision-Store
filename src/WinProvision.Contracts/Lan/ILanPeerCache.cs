using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Lan;

/// <summary>
/// Pedido de um payload identificado pelo SHA-256 esperado. Hash e tamanho são obrigatórios: sem eles nada é aceito.
/// </summary>
public sealed record LanPayloadQuery(string Sha256, string FileName, long SizeBytes);

/// <summary>
/// Cache de instaladores na LAN (BLOCO-27). Desligado por padrão em <c>ISettingsStore</c> (<c>lan.enabled</c>).
/// A implementação grava o arquivo em <c>destinationPath</c> e só devolve sucesso quando o conteúdo confere com o SHA-256.
/// Qualquer falha (desligado, peer offline, hash divergente) significa "não encontrado": o chamador segue pela internet.
/// </summary>
public interface ILanPeerCache
{
    Task<OperationResult<string>> TryFetchAsync(
        LanPayloadQuery query,
        string destinationPath,
        CancellationToken cancellationToken = default);
}
