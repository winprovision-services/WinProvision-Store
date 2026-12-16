// Testes das opções de instalação: herança, política de segurança, resolução do pedido e comandos pré-operação.
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Core.Process;
using WinProvision.Platform.InstallOptions;
using Xunit;

namespace WinProvision.Platform.Tests;

using InstallOptions = WinProvision.Contracts.Packages.InstallOptions;

public sealed class InstallOptionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-options-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private JsonInstallOptionsStore Store() =>
        new(() => Path.Combine(_root, "options.json"), () => Path.Combine(_root, "managers.json"));

    private InstallOptionsPipeline Pipeline(InstallOptionsSettings policy, int exitCode = 0) =>
        new(Store(), new FakeRunner(exitCode), _ => Task.FromResult(policy));

    [Fact]
    public void PackageInheritsManagerDefaultsUntilItHasItsOwn()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "managers.json"), """{"winget":{"InstallDefaults":{"Force":true}}}""");
        var store = Store();

        Assert.True(store.Load("winget", "a").Force);
        Assert.True(store.Load("winget", "a").AbortOnPreInstallFail);

        store.Save("winget", "a", new InstallOptions("2.0") { Architecture = "x64" });
        Assert.Equal("x64", Store().Load("winget", "a").Architecture);
        Assert.False(Store().Load("winget", "a").Force);

        store.Save("winget", "a", new InstallOptions(Force: true));
        Assert.DoesNotContain("winget|a", File.ReadAllText(Path.Combine(_root, "options.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResolveDropsWhatPolicyForbidsAndKeepsExplicitRequestValues()
    {
        var options = new InstallOptions("1.0") { InstallParameters = "--foo & calc", PreInstallCommand = "calc" };
        var request = new InstallRequest(new PackageIdentity("winget", "a"), "3.0") { Options = options };

        var denied = await Pipeline(new InstallOptionsSettings())
            .ResolveAsync(request, PackageOperationKind.Install, "A", default);
        Assert.Empty(denied.ExtraArguments);
        Assert.Null(denied.Options!.PreInstallCommand);
        Assert.Equal("3.0", denied.Version);

        var allowed = await Pipeline(new InstallOptionsSettings { AllowCustomArguments = true, AllowPrePostCommands = true })
            .ResolveAsync(request, PackageOperationKind.Install, "A", default);
        Assert.Equal(["--foo", "calc"], allowed.ExtraArguments);
        Assert.Equal("calc", allowed.Options!.PreInstallCommand);
    }

    [Fact]
    public async Task SavedVersionDoesNotPinUpdates()
    {
        Store().Save("winget", "a", new InstallOptions("1.0"));

        var resolved = await Pipeline(new InstallOptionsSettings())
            .ResolveAsync(new InstallRequest(new PackageIdentity("winget", "a")), PackageOperationKind.Update, "A", default);

        Assert.Null(resolved.Version);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task FailedPreCommandCancelsOnlyWhenAsked(bool abort, bool proceeds)
    {
        var options = new InstallOptions { PreInstallCommand = "exit 1", AbortOnPreInstallFail = abort };

        var result = await Pipeline(new InstallOptionsSettings(), exitCode: 1)
            .RunBeforeAsync(options, PackageOperationKind.Install, null, default);

        Assert.Equal(proceeds, result.IsSuccess);
    }

    [Fact]
    public void LocationExpandsPlaceholdersWithoutEscapingTheFolder() =>
        Assert.Equal(@"C:\Apps\a.b\My App", InstallOptionsPipeline.ExpandLocation("C:/Apps/%PACKAGE%/%NAME%", @"a\.b", @"My\ App"));

    private sealed class FakeRunner(int exitCode) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProcessRunResult(exitCode, "", "", false));
    }
}
