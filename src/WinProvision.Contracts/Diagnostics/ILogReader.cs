using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Diagnostics;

/// <summary>
/// Leitura, filtragem e limpeza dos logs rotacionados. Implementações leem em streaming (sem carregar o arquivo
/// inteiro) e devolvem <see cref="OperationResult"/> com código estável em vez de lançar exceções de E/S.
/// Todo texto devolvido já vem sanitizado (sem tokens nem caminhos de usuário).
/// </summary>
public interface ILogReader
{
    Task<OperationResult<IReadOnlyList<LogSourceInfo>>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Últimas <see cref="LogQuery.Lines"/> linhas em ordem cronológica, após o filtro de severidade.</summary>
    Task<OperationResult<IReadOnlyList<LogEntry>>> TailAsync(LogQuery query, CancellationToken cancellationToken = default);

    /// <summary>Remove os arquivos de uma fonte (ou de todas, se <paramref name="source"/> for nulo), inclusive as rotações.</summary>
    Task<OperationResult> ClearAsync(string? source, CancellationToken cancellationToken = default);
}
