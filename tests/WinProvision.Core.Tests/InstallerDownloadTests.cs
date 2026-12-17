using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Download;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class InstallerDownloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-installer-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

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

    [Fact]
    public void PublisherSchemeKeepsManagerName() =>
        Assert.Equal("Git_2.1_x64.exe", InstallerFileNaming.Build("Git_2.1_x64.exe", "Git", "Git.Git", "2.1", "exe", InstallerNameScheme.PublisherName));

    [Theory]
    [InlineData(InstallerNameScheme.NameAndVersion, "Git for Windows_2.45.1.exe")]
    [InlineData(InstallerNameScheme.IdAndVersion, "Git.Git_2.45.1.exe")]
    [InlineData(InstallerNameScheme.PublisherNameAndVersion, "Git_Setup_2.45.1.exe")]
    public void VersionedSchemesBuildExpectedName(InstallerNameScheme scheme, string expected) =>
        Assert.Equal(expected, InstallerFileNaming.Build("Git_Setup.exe", "Git for Windows", "Git.Git", "2.45.1", "exe", scheme));

    [Fact]
    public void InvalidCharactersAndMissingExtensionAreHandled()
    {
        var name = InstallerFileNaming.Build("setup", "A:B/C", "x", "1.0", "msi", InstallerNameScheme.NameAndVersion);
        Assert.Equal("A_B_C_1.0.msi", name);
    }

    [Fact]
    public void VersionAlreadyInStemIsNotRepeated() =>
        Assert.Equal("App 2.0.exe", InstallerFileNaming.Build("x.exe", "App 2.0", "id", "2.0", "exe", InstallerNameScheme.NameAndVersion));

    [Fact]
    public void FallsBackWhenEverythingIsEmpty() =>
        Assert.Equal("installer.exe", InstallerFileNaming.Build("", "", "", "", "exe", InstallerNameScheme.NameAndVersion));

    [Theory]
    [InlineData("name_version", InstallerNameScheme.NameAndVersion)]
    [InlineData(" ID_VERSION ", InstallerNameScheme.IdAndVersion)]
    [InlineData("outro", null)]
    public void ParseScheme(string value, InstallerNameScheme? expected) =>
        Assert.Equal(expected, InstallerFileNaming.ParseScheme(value));

    [Fact]
    public async Task PolicyReturnsExistingCustomDirectoryAndCreatesMissingOne()
    {
        var settings = new AppSettings { InstallerDownloadDirectory = Path.Combine(_root, "novo") };
        var directory = await new SettingsInstallerDownloadPolicy(new Store(settings)).GetDirectoryAsync();
        Assert.Equal(settings.InstallerDownloadDirectory, directory);
        Assert.True(Directory.Exists(directory));
    }

    [Fact]
    public async Task PolicyIgnoresEmptyRelativeOrUnreadableSettings()
    {
        Assert.Null(await new SettingsInstallerDownloadPolicy(new Store(new AppSettings())).GetDirectoryAsync());
        Assert.Null(await new SettingsInstallerDownloadPolicy(new Store(new AppSettings { InstallerDownloadDirectory = "relativa" })).GetDirectoryAsync());
        var unreadable = new SettingsInstallerDownloadPolicy(new Store(null));
        Assert.Null(await unreadable.GetDirectoryAsync());
        Assert.Equal(InstallerNameScheme.PublisherName, await unreadable.GetSchemeAsync());
    }

    [Fact]
    public async Task PolicyReadsSchemeAndFallsBackOnUnknownValue()
    {
        Assert.Equal(InstallerNameScheme.IdAndVersion,
            await new SettingsInstallerDownloadPolicy(new Store(new AppSettings { InstallerFileNameScheme = "id_version" })).GetSchemeAsync());
        Assert.Equal(InstallerNameScheme.PublisherName,
            await new SettingsInstallerDownloadPolicy(new Store(new AppSettings { InstallerFileNameScheme = "???" })).GetSchemeAsync());
    }
}
