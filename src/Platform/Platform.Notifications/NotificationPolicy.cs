using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Settings;

namespace WinProvision.Platform.Notifications;

/// <summary>Contexto observado no momento do envio.</summary>
/// <param name="IsSystemContext">Verdadeiro em SYSTEM, Session 0 ou sem sessão interativa.</param>
/// <param name="UserState">Estado do usuário; <see cref="UserNotificationState.Unknown"/> não suprime.</param>
public sealed record NotificationEnvironment(bool IsSystemContext, UserNotificationState UserState);

/// <summary>
/// Política pura de supressão, sem E/S: a ordem de avaliação é contexto de sistema, preferências e, por último,
/// estado do usuário. Uma mensagem suprimida nunca chega ao sink.
/// </summary>
public static class NotificationPolicy
{
    /// <summary>Valor de <see cref="NotificationSettings.Level"/> que envia apenas erros.</summary>
    public const string ErrorsOnlyLevel = "errors";

    public static NotificationOutcome Decide(
        NotificationEnvironment environment,
        NotificationSettings settings,
        NotificationSeverity severity,
        NotificationCategory category = NotificationCategory.General)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(settings);

        if (environment.IsSystemContext)
            return NotificationOutcome.SuppressedBySystemContext;

        if (!settings.Enabled)
            return NotificationOutcome.SuppressedBySettings;

        if (string.Equals(settings.Level, ErrorsOnlyLevel, StringComparison.OrdinalIgnoreCase)
            && severity != NotificationSeverity.Error)
            return NotificationOutcome.SuppressedBySettings;

        if (!IsCategoryEnabled(settings, category))
            return NotificationOutcome.SuppressedBySettings;

        return IsFocusState(environment.UserState)
            ? NotificationOutcome.SuppressedByUserState
            : NotificationOutcome.Delivered;
    }

    private static bool IsCategoryEnabled(NotificationSettings settings, NotificationCategory category) => category switch
    {
        NotificationCategory.Updates => settings.Updates,
        NotificationCategory.OperationError => settings.Errors,
        NotificationCategory.OperationSuccess => settings.Success,
        NotificationCategory.OperationProgress => settings.Progress,
        _ => true,
    };

    /// <summary>Janela em que uma notificação idêntica não se repete.</summary>
    public static TimeSpan RepetitionWindow(NotificationCategory category) =>
        category == NotificationCategory.Updates ? TimeSpan.FromHours(12) : TimeSpan.FromMinutes(1);

    /// <summary>Tela cheia, apresentação e "ocupado" pedem silêncio; os demais estados permitem a notificação.</summary>
    public static bool IsFocusState(UserNotificationState state) => state is
        UserNotificationState.Busy or
        UserNotificationState.RunningFullScreen or
        UserNotificationState.PresentationMode;
}
