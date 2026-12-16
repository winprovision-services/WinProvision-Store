// Porte adaptado de UniGetUI.Avalonia.Infrastructure.AvaloniaOperationRegistry e WindowsAppNotificationBridge — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-55).
using WinProvision.Contracts.Notifications;
using WinProvision.Gui.Features.History;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.Notifications;

/// <summary>
/// Transforma operações em notificações, uma por lote em vez de uma por pacote: só quando a fila esvazia.
/// A decisão de exibir (preferências, janela na tela, tela cheia) fica em <see cref="INotificationService"/>.
/// </summary>
public sealed class OperationNotifier(INotificationService notifications, Func<Task>? settle = null)
{
    public const string ProgressTag = "operations.progress";
    public const string SuccessTag = "operations.success";
    public const string ErrorTag = "operations.error";

    private readonly Func<Task> _settle = settle ?? (() => Task.Delay(TimeSpan.FromSeconds(3)));
    private readonly Lock _gate = new();
    private readonly HashSet<OperationRun> _active = [];
    private readonly List<OperationRun> _finished = [];

    public void Track(OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        bool startsBatch;
        lock (_gate)
        {
            startsBatch = _active.Count == 0 && _finished.Count == 0;
            _active.Add(run);
        }

        run.Changed += OnChanged;
        if (startsBatch)
        {
            _ = SendAsync("Operação em andamento", OperationText.Title(run.Action, run.Description.Name),
                NotificationSeverity.Info, ProgressTag, NotificationCategory.OperationProgress);
        }

        // A operação pode ter terminado antes da inscrição.
        OnChanged(run);
    }

    private void OnChanged(OperationRun run)
    {
        if (!run.IsFinished)
            return;

        lock (_gate)
        {
            if (!_active.Remove(run))
                return;
            _finished.Add(run);
            if (_active.Count > 0)
            {
                run.Changed -= OnChanged;
                return;
            }
        }

        run.Changed -= OnChanged;
        _ = FlushAsync();
    }

    /// <summary>Espera um instante (a próxima operação do lote pode estar chegando) e envia o resumo.</summary>
    private async Task FlushAsync()
    {
        await _settle();
        OperationRun[] batch;
        lock (_gate)
        {
            if (_active.Count > 0 || _finished.Count == 0)
                return;
            batch = [.. _finished];
            _finished.Clear();
        }

        // Operações canceladas pelo próprio usuário não geram aviso.
        var failed = batch.Where(run => run.State == OperationRunState.Failed).ToList();
        var succeeded = batch.Where(run => run.State == OperationRunState.Succeeded).ToList();

        if (failed.Count > 0)
        {
            await SendAsync(
                failed.Count == 1 ? OperationText.Failure(failed[0]) : $"{failed.Count} operações falharam",
                failed.Count == 1 ? failed[0].Result?.Message ?? "Veja o painel de operações." : Names(failed),
                NotificationSeverity.Error, ErrorTag, NotificationCategory.OperationError);
        }

        if (succeeded.Count > 0)
        {
            await SendAsync(
                succeeded.Count == 1 ? OperationText.Success(succeeded[0]) : $"{succeeded.Count} operações concluídas",
                Names(succeeded),
                NotificationSeverity.Success, SuccessTag, NotificationCategory.OperationSuccess);
        }
    }

    private static string Names(IReadOnlyList<OperationRun> runs) =>
        string.Join(", ", runs.Take(3).Select(run => run.Description.Name)) + (runs.Count > 3 ? "…" : "");

    private Task SendAsync(string title, string body, NotificationSeverity severity, string tag, NotificationCategory category) =>
        notifications.NotifyAsync(new AppNotification(title, body, severity, tag, Category: category));
}
