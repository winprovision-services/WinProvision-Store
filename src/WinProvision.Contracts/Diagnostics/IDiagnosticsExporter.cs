using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Diagnostics;

/// <summary>Resumo de um pacote de diagnóstico gerado.</summary>
public sealed record DiagnosticsBundleSummary(string Path, int LogFiles, int ToolFiles);

/// <summary>
/// Gera um <c>.zip</c> de suporte com logs, saída do <c>doctor</c> e inventário de <c>Tools/</c>, todo sanitizado.
/// O relatório do <c>doctor</c> é injetado por quem compõe a CLI, para que este módulo não conheça a CLI.
/// </summary>
public interface IDiagnosticsExporter
{
    Task<OperationResult<DiagnosticsBundleSummary>> ExportAsync(
        string destinationZipPath,
        Func<CancellationToken, Task<string>> doctorReport,
        CancellationToken cancellationToken = default);
}
