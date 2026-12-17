using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Tools;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class ManagerPathResolverTests
{
    private const string Custom = @"C:\Custom\winget.exe";

    private sealed class Store(AppSettings? value) : ISettingsStore
    {
        public Task<OperationResult<AppSettings>> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(value is null
                ? OperationResults.Fail<AppSettings>(OperationErrorCode.Unknown, "ilegível")
                : OperationResults.Ok(value));

        public Task<OperationResult> SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult> ExportAsync(string destinationPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OperationResult<AppSettings>> ImportAsync(string sourcePath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static AppSettings With(bool allowed, string? path = Custom)
    {
        var settings = new AppSettings();
        settings.Managers.AllowCustomPaths = allowed;
        if (path is not null)
            settings.Managers.Paths["winget"] = path;
        return settings;
    }

    private static SettingsManagerPathResolver Resolver(AppSettings? settings, bool exists = true) =>
        new(new Store(settings), _ => exists);

    [Fact]
    public async Task PermissionOffIgnoresSavedPath() =>
        Assert.Null(await Resolver(With(allowed: false)).GetCustomPathAsync("winget"));

    [Fact]
    public async Task PermissionOnReturnsSavedPath() =>
        Assert.Equal(Custom, await Resolver(With(allowed: true)).GetCustomPathAsync("WINGET"));

    [Fact]
    public async Task MissingFileFallsBackToDefault() =>
        Assert.Null(await Resolver(With(allowed: true), exists: false).GetCustomPathAsync("winget"));

    [Fact]
    public async Task RelativePathIsRejected() =>
        Assert.Null(await Resolver(With(allowed: true, "winget.exe")).GetCustomPathAsync("winget"));

    [Fact]
    public async Task UnreadableSettingsMeanNoCustomPath() =>
        Assert.Null(await Resolver(null).GetCustomPathAsync("winget"));

    [Fact]
    public async Task ManagerWithoutPathReturnsNull() =>
        Assert.Null(await Resolver(With(allowed: true)).GetCustomPathAsync("choco"));

    [Fact]
    public void SyncVersionMatchesAsync() =>
        Assert.Equal(Custom, Resolver(With(allowed: true)).GetCustomPath("winget"));
}
