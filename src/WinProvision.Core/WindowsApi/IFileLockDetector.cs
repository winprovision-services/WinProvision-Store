using WinProvision.Contracts.Operations;

namespace WinProvision.Core.WindowsApi;

/// <summary>Processo que mantém um ou mais arquivos bloqueados (identificado via Restart Manager).</summary>
public sealed record LockingProcess(int ProcessId, string ApplicationName);

/// <summary>
/// Descobre quais processos mantêm arquivos bloqueados, antes de upgrades ou desinstalações.
/// </summary>
public interface IFileLockDetector
{
    Task<OperationResult<IReadOnlyList<LockingProcess>>> DetectAsync(
        IReadOnlyCollection<string> filePaths,
        CancellationToken cancellationToken = default);
}

/// <summary>Verificação leve de conectividade antes de bootstrap ou download.</summary>
public interface IConnectivityProbe
{
    bool IsOnline();

    Task<OperationResult> EnsureOnlineAsync(CancellationToken cancellationToken = default);
}
