using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Features.Shortcuts;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class ShortcutWatcherTests
{
    [Fact]
    public async Task A_failed_operation_reports_nothing()
    {
        var reported = new List<string>();
        var watcher = new ShortcutWatcher(
            () => Task.FromResult<AppSettings?>(new AppSettings { AskDeleteDesktopShortcuts = true }),
            reported.AddRange,
            (_, _) => ["novo.lnk"]);
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        orchestrator.OperationStarted += watcher.Track;

        await orchestrator.InstallAsync(new InstallRequest(new PackageIdentity("fake", "a")));

        Assert.Empty(reported);
    }
}
