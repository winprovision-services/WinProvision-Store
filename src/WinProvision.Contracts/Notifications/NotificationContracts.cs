using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Notifications;

/// <summary>Gravidade de uma notificação. Ordem crescente: <see cref="Info"/> é a menor.</summary>
public enum NotificationSeverity
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Error = 3
}

/// <summary>Assunto da notificação; cada um tem sua própria preferência do usuário.</summary>
public enum NotificationCategory
{
    General = 0,
    Updates = 1,
    OperationError = 2,
    OperationSuccess = 3,
    /// <summary>Operação em andamento; exibida sem som.</summary>
    OperationProgress = 4
}

/// <summary>
/// Notificação nativa do Windows. <paramref name="Tag"/> identifica a origem (ex.: <c>packages.upgrade</c>) e é usado
/// em registros; <paramref name="ActionUri"/> é opcional e aponta para a tela ou o recurso relacionado.
/// </summary>
public sealed record AppNotification(
    string Title,
    string Body,
    NotificationSeverity Severity,
    string Tag,
    Uri? ActionUri = null,
    NotificationCategory Category = NotificationCategory.General);

/// <summary>Resultado de uma tentativa de notificação. Supressões não são erros.</summary>
public enum NotificationOutcome
{
    Delivered = 0,
    /// <summary>Execução em Session 0, como SYSTEM (<c>SetupComplete</c>) ou sem sessão interativa.</summary>
    SuppressedBySystemContext = 1,
    /// <summary>Notificações desativadas ou nível <c>errors</c> para uma mensagem que não é erro.</summary>
    SuppressedBySettings = 2,
    /// <summary>O usuário está em tela cheia, jogo, apresentação ou com a tela ocupada.</summary>
    SuppressedByUserState = 3,
    /// <summary>A janela do aplicativo está na tela: o usuário já vê o que aconteceu.</summary>
    SuppressedByAppOnScreen = 4,
    /// <summary>A mesma notificação já foi exibida há pouco.</summary>
    SuppressedByRepetition = 5
}

/// <summary>Estado do usuário segundo <c>SHQueryUserNotificationState</c>, em forma independente do Win32.</summary>
public enum UserNotificationState
{
    Unknown = 0,
    NotPresent = 1,
    Busy = 2,
    RunningFullScreen = 3,
    PresentationMode = 4,
    Accepting = 5,
    QuietTime = 6,
    Application = 7
}

/// <summary>Ponto de entrada das notificações. Aplica supressão antes de exibir.</summary>
public interface INotificationService
{
    Task<OperationResult<NotificationOutcome>> NotifyAsync(AppNotification notification, CancellationToken cancellationToken = default);
}

/// <summary>Consulta o estado do usuário (tela cheia, apresentação, ocupado). Implementação nativa fica em Core.</summary>
public interface IUserNotificationStateProbe
{
    OperationResult<UserNotificationState> Query();
}

/// <summary>Exibe uma notificação já aprovada pela política. Implementação nativa fica em Core.</summary>
public interface IUserNotificationSink
{
    Task<OperationResult> ShowAsync(AppNotification notification, CancellationToken cancellationToken = default);
}
