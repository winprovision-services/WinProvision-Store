using WinProvision.Contracts.Settings;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class ManagerSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-managers-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static AppSettings WithPath(bool allowed)
    {
        var settings = new AppSettings();
        settings.Managers.AllowCustomPaths = allowed;
        settings.Managers.Paths["winget"] = @"C:\Custom\winget.exe";
        return settings;
    }

    [Fact]
    public async Task DefaultsAreOffAndEmpty()
    {
        var loaded = (await new JsonSettingsStore(Path.Combine(_root, "settings.json")).LoadAsync()).Value!;

        Assert.False(loaded.Managers.AllowCustomPaths);
        Assert.Empty(loaded.Managers.Paths);
    }

    [Fact]
    public async Task SavedPathsRoundTrip()
    {
        var store = new JsonSettingsStore(Path.Combine(_root, "settings.json"));

        await store.SaveAsync(WithPath(allowed: true));
        var loaded = (await store.LoadAsync()).Value!;

        Assert.True(loaded.Managers.AllowCustomPaths);
        Assert.Equal(@"C:\Custom\winget.exe", loaded.Managers.Paths["WINGET"]);
    }

    [Fact]
    public async Task ImportDoesNotEnableCustomPathsOnItsOwn()
    {
        var source = new JsonSettingsStore(Path.Combine(_root, "a", "settings.json"));
        var target = new JsonSettingsStore(Path.Combine(_root, "b", "settings.json"));
        await source.SaveAsync(WithPath(allowed: true));
        var bundle = Path.Combine(_root, "pacote.json");
        Assert.True((await source.ExportAsync(bundle)).IsSuccess);

        var imported = await target.ImportAsync(bundle);

        Assert.True(imported.IsSuccess);
        Assert.False(imported.Value!.Managers.AllowCustomPaths);
        Assert.Empty(imported.Value.Managers.Paths);
    }

    [Fact]
    public async Task ImportKeepsPathsWhenAlreadyAllowedLocally()
    {
        var source = new JsonSettingsStore(Path.Combine(_root, "a", "settings.json"));
        var target = new JsonSettingsStore(Path.Combine(_root, "b", "settings.json"));
        await source.SaveAsync(WithPath(allowed: true));
        await target.SaveAsync(new AppSettings { Managers = new ManagerSettings { AllowCustomPaths = true } });
        var bundle = Path.Combine(_root, "pacote.json");
        Assert.True((await source.ExportAsync(bundle)).IsSuccess);

        var imported = await target.ImportAsync(bundle);

        Assert.True(imported.Value!.Managers.AllowCustomPaths);
        Assert.Equal(@"C:\Custom\winget.exe", imported.Value.Managers.Paths["winget"]);
    }
}

public sealed class InstallOptionsImportGateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-importgate-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task SettingsImportNeverEnablesImportingArgumentsOrCommands()
    {
        var source = new JsonSettingsStore(Path.Combine(_root, "a", "settings.json"));
        var target = new JsonSettingsStore(Path.Combine(_root, "b", "settings.json"));
        await source.SaveAsync(new AppSettings
        {
            InstallOptions = new InstallOptionsSettings
            {
                AllowCustomArguments = true, AllowPrePostCommands = true, AllowImportingArguments = true, AllowImportingCommands = true, ForceKillProcesses = true,
            },
        });
        var bundle = Path.Combine(_root, "pacote.json");
        Assert.True((await source.ExportAsync(bundle)).IsSuccess);

        var imported = await target.ImportAsync(bundle);

        Assert.False(imported.Value!.InstallOptions.AllowImportingArguments);
        Assert.False(imported.Value.InstallOptions.AllowImportingCommands);
        Assert.False(imported.Value.InstallOptions.ForceKillProcesses);
    }
}
