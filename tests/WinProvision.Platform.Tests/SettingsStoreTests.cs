using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-settings-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string SettingsFile => Path.Combine(_root, "settings.json");

    [Fact]
    public async Task MissingFileLoadsDefaults()
    {
        var store = new JsonSettingsStore(SettingsFile);

        var loaded = await store.LoadAsync();

        Assert.True(loaded.IsSuccess);
        Assert.Equal(new AppSettings(), loaded.Value);
        Assert.Equal("winget", loaded.Value!.Packages.DefaultSource);
        Assert.Equal(5, loaded.Value.Logs.MaxMegabytes);
    }

    [Fact]
    public async Task SaveThenLoadRoundTripsEveryField()
    {
        var store = new JsonSettingsStore(SettingsFile);
        var settings = Apply(new AppSettings(),
            ("packages.defaultSource", "choco"),
            ("packages.defaultScope", "machine"),
            ("packages.ignored", "Git.Git, Microsoft.PowerToys, git.git"),
            ("autoUpdate.enabled", "on"),
            ("autoUpdate.intervalHours", "6"),
            ("notifications.enabled", "false"),
            ("notifications.level", "errors"),
            ("logs.maxMegabytes", "12"),
            ("logs.backupCount", "3"),
            ("backup.cloudEnabled", "true"),
            ("backup.timestamping", "true"),
            ("backup.maxCount", "10"));

        var saved = await store.SaveAsync(settings);
        var loaded = await store.LoadAsync();

        Assert.True(saved.IsSuccess, saved.Message);
        Assert.True(loaded.IsSuccess, loaded.Message);
        Assert.Equal(settings, loaded.Value);
        string[] expectedIgnored = ["Git.Git", "Microsoft.PowerToys"];
        Assert.Equal(expectedIgnored, loaded.Value!.Packages.IgnoredPackages);
    }

    [Fact]
    public async Task SaveLeavesNoTemporaryFilesBehind()
    {
        var store = new JsonSettingsStore(SettingsFile);

        await store.SaveAsync(new AppSettings());
        await store.SaveAsync(new AppSettings());

        var files = Directory.GetFiles(_root);
        string[] expectedFiles = ["settings.json"];
        Assert.Equal(expectedFiles, files.Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public async Task CorruptJsonIsRejectedWithInvalidArgument()
    {
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(SettingsFile, "{ isto não é json");

        var loaded = await new JsonSettingsStore(SettingsFile).LoadAsync();

        Assert.False(loaded.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, loaded.ErrorCode);
    }

    [Fact]
    public async Task OutOfRangeValueOnDiskIsRejected()
    {
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(SettingsFile, """{ "autoUpdate": { "intervalHours": 9999 } }""");

        var loaded = await new JsonSettingsStore(SettingsFile).LoadAsync();

        Assert.False(loaded.IsSuccess);
        Assert.True(loaded.Message?.Contains("autoUpdate.intervalHours", StringComparison.Ordinal) == true, loaded.Message);
    }

    [Fact]
    public async Task SaveRejectsInvalidSettingsWithoutTouchingTheFile()
    {
        var store = new JsonSettingsStore(SettingsFile);
        await store.SaveAsync(new AppSettings());
        var before = await File.ReadAllBytesAsync(SettingsFile);
        var broken = new AppSettings { Logs = new LogSettings { MaxMegabytes = 0 } };

        var saved = await store.SaveAsync(broken);

        Assert.False(saved.IsSuccess);
        Assert.Equal(before, await File.ReadAllBytesAsync(SettingsFile));
    }

    [Fact]
    public async Task ExportThenImportRestoresSettings()
    {
        var source = new JsonSettingsStore(SettingsFile);
        var settings = Apply(new AppSettings(), ("notifications.level", "errors"), ("autoUpdate.intervalHours", "48"));
        await source.SaveAsync(settings);
        var exported = Path.Combine(_root, "export.json");
        var target = new JsonSettingsStore(Path.Combine(_root, "other", "settings.json"));

        var export = await source.ExportAsync(exported);
        var import = await target.ImportAsync(exported);

        Assert.True(export.IsSuccess, export.Message);
        Assert.True(import.IsSuccess, import.Message);
        Assert.Equal(settings, import.Value);
        Assert.Equal(settings, (await target.LoadAsync()).Value);
    }

    [Fact]
    public async Task ExportImportAndResetCoverCompanionFilesAndNeverEnableCommands()
    {
        var sourceDir = Path.Combine(_root, "origem");
        var targetDir = Path.Combine(_root, "destino");
        Directory.CreateDirectory(sourceDir);
        var source = new JsonSettingsStore(Path.Combine(sourceDir, "settings.json"));
        var target = new JsonSettingsStore(Path.Combine(targetDir, "settings.json"));
        await source.SaveAsync(new AppSettings
        {
            InstallOptions = new InstallOptionsSettings { AllowCustomArguments = true, AllowPrePostCommands = true },
        });
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "managers.json"), "{\"winget\":{}}");
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "secure.dat"), "segredo");
        var bundle = Path.Combine(_root, "pacote.json");

        Assert.True((await source.ExportAsync(bundle)).IsSuccess);
        var imported = await target.ImportAsync(bundle);

        Assert.True(imported.IsSuccess);
        Assert.False(imported.Value!.InstallOptions.AllowCustomArguments);
        Assert.False(imported.Value.InstallOptions.AllowPrePostCommands);
        Assert.True(File.Exists(Path.Combine(targetDir, "managers.json")));
        Assert.DoesNotContain("segredo", await File.ReadAllTextAsync(bundle));

        Assert.True((await target.ResetAsync()).IsSuccess);
        Assert.False(File.Exists(Path.Combine(targetDir, "managers.json")));
    }

    [Fact]
    public async Task ImportOfMissingFileIsInvalidArgument()
    {
        var result = await new JsonSettingsStore(SettingsFile).ImportAsync(Path.Combine(_root, "nope.json"));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task ImportOfInvalidDocumentLeavesCurrentSettingsUntouched()
    {
        var store = new JsonSettingsStore(SettingsFile);
        var current = Apply(new AppSettings(), ("notifications.enabled", "false"));
        await store.SaveAsync(current);
        Directory.CreateDirectory(_root);
        var bogus = Path.Combine(_root, "bogus.json");
        await File.WriteAllTextAsync(bogus, """{ "logs": { "backupCount": 99 } }""");

        var result = await store.ImportAsync(bogus);

        Assert.False(result.IsSuccess);
        Assert.Equal(current, (await store.LoadAsync()).Value);
    }

    [Fact]
    public void CatalogRejectsUnknownKeysAndOutOfRangeValues()
    {
        Assert.False(SettingCatalog.TryFind("nao.existe", out _));
        Assert.True(SettingCatalog.TryFind("AUTOUPDATE.INTERVALHOURS", out var definition));

        Assert.False(SettingCatalog.Apply(new AppSettings(), definition, "0").IsSuccess);
        Assert.False(SettingCatalog.Apply(new AppSettings(), definition, "721").IsSuccess);
        Assert.False(SettingCatalog.Apply(new AppSettings(), definition, "dez").IsSuccess);
        Assert.True(SettingCatalog.Apply(new AppSettings(), definition, "720").IsSuccess);
    }

    [Fact]
    public void CatalogRejectsBadChoicesAndBooleans()
    {
        var settings = new AppSettings();

        Assert.False(TryApply(settings, "packages.defaultSource", "scoop").IsSuccess);
        Assert.False(TryApply(settings, "notifications.enabled", "talvez").IsSuccess);
        Assert.False(TryApply(settings, "packages.ignored", "pacote com espaço").IsSuccess);
    }

    [Fact]
    public void ValidateAcceptsDefaultsAndRejectsFutureSchema()
    {
        Assert.True(SettingCatalog.Validate(new AppSettings()).IsSuccess);
        Assert.False(SettingCatalog.Validate(new AppSettings { SchemaVersion = 99 }).IsSuccess);
    }

    [Fact]
    public void ReleaseApiUrlAndBackupKeysAcceptValidValuesAndClearOnEmpty()
    {
        var settings = Apply(new AppSettings(),
            ("update.releaseApiUrl", "https://api.github.com/repos/owner/repo/releases/latest"),
            ("backup.fileName", "meus pacotes"));

        Assert.Equal("https://api.github.com/repos/owner/repo/releases/latest", settings.AutoUpdate.ReleaseApiUrl);
        Assert.Equal("meus pacotes", settings.CloudBackup.LocalFileName);

        var cleared = Apply(settings, ("update.releaseApiUrl", ""), ("backup.fileName", "  "));
        Assert.Null(cleared.AutoUpdate.ReleaseApiUrl);
        Assert.Null(cleared.CloudBackup.LocalFileName);
    }

    [Fact]
    public void ReleaseApiUrlMustBeAbsoluteHttpsAndClientIdMustBeAlphanumeric()
    {
        var settings = new AppSettings();

        Assert.False(TryApply(settings, "update.releaseApiUrl", "http://api.github.com/releases/latest").IsSuccess);
        Assert.False(TryApply(settings, "update.releaseApiUrl", "/relativo/latest").IsSuccess);
        Assert.False(TryApply(settings, "backup.fileName", "a/b").IsSuccess);
        Assert.False(TryApply(settings, "backup.directory", "relativa").IsSuccess);
    }

    [Fact]
    public async Task NewSettingsSurviveSaveAndLoad()
    {
        var store = new JsonSettingsStore(SettingsFile);
        var settings = Apply(new AppSettings(),
            ("update.releaseApiUrl", "https://example.invalid/latest"),
            ("backup.fileName", "xyz"));

        Assert.True((await store.SaveAsync(settings)).IsSuccess);
        var loaded = await store.LoadAsync();

        Assert.True(loaded.IsSuccess);
        Assert.Equal("https://example.invalid/latest", loaded.Value!.AutoUpdate.ReleaseApiUrl);
        Assert.Equal("xyz", loaded.Value.CloudBackup.LocalFileName);
    }

    private static AppSettings Apply(AppSettings start, params (string Key, string Value)[] changes)
    {
        var current = start;
        foreach (var (key, value) in changes)
        {
            Assert.True(SettingCatalog.TryFind(key, out var definition), $"chave ausente: {key}");
            var applied = SettingCatalog.Apply(current, definition, value);
            Assert.True(applied.IsSuccess, applied.Message);
            current = applied.Value!;
        }

        return current;
    }

    private static OperationResult<AppSettings> TryApply(AppSettings start, string key, string value)
    {
        Assert.True(SettingCatalog.TryFind(key, out var definition), $"chave ausente: {key}");
        return SettingCatalog.Apply(start, definition, value);
    }
}
