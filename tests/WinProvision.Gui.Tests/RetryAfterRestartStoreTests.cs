using Xunit;
using WinProvision.Contracts.Packages;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Tests;

public sealed class RetryAfterRestartStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Only_a_later_boot_takes_the_entry()
    {
        var boot = DateTimeOffset.UtcNow;
        var store = new RetryAfterRestartStore(_path, () => boot);
        store.Queue(new OperationHistoryEntry(boot, "install", "fake", "a",
            Contracts.Operations.OperationStatus.Failed, Contracts.Operations.OperationErrorCode.Unknown, null));

        Assert.True(store.IsQueued(new PackageIdentity("fake", "a")));
        Assert.Empty(store.TakeDue());

        boot = boot.AddHours(1);
        Assert.Equal("a", Assert.Single(store.TakeDue()).PackageId);
        Assert.False(store.IsQueued(new PackageIdentity("fake", "a")));
    }
}
