using Windows.Win32;
using Windows.Win32.UI.Shell;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;

namespace WinProvision.Core.WindowsApi;

/// <summary>
/// Lê <c>SHQueryUserNotificationState</c> (CsWin32) e o traduz para <see cref="UserNotificationState"/>.
/// Falhas do sistema viram <see cref="OperationErrorCode.Unknown"/>; quem chama deve tratar <c>Unknown</c> como "pode notificar".
/// </summary>
public sealed class UserNotificationStateProbe : IUserNotificationStateProbe
{
    public OperationResult<UserNotificationState> Query()
    {
        var hr = PInvoke.SHQueryUserNotificationState(out var state);
        if (hr.Value < 0)
        {
            return OperationResults.Fail<UserNotificationState>(OperationErrorCode.Unknown,
                $"SHQueryUserNotificationState falhou: 0x{hr.Value:X8}.");
        }

        return OperationResults.Ok(Map(state));
    }

    internal static UserNotificationState Map(QUERY_USER_NOTIFICATION_STATE state) => state switch
    {
        QUERY_USER_NOTIFICATION_STATE.QUNS_NOT_PRESENT => UserNotificationState.NotPresent,
        QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY => UserNotificationState.Busy,
        QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN => UserNotificationState.RunningFullScreen,
        QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE => UserNotificationState.PresentationMode,
        QUERY_USER_NOTIFICATION_STATE.QUNS_ACCEPTS_NOTIFICATIONS => UserNotificationState.Accepting,
        QUERY_USER_NOTIFICATION_STATE.QUNS_QUIET_TIME => UserNotificationState.QuietTime,
        QUERY_USER_NOTIFICATION_STATE.QUNS_APP => UserNotificationState.Application,
        _ => UserNotificationState.Unknown,
    };
}
