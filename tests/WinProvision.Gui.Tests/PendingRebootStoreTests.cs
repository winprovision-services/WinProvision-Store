using WinProvision.Contracts.Packages;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class PendingRebootStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void A_new_boot_empties_the_list()
    {
        var boot = DateTimeOffset.UtcNow;
        new PendingRebootStore(_path, () => boot).Record(new PackageIdentity("fake", "a"), "A");

        Assert.Equal("A", Assert.Single(new PendingRebootStore(_path, () => boot).Pending).Name);
        Assert.Empty(new PendingRebootStore(_path, () => boot.AddHours(1)).Pending);
    }
}
