using Windows.Win32.UI.Shell;
using WinProvision.Contracts.Notifications;
using WinProvision.Core.WindowsApi;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class NotificationMappingTests
{
    [Theory]
    [InlineData(1, UserNotificationState.NotPresent)]
    [InlineData(2, UserNotificationState.Busy)]
    [InlineData(3, UserNotificationState.RunningFullScreen)]
    [InlineData(4, UserNotificationState.PresentationMode)]
    [InlineData(5, UserNotificationState.Accepting)]
    [InlineData(6, UserNotificationState.QuietTime)]
    [InlineData(7, UserNotificationState.Application)]
    public void EveryNativeStateMapsToItsContractValue(int native, UserNotificationState expected)
    {
        Assert.Equal(expected, UserNotificationStateProbe.Map((QUERY_USER_NOTIFICATION_STATE)native));
    }

    [Fact]
    public void UnknownNativeValueMapsToUnknown()
    {
        Assert.Equal(UserNotificationState.Unknown, UserNotificationStateProbe.Map((QUERY_USER_NOTIFICATION_STATE)999));
    }

    [Theory]
    [InlineData(NotificationSeverity.Info, 0x1u)]
    [InlineData(NotificationSeverity.Success, 0x1u)]
    [InlineData(NotificationSeverity.Warning, 0x2u)]
    [InlineData(NotificationSeverity.Error, 0x3u)]
    public void SeverityMapsToBalloonIcon(NotificationSeverity severity, uint expected)
    {
        Assert.Equal(expected, ShellNotificationSink.MapFlags(severity));
    }

    [Fact]
    public void NotifyIconStructMatchesShellapiSizeOn64Bit()
    {
        // shellapi.h: NOTIFYICONDATAW tem 976 bytes em 64 bits (x64 e ARM64). Divergir quebra o cbSize aceito pelo shell.
        if (Environment.Is64BitProcess)
            Assert.Equal(976, ShellNotificationSink.StructSize);
    }
}
