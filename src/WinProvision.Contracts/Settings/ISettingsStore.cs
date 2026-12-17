using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Settings;

/// <summary>
/// Acesso às preferências gerais. Implementações devem gravar de forma atômica e nunca lançar exceções
/// para erros de E/S ou de formato: devolvem <see cref="OperationResult"/> com código estável.
/// </summary>
public interface ISettingsStore
{
    /// <summary>Lê as preferências. Arquivo inexistente resulta em valores padrão.</summary>
    Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Valida e grava as preferências de forma atômica (arquivo temporário + troca).</summary>
    Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    /// <summary>Grava uma cópia JSON das preferências atuais no caminho informado.</summary>
    Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default);

    /// <summary>Lê, valida e aplica um JSON de preferências exportado anteriormente.</summary>
    Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default);

    /// <summary>Volta tudo ao padrão, inclusive os arquivos de preferências guardados à parte.</summary>
    Task<OperationResult> ResetAsync(CancellationToken cancellationToken = default) => SaveAsync(new AppSettings(), cancellationToken);
}
