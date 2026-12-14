using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Interop.WinRt;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetDirectBootstrapTests
{
    private const string ArchiveUrl = "https://example.test/dependencies.zip";
    private const string BundleUrl = "https://example.test/Microsoft.DesktopAppInstaller.msixbundle";
    private const string Architecture = "x64";

    private static readonly byte[] VcLibsBytes = Encoding.UTF8.GetBytes("vclibs-payload");
    private static readonly byte[] UwpBytes = Encoding.UTF8.GetBytes("uwp-payload");
    private static readonly byte[] BundleBytes = Encoding.UTF8.GetBytes("app-installer-bundle");

    private const string VcLibsEntry = "x64/Microsoft.VCLibs.140.00_14.0.33519.0_x64.appx";
    private const string UwpEntry = "x64/Microsoft.VCLibs.140.00.UWPDesktop_14.0.33728.0_x64.appx";

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static byte[] Zip(params (string Entry, byte[] Bytes)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (entry, bytes) in entries)
            {
                using var target = archive.CreateEntry(entry).Open();
                target.Write(bytes);
            }
        }
        return stream.ToArray();
    }

    /// <summary>Pins built from fake bytes, so every hash check runs for real without touching the official pins.</summary>
    private static WinGetReleasePins FakePins(byte[] archive, string? archiveSha = null, string? vcLibsSha = null) =>
        new(
            ReleaseTag: "v-test",
            DependenciesArchive: new Uri(ArchiveUrl),
            DependenciesArchiveSha256: archiveSha ?? Sha(archive),
            AppInstallerBundle: new Uri(BundleUrl),
            AppInstallerBundleSha256: Sha(BundleBytes),
            DependenciesByArchitecture: new Dictionary<string, IReadOnlyList<PinnedDependency>>
            {
                [Architecture] =
                [
                    new PinnedDependency(VcLibsEntry, vcLibsSha ?? Sha(VcLibsBytes)),
                    new PinnedDependency(UwpEntry, Sha(UwpBytes)),
                ],
            });

    private static byte[] DefaultArchive() => Zip((VcLibsEntry, VcLibsBytes), (UwpEntry, UwpBytes));

    [Fact]
    public void OfficialPinsAreWellFormedAndInstallOrderIsDependenciesFirst()
    {
        var pins = WinGetReleasePins.Official;

        Assert.StartsWith("v", pins.ReleaseTag, StringComparison.Ordinal);
        Assert.StartsWith("https://github.com/microsoft/winget-cli/releases/download/" + pins.ReleaseTag + "/", pins.AppInstallerBundle.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("https://github.com/microsoft/winget-cli/releases/download/" + pins.ReleaseTag + "/", pins.DependenciesArchive.ToString(), StringComparison.Ordinal);
        Assert.True(FileHashing.IsSha256Hex(pins.DependenciesArchiveSha256));
        Assert.True(FileHashing.IsSha256Hex(pins.AppInstallerBundleSha256));

        foreach (var architecture in new[] { "x64", "arm64" })
        {
            var dependencies = pins.DependenciesByArchitecture[architecture];
            Assert.Equal(3, dependencies.Count);
            Assert.All(dependencies, dependency =>
            {
                Assert.StartsWith(architecture + "/", dependency.ArchiveEntry, StringComparison.Ordinal);
                Assert.True(FileHashing.IsSha256Hex(dependency.Sha256));
            });
            Assert.Contains("VCLibs.140.00_", dependencies[0].ArchiveEntry, StringComparison.Ordinal);
            Assert.Contains("UWPDesktop", dependencies[1].ArchiveEntry, StringComparison.Ordinal);
            Assert.Contains("WindowsAppRuntime", dependencies[2].ArchiveEntry, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task DirectInstallRegistersDependenciesInOrderThenTheBundleWithThem()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive), archive);

        var result = await fixture.Direct.InstallAsync();

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(3, fixture.Registrar.Calls.Count);
        Assert.EndsWith("Microsoft.VCLibs.140.00_14.0.33519.0_x64.appx", fixture.Registrar.Calls[0].Path, StringComparison.Ordinal);
        Assert.EndsWith("Microsoft.VCLibs.140.00.UWPDesktop_14.0.33728.0_x64.appx", fixture.Registrar.Calls[1].Path, StringComparison.Ordinal);
        Assert.EndsWith("Microsoft.DesktopAppInstaller.msixbundle", fixture.Registrar.Calls[2].Path, StringComparison.Ordinal);
        Assert.Empty(fixture.Registrar.Calls[0].Dependencies);
        Assert.Equal(
            new[] { fixture.Registrar.Calls[0].Path, fixture.Registrar.Calls[1].Path },
            fixture.Registrar.Calls[2].Dependencies);
    }

    [Fact]
    public async Task ArchiveHashMismatchStopsBeforeAnyRegistration()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive, archiveSha: Sha(Encoding.UTF8.GetBytes("other"))), archive);

        var result = await fixture.Direct.InstallAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.HashMismatch, result.ErrorCode);
        Assert.Empty(fixture.Registrar.Calls);
    }

    [Fact]
    public async Task DependencyEntryHashMismatchStopsBeforeAnyRegistration()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive, vcLibsSha: Sha(Encoding.UTF8.GetBytes("tampered"))), archive);

        var result = await fixture.Direct.InstallAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.HashMismatch, result.ErrorCode);
        Assert.Contains("VCLibs", result.Message, StringComparison.Ordinal);
        Assert.Empty(fixture.Registrar.Calls);
    }

    [Fact]
    public async Task MissingArchiveEntryFailsWithoutRegistration()
    {
        var archive = Zip((VcLibsEntry, VcLibsBytes));
        using var fixture = new Fixture(FakePins(archive), archive);

        var result = await fixture.Direct.InstallAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Contains(UwpEntry, result.Message, StringComparison.Ordinal);
        Assert.Empty(fixture.Registrar.Calls);
    }

    [Fact]
    public async Task UnsupportedArchitectureFailsWithoutDownloading()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive), archive, architecture: "x86");

        var result = await fixture.Direct.InstallAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ProviderUnavailable, result.ErrorCode);
        Assert.Empty(fixture.Downloads.Requests);
        Assert.Empty(fixture.Registrar.Calls);
    }

    [Fact]
    public async Task RegistrationFailureReportsThePackageAndStops()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive), archive, failRegistrationFor: "Microsoft.DesktopAppInstaller.msixbundle");

        var result = await fixture.Direct.InstallAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("Microsoft.DesktopAppInstaller.msixbundle", result.Message, StringComparison.Ordinal);
        Assert.Equal(3, fixture.Registrar.Calls.Count);
    }

    [Fact]
    public async Task WorkDirectoryIsRemovedAfterInstall()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive), archive);

        await fixture.Direct.InstallAsync();

        Assert.False(Directory.Exists(fixture.Files.WorkDirectory("v-test")));
    }

    [Fact]
    public async Task EnsureReadyUsesDirectPathAndSkipsPowerShellWhenWinGetBecomesUsable()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive), archive);
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, string.Empty, string.Empty, TimedOut: false));
        fixture.Registrar.OnRegistered = (path, _) =>
        {
            if (path.EndsWith("Microsoft.DesktopAppInstaller.msixbundle", StringComparison.Ordinal))
                fixture.Files.ExistingFiles.Add(fixture.Files.WinGetAlias);
        };
        var bootstrap = BuildBootstrap(fixture, runner, PrivilegeLevel.StandardUser);

        var result = await bootstrap.EnsureReadyAsync();

        Assert.True(result.IsSuccess, result.Message);
        Assert.Contains("WinRT direto", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Calls, call => call.FileName.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task EnsureReadyFallsBackToPowerShellWhenDirectPathFails()
    {
        var archive = DefaultArchive();
        using var fixture = new Fixture(FakePins(archive, archiveSha: Sha(Encoding.UTF8.GetBytes("other"))), archive);
        var runner = new FakeProcessRunner(_ => new ProcessRunResult(0, string.Empty, string.Empty, TimedOut: false));
        var bootstrap = BuildBootstrap(fixture, runner, PrivilegeLevel.StandardUser);

        var result = await bootstrap.EnsureReadyAsync();

        Assert.False(result.IsSuccess);
        Assert.Empty(fixture.Registrar.Calls);
        Assert.Contains(runner.Calls, call => call.FileName.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase));
    }

    private static WinGetBootstrap BuildBootstrap(Fixture fixture, FakeProcessRunner runner, PrivilegeLevel privilege)
    {
        var client = new WinGetClient(runner, new FakeToolLocator(), fixture.Files);
        return new WinGetBootstrap(
            client,
            fixture.Files,
            new FakeExecutionEnvironment(privilege),
            fixture.Direct);
    }

    private sealed class Fixture : IDisposable
    {
        public Fixture(WinGetReleasePins pins, byte[] archive, string architecture = Architecture, string? failRegistrationFor = null)
        {
            Files = new TempFiles();
            Downloads = new FakeDownloads(new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [ArchiveUrl] = archive,
                [BundleUrl] = BundleBytes,
            });
            Registrar = new FakeRegistrar(failRegistrationFor);
            Direct = new WinGetDirectBootstrap(Downloads, Registrar, Files, pins, architecture);
        }

        public TempFiles Files { get; }
        public FakeDownloads Downloads { get; }
        public FakeRegistrar Registrar { get; }
        public WinGetDirectBootstrap Direct { get; }

        public void Dispose() => Files.Dispose();
    }

    /// <summary>Real temporary folder for the downloads and extraction; the alias presence is set-based.</summary>
    private sealed class TempFiles : IWinGetFileProbe, IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "WinProvision.Tests", Guid.NewGuid().ToString("N"));

        public TempFiles()
        {
            Directory.CreateDirectory(_root);
        }

        public string WindowsAppsDirectory => Path.Combine(_root, "WindowsApps");

        public string TempDirectory => Path.Combine(_root, "Temp");

        public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string WinGetAlias => Path.Combine(WindowsAppsDirectory, WinGetClient.WinGetExecutableName);

        public string WorkDirectory(string tag) => Path.Combine(TempDirectory, "WinProvision", "winget-" + tag);

        public bool FileExists(string path) => ExistingFiles.Contains(path);

        public void DeleteDirectoryIfExists(string path)
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>Behaves like the real downloader: writes the payload only when its SHA-256 matches the request.</summary>
    private sealed class FakeDownloads(Dictionary<string, byte[]> payloads) : IDownloadService
    {
        public List<DownloadRequest> Requests { get; } = [];

        public Task<OperationResult> DownloadAsync(
            DownloadRequest request,
            IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            if (!payloads.TryGetValue(request.Source.ToString(), out var bytes))
                return Task.FromResult(OperationResult.Fail(OperationErrorCode.ProviderUnavailable, "payload ausente"));

            if (!string.Equals(Sha(bytes), request.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                return Task.FromResult(OperationResult.Fail(OperationErrorCode.HashMismatch, "SHA-256 divergente"));

            Directory.CreateDirectory(Path.GetDirectoryName(request.DestinationPath)!);
            File.WriteAllBytes(request.DestinationPath, bytes);
            return Task.FromResult(OperationResult.Ok());
        }
    }

    private sealed record RegistrationCall(string Path, IReadOnlyList<string> Dependencies);

    private sealed class FakeRegistrar(string? failRegistrationFor) : IWinGetPackageRegistrar
    {
        public List<RegistrationCall> Calls { get; } = [];

        public Action<string, IReadOnlyList<string>>? OnRegistered { get; set; }

        public Task<OperationResult> RegisterAsync(
            string packagePath,
            IReadOnlyList<string> dependencyPaths,
            CancellationToken cancellationToken = default)
        {
            Calls.Add(new RegistrationCall(packagePath, dependencyPaths.ToArray()));
            if (failRegistrationFor is not null && packagePath.EndsWith(failRegistrationFor, StringComparison.Ordinal))
                return Task.FromResult(OperationResult.Fail(OperationErrorCode.ProviderUnavailable, $"Falha ao registrar '{failRegistrationFor}'."));

            OnRegistered?.Invoke(packagePath, dependencyPaths);
            return Task.FromResult(OperationResult.Ok());
        }
    }
}
