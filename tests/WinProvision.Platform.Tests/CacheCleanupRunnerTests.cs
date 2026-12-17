using Xunit;
using WinProvision.Platform.Scheduler;

namespace WinProvision.Platform.Tests;

public sealed class CacheCleanupRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-cleanup-" + Guid.NewGuid().ToString("N"));

    public CacheCleanupRunnerTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Removes_only_old_files_and_empty_folders()
    {
        var sub = Directory.CreateDirectory(Path.Combine(_root, "old")).FullName;
        var oldFile = Path.Combine(sub, "a.exe");
        var newFile = Path.Combine(_root, "b.exe");
        File.WriteAllText(oldFile, "x");
        File.WriteAllText(newFile, "y");
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-10));

        var result = await new CacheCleanupRunner([_root], TimeSpan.FromDays(7)).RunAsync(background: true);

        Assert.True(result.IsSuccess);
        Assert.False(File.Exists(oldFile));
        Assert.False(Directory.Exists(sub));
        Assert.True(File.Exists(newFile));
    }

    [Fact]
    public async Task Missing_directory_is_not_an_error()
    {
        var result = await new CacheCleanupRunner([Path.Combine(_root, "nope")], TimeSpan.FromDays(7)).RunAsync(background: false);

        Assert.True(result.IsSuccess);
    }
}
