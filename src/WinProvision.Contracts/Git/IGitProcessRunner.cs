using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Git;

/// <summary>Executa o binário <c>git</c> entregando a saída linha a linha.</summary>
public interface IGitProcessRunner
{
    /// <summary>
    /// <c>Value</c> é o código de saída: um git que rodou e devolveu erro ainda é <c>Success</c>. Falha quando o git não
    /// pôde ser iniciado ou estourou o tempo; <c>Cancelled</c> quando o pedido foi cancelado (o processo é encerrado).
    /// </summary>
    Task<OperationResult<int>> RunAsync(GitProcessRequest request, Action<GitOutputLine>? onLine = null,
        CancellationToken cancellationToken = default);
}
