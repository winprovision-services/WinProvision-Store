using WinProvision.Contracts.Operations;

namespace WinProvision.Core.WindowsApi;

/// <summary>Processo que mantém um ou mais arquivos bloqueados (identificado via Restart Manager).</summary>
public sealed record LockingProcess(
    int ProcessId,
    string ApplicationName,
    LockingProcessKind Kind = LockingProcessKind.Unknown,
    long StartTime = 0,
    string ExecutableName = "")
{
    public bool CanBeClosed => Kind is LockingProcessKind.Window or LockingProcessKind.Console
        || (Kind == LockingProcessKind.Unknown && ExecutableName.Length > 0);

    public string DisplayName => ExecutableName.Length == 0
        ? (ApplicationName.Length > 0 ? ApplicationName : $"PID {ProcessId}")
        : ApplicationName.Length == 0
            || ApplicationName.Equals(ExecutableName, StringComparison.OrdinalIgnoreCase)
            || ApplicationName.Equals(Path.GetFileNameWithoutExtension(ExecutableName), StringComparison.OrdinalIgnoreCase)
                ? ExecutableName
                : $"{ApplicationName} ({ExecutableName})";
}

public enum LockingProcessKind
{
    Unknown,
    Window,
    Console,
    Service,
    Explorer,
    Critical,
}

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
