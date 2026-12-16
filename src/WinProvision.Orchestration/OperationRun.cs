// Comportamento portado de UniGetUI.PackageOperations.AbstractOperation — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.WindowsApi;

namespace WinProvision.Orchestration;

public enum OperationRunState
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Canceled,
}

/// <summary>Nome e versões de um pacote, informados por quem pede a operação (usados no painel e no histórico).</summary>
public sealed record OperationDescription(string Name, string? VersionBefore = null, string? VersionAfter = null)
{
    /// <summary>Programas a fechar, já na vez da operação, antes de executá-la.</summary>
    public IReadOnlyList<LockingProcess>? CloseFirst { get; init; }

    /// <summary>Iniciada pelo app (atualização automática): espera atrás do que o usuário pedir.</summary>
    public bool Background { get; init; }
}

/// <summary>Uma mutação em andamento: estado, saída capturada e cancelamento. Os eventos podem vir de qualquer thread.</summary>
public sealed class OperationRun : IDisposable
{
    public const int MaxOutputLines = 500;
    public const int MaxLineChars = 4096;

    private readonly Lock _gate = new();
    private readonly Queue<string> _output = new();
    private readonly CancellationTokenSource _cancellation;

    internal OperationRun(
        string action,
        PackageIdentity identity,
        OperationDescription? description,
        InstallRequest? install,
        UninstallRequest? uninstall,
        CancellationToken cancellationToken)
    {
        Action = action;
        Identity = identity;
        Description = description ?? new OperationDescription(identity.PackageId);
        Install = install;
        Uninstall = uninstall;
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Token = _cancellation.Token;
    }

    /// <summary><c>install</c>, <c>upgrade</c>, <c>uninstall</c>, <c>download</c>, <c>source-add</c> ou <c>source-remove</c>.</summary>
    public string Action { get; }

    public PackageIdentity Identity { get; }

    public OperationDescription Description { get; }

    public InstallRequest? Install { get; }

    /// <summary>Pasta de destino de um download.</summary>
    public string? DownloadDirectory { get; init; }

    public UninstallRequest? Uninstall { get; }

    public OperationRunState State { get; private set; } = OperationRunState.Queued;

    public OperationResult? Result { get; private set; }

    /// <summary>Percentual informado pelo motor; nulo quando o progresso é indeterminado.</summary>
    public double? Percentage { get; private set; }

    /// <summary>Última linha de saída.</summary>
    public string LiveLine { get; private set; } = "";

    public bool IsFinished => State is OperationRunState.Succeeded or OperationRunState.Failed or OperationRunState.Canceled;

    internal CancellationToken Token { get; }

    /// <summary>Programas que seguravam arquivos do pacote quando a operação falhou.</summary>
    public IReadOnlyList<LockingProcess> LockingProcesses { get; internal set; } = [];

    public event Action<OperationRun>? Changed;

    public IReadOnlyList<string> Output
    {
        get
        {
            lock (_gate)
            {
                return _output.ToArray();
            }
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            if (!IsFinished)
                _cancellation.Cancel();
        }
    }

    internal void Start()
    {
        State = OperationRunState.Running;
        Changed?.Invoke(this);
    }

    internal void Report(OperationProgress progress)
    {
        lock (_gate)
        {
            Percentage = progress.Percentage;
            if (!string.IsNullOrWhiteSpace(progress.Message))
                Append(progress.Message);
        }

        Changed?.Invoke(this);
    }

    internal void Finish(OperationResult result)
    {
        lock (_gate)
        {
            Result = result;
            if (!string.IsNullOrWhiteSpace(result.Message) && result.Message != LiveLine)
                Append(result.Message);
            State = result.Status == OperationStatus.Cancelled ? OperationRunState.Canceled
                : result.IsSuccess ? OperationRunState.Succeeded
                : OperationRunState.Failed;
        }

        Changed?.Invoke(this);
    }

    public void Dispose() => _cancellation.Dispose();

    private void Append(string line)
    {
        LiveLine = line.Trim();
        var text = LogSanitizer.Sanitize(line.TrimEnd());
        _output.Enqueue(text.Length > MaxLineChars ? text[..MaxLineChars] + "…" : text);
        while (_output.Count > MaxOutputLines)
            _output.Dequeue();
    }
}
