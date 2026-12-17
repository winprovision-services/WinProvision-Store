using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Elevation;
using WinProvision.Platform.Notifications;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class NotificationPolicyTests
{
    private static readonly NotificationSettings Defaults = new();

    [Fact]
    public void SystemContextIsAlwaysSuppressedEvenForErrors()
    {
        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: true, UserNotificationState.Accepting),
            Defaults,
            NotificationSeverity.Error);

        Assert.Equal(NotificationOutcome.SuppressedBySystemContext, outcome);
    }

    [Fact]
    public void SystemContextTakesPriorityOverSettings()
    {
        var disabled = new NotificationSettings { Enabled = false };

        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: true, UserNotificationState.Accepting),
            disabled,
            NotificationSeverity.Info);

        Assert.Equal(NotificationOutcome.SuppressedBySystemContext, outcome);
    }

    [Fact]
    public void DisabledSettingsSuppressInteractiveNotifications()
    {
        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: false, UserNotificationState.Accepting),
            new NotificationSettings { Enabled = false },
            NotificationSeverity.Error);

        Assert.Equal(NotificationOutcome.SuppressedBySettings, outcome);
    }

    [Theory]
    [InlineData(NotificationSeverity.Info)]
    [InlineData(NotificationSeverity.Success)]
    [InlineData(NotificationSeverity.Warning)]
    public void ErrorsOnlyLevelSuppressesNonErrors(NotificationSeverity severity)
    {
        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: false, UserNotificationState.Accepting),
            new NotificationSettings { Level = "errors" },
            severity);

        Assert.Equal(NotificationOutcome.SuppressedBySettings, outcome);
    }

    [Fact]
    public void ErrorsOnlyLevelStillDeliversErrors()
    {
        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: false, UserNotificationState.Accepting),
            new NotificationSettings { Level = "ERRORS" },
            NotificationSeverity.Error);

        Assert.Equal(NotificationOutcome.Delivered, outcome);
    }

    [Theory]
    [InlineData(UserNotificationState.Busy)]
    [InlineData(UserNotificationState.RunningFullScreen)]
    [InlineData(UserNotificationState.PresentationMode)]
    public void FocusStatesSuppressNotifications(UserNotificationState state)
    {
        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: false, state),
            Defaults,
            NotificationSeverity.Error);

        Assert.Equal(NotificationOutcome.SuppressedByUserState, outcome);
    }

    [Theory]
    [InlineData(UserNotificationState.Accepting)]
    [InlineData(UserNotificationState.Unknown)]
    [InlineData(UserNotificationState.NotPresent)]
    [InlineData(UserNotificationState.QuietTime)]
    [InlineData(UserNotificationState.Application)]
    public void NonFocusStatesDeliver(UserNotificationState state)
    {
        var outcome = NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: false, state),
            Defaults,
            NotificationSeverity.Success);

        Assert.Equal(NotificationOutcome.Delivered, outcome);
    }
}

public sealed class WindowsNotificationServiceTests
{
    private static readonly AppNotification Sample =
        new("Atualização concluída", "git.git foi atualizado.", NotificationSeverity.Success, "packages.upgrade");

    [Fact]
    public async Task DeliversThroughSinkWhenAllGatesAllow()
    {
        var sink = new RecordingSink();
        var service = Build(sink: sink);

        var result = await service.NotifyAsync(Sample);

        Assert.True(result.IsSuccess);
        Assert.Equal(NotificationOutcome.Delivered, result.Value);
        Assert.Equal(1, sink.Calls);
    }

    [Fact]
    public async Task SystemAccountNeverReachesSink()
    {
        var sink = new RecordingSink();
        var service = Build(privilege: PrivilegeLevel.System, sink: sink);

        var result = await service.NotifyAsync(Sample);

        Assert.True(result.IsSuccess);
        Assert.Equal(NotificationOutcome.SuppressedBySystemContext, result.Value);
        Assert.Equal(0, sink.Calls);
    }

    [Fact]
    public async Task NonInteractiveSessionIsTreatedAsSystemContext()
    {
        var sink = new RecordingSink();
        var service = Build(interactive: false, sink: sink);

        var result = await service.NotifyAsync(Sample);

        Assert.Equal(NotificationOutcome.SuppressedBySystemContext, result.Value);
        Assert.Equal(0, sink.Calls);
    }

    [Fact]
    public async Task FullScreenUserIsNotInterrupted()
    {
        var sink = new RecordingSink();
        var service = Build(state: UserNotificationState.RunningFullScreen, sink: sink);

        var result = await service.NotifyAsync(Sample);

        Assert.Equal(NotificationOutcome.SuppressedByUserState, result.Value);
        Assert.Equal(0, sink.Calls);
    }

    [Fact]
    public async Task UnreadableSettingsFallBackToDefaultsAndDeliver()
    {
        var sink = new RecordingSink();
        var service = Build(settings: new FakeSettings(fail: true), sink: sink);

        var result = await service.NotifyAsync(Sample);

        Assert.Equal(NotificationOutcome.Delivered, result.Value);
        Assert.Equal(1, sink.Calls);
    }

    [Fact]
    public async Task FailedStateQueryDoesNotSuppress()
    {
        var sink = new RecordingSink();
        var service = Build(stateFails: true, sink: sink);

        var result = await service.NotifyAsync(Sample);

        Assert.Equal(NotificationOutcome.Delivered, result.Value);
    }

    [Fact]
    public async Task SinkFailureIsReportedAsFailure()
    {
        var service = Build(sink: new RecordingSink(fail: true));

        var result = await service.NotifyAsync(Sample);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.Unknown, result.ErrorCode);
    }

    [Fact]
    public async Task BlankTitleIsRejectedBeforeAnyWork()
    {
        var sink = new RecordingSink();
        var service = Build(sink: sink);

        var result = await service.NotifyAsync(Sample with { Title = "   " });

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
        Assert.Equal(0, sink.Calls);
    }

    private static WindowsNotificationService Build(
        PrivilegeLevel privilege = PrivilegeLevel.Administrator,
        bool interactive = true,
        UserNotificationState state = UserNotificationState.Accepting,
        bool stateFails = false,
        FakeSettings? settings = null,
        RecordingSink? sink = null) =>
        new(
            settings ?? new FakeSettings(),
            new FakeEnvironment(privilege, interactive),
            new FakeProbe(state, stateFails),
            sink ?? new RecordingSink());

    private sealed class FakeSettings(bool fail = false) : ISettingsStore
    {
        public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(fail
                ? OperationResults.Fail<AppSettings>(OperationErrorCode.Unknown, "corrompido")
                : OperationResults.Ok(new AppSettings()));

        public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResult.Ok());

        public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new AppSettings()));
    }

    private sealed class FakeEnvironment(PrivilegeLevel privilege, bool interactive) : IExecutionEnvironment
    {
        public ExecutionContextInfo GetCurrent(ExecutionPhase? explicitPhase = null) =>
            new(ExecutionPhase.Interactive, privilege, interactive, "X64");
    }

    private sealed class FakeProbe(UserNotificationState state, bool fails) : IUserNotificationStateProbe
    {
        public OperationResult<UserNotificationState> Query() => fails
            ? OperationResults.Fail<UserNotificationState>(OperationErrorCode.Unknown, "indisponível")
            : OperationResults.Ok(state);
    }

    private sealed class RecordingSink(bool fail = false) : IUserNotificationSink
    {
        public int Calls { get; private set; }

        public Task<OperationResult> ShowAsync(AppNotification notification, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(fail
                ? OperationResult.Fail(OperationErrorCode.Unknown, "balão recusado")
                : OperationResult.Ok());
        }
    }
}

public sealed class NotificationCategoryTests
{
    private static NotificationOutcome Decide(NotificationSettings settings, NotificationCategory category) =>
        NotificationPolicy.Decide(
            new NotificationEnvironment(IsSystemContext: false, UserNotificationState.Accepting),
            settings, NotificationSeverity.Info, category);

    [Theory]
    [InlineData(NotificationCategory.Updates, NotificationOutcome.Delivered)]
    [InlineData(NotificationCategory.OperationError, NotificationOutcome.Delivered)]
    [InlineData(NotificationCategory.OperationSuccess, NotificationOutcome.SuppressedBySettings)]
    [InlineData(NotificationCategory.OperationProgress, NotificationOutcome.SuppressedBySettings)]
    public void DefaultsNotifyOnlyUpdatesAndErrors(NotificationCategory category, NotificationOutcome expected) =>
        Assert.Equal(expected, Decide(new NotificationSettings(), category));
}
