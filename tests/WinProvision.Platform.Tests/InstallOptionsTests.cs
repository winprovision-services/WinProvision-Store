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

    /// <summary>Inicia uma cópia sem janela do ping com nome único, que não atende ao pedido educado de fechar.</summary>
    private System.Diagnostics.Process StartStubbornProcess(out string name)
    {
        Directory.CreateDirectory(_root);
        name = "wpkill" + Guid.NewGuid().ToString("N")[..8];
        var exe = Path.Combine(_root, name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 120 127.0.0.1")
        { CreateNoWindow = true, UseShellExecute = false })!;
    }

    [Fact]
    public async Task StubbornProcessBlocksOperationUnlessForceKillIsAllowed()
    {
        using var process = StartStubbornProcess(out var name);
        try
        {
            var options = new InstallOptions { KillBeforeOperation = name };

            var blocked = await Pipeline(new InstallOptionsSettings { ForceKillProcesses = false })
                .RunBeforeAsync(options, PackageOperationKind.Install, null, default);
            Assert.False(blocked.IsSuccess);
            Assert.Contains(name, blocked.Message);
            Assert.False(process.HasExited);

            var allowed = await Pipeline(new InstallOptionsSettings { ForceKillProcesses = true })
                .RunBeforeAsync(options, PackageOperationKind.Install, null, default);
            Assert.True(allowed.IsSuccess);
            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task MissingProcessIsNotAFailure() =>
        Assert.True((await Pipeline(new InstallOptionsSettings())
            .RunBeforeAsync(new InstallOptions { KillBeforeOperation = "wpnaoexiste" + Guid.NewGuid().ToString("N")[..6] },
                PackageOperationKind.Install, null, default)).IsSuccess);

    [Fact]
    public void FollowingDefaultsKeepsOnlyThePackageUpdateChoices()
    {
        var store = Store();
        store.Save("winget", "a", new InstallOptions { FollowDefaults = true, Force = true, SkipMajorUpdates = true });

        var loaded = Store().Load("winget", "a");
        Assert.False(loaded.Force);
        Assert.True(loaded.SkipMajorUpdates);
        Assert.True(store.LoadOwn("winget", "a")!.Force);

        store.Save("winget", "a", new InstallOptions { FollowDefaults = true });
        Assert.Null(store.LoadOwn("winget", "a"));

        store.Save("winget", "a", new InstallOptions { FollowDefaults = false });
        Assert.NotNull(store.LoadOwn("winget", "a"));
    }

    [Theory]
    [InlineData("1.2.3", "2.0.0", false, true, true)]
    [InlineData("1.2.3", "1.3.0", true, false, true)]
    [InlineData("1.2.3", "1.3.0", false, true, false)]
    [InlineData("1.2.3", "2.0.0", true, false, false)]
    [InlineData("1.0", "1.0.0", true, true, false)]
    [InlineData("Unknown", "2.0", true, true, false)]
    public void SkipsOnlyTheChosenKindOfUpdate(string installed, string available, bool minor, bool major, bool skipped) =>
        Assert.Equal(skipped, new InstallOptions { SkipMinorUpdates = minor, SkipMajorUpdates = major }.SkipsUpdate(installed, available));

    [Fact]
    public void LocationExpandsPlaceholdersWithoutEscapingTheFolder() =>
        Assert.Equal(@"C:\Apps\a.b\My App", InstallOptionsPipeline.ExpandLocation("C:/Apps/%PACKAGE%/%NAME%", @"a\.b", @"My\ App"));

    private sealed class FakeRunner(int exitCode) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProcessRunResult(exitCode, "", "", false));
    }
}
