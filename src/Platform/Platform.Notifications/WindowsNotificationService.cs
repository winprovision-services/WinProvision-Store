using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Elevation;

namespace WinProvision.Platform.Notifications;

/// <summary>
/// Envia notificações nativas aplicando, nesta ordem: contexto (nunca em SYSTEM/Session 0), preferências do usuário
/// (<see cref="ISettingsStore"/>) e estado de tela cheia/apresentação (<see cref="IUserNotificationStateProbe"/>).
/// Só então delega a exibição a <see cref="IUserNotificationSink"/>. Não conhece Win32 diretamente.
/// </summary>
public sealed class WindowsNotificationService(
    ISettingsStore settings,
    IExecutionEnvironment environment,
    IUserNotificationStateProbe stateProbe,
    IUserNotificationSink sink) : INotificationService
{
    public async Task<OperationResult<NotificationOutcome>> NotifyAsync(
        AppNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(notification.Title))
            return OperationResults.Fail<NotificationOutcome>(OperationErrorCode.InvalidArgument, "título da notificação obrigatório.");

        var context = environment.GetCurrent();
        var isSystemContext = context.Privilege == PrivilegeLevel.System || !context.IsInteractiveSession;

        // Preferências ilegíveis não podem impedir um alerta de erro: usam-se os padrões.
        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        var preferences = loaded.IsSuccess && loaded.Value is not null
            ? loaded.Value.Notifications
            : new NotificationSettings();

        // Falha na consulta de estado do usuário equivale a "desconhecido", que não suprime.
        var state = stateProbe.Query();
        var userState = state.IsSuccess && state.Value is { } known ? known : UserNotificationState.Unknown;

        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(isSystemContext, userState),
            preferences,
            notification.Severity);

        if (outcome != NotificationOutcome.Delivered)
            return OperationResults.Ok(outcome);

        var shown = await sink.ShowAsync(notification, cancellationToken).ConfigureAwait(false);
        return shown.IsSuccess
            ? OperationResults.Ok(NotificationOutcome.Delivered)
            : OperationResults.Fail<NotificationOutcome>(shown.ErrorCode, shown.Message ?? "falha ao exibir notificação.");
    }
}
