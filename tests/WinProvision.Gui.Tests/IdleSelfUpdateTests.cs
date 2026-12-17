using Xunit;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;
using WinProvision.Gui.Features.Updates;

namespace WinProvision.Gui.Tests;

public sealed class IdleSelfUpdateTests
{
    [Fact]
    public async Task InstallsAndQuitsOnlyWhenIdleElevatedAndEnabled()
    {
        var run = new Run { Elevated = true };
        Assert.True(await run.Build().TickAsync());
        Assert.Equal(1, run.Applied);
        Assert.True(run.Quit);
    }

    [Theory]
    [InlineData("busy")]
    [InlineData("onscreen")]
    [InlineData("unsaved")]
    [InlineData("disabled")]
    [InlineData("notidle")]
    public async Task DoesNothingWhileTheUserIsUsingTheApp(string reason)
    {
        var run = new Run { Elevated = true };
        switch (reason)
        {
            case "busy": run.Busy = true; break;
            case "onscreen": run.OnScreen = true; break;
            case "unsaved": run.Unsaved = true; break;
            case "disabled": run.Settings = new AppSettings(); break;
            case "notidle": run.Settings = new AppSettings { AutoUpdate = new AutoUpdateSettings { SelfUpdateEnabled = true } }; break;
        }

        Assert.False(await run.Build().TickAsync());
        Assert.Equal(0, run.Applied);
        Assert.False(run.Quit);
    }

    [Fact]
    public async Task WithoutElevationItOnlyNotifiesOncePerVersion()
    {
        var run = new Run { Elevated = false };
        var idle = run.Build();

        await idle.TickAsync();
        await idle.TickAsync();

        Assert.Equal(0, run.Applied);
        Assert.Equal(1, run.Notifications);
    }

    private sealed class Run
    {
        public bool Elevated, Busy, OnScreen, Unsaved, Quit;
        public int Applied, Notifications;
        public AppSettings Settings = new()
        {
            AutoUpdate = new AutoUpdateSettings { SelfUpdateEnabled = true, InstallWhenIdle = true },
        };

        public IdleSelfUpdate Build() => new(new Store(this), new Updater(this), new Notifier(this),
            () => Busy, () => OnScreen, () => Unsaved, () => Elevated, () => Quit = true);

        private sealed class Store(Run run) : ISettingsStore
        {
            public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(OperationResults.Ok(run.Settings));

            public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        }

        private sealed class Updater(Run run) : IAppSelfUpdater
        {
            public Task<OperationResult<AppUpdateCheck>> CheckAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(OperationResults.Ok(new AppUpdateCheck("1.0.0", "2.0.0", true, null)));

            public Task<OperationResult> ApplyAsync(CancellationToken cancellationToken = default)
            {
                run.Applied++;
                return Task.FromResult(OperationResult.Ok());
            }
        }

        private sealed class Notifier(Run run) : INotificationService
        {
            public Task<OperationResult<NotificationOutcome>> NotifyAsync(AppNotification notification, CancellationToken cancellationToken = default)
            {
                run.Notifications++;
                return Task.FromResult(OperationResults.Ok(NotificationOutcome.Delivered));
            }
        }
    }
}
