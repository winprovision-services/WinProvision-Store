using System.Net;
using System.Text;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Core.Process;
using WinProvision.Engine.Base.Bundles;
using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell.Bootstrap;
using WinProvision.Providers.PowerShell.Installer;
using WinProvision.Providers.PowerShell.Interop;
using WinProvision.Providers.PowerShell7.Bootstrap;
using WinProvision.Providers.PowerShell7.Installer;
using WinProvision.Providers.PowerShell7.Interop;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class PowerShellTests
{
    private sealed class NoProcess : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Nenhum processo deveria ser iniciado.");
    }

    private sealed class NoElevation : IElevationService
    {
        public Task<WinProvision.Contracts.Operations.OperationResult<ElevatedCommand>> PrepareAsync(
            string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Nenhuma elevação deveria ser pedida.");
    }

    private sealed class Pages(params string[] bodies) : HttpMessageHandler
    {
        private int _next;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(bodies[_next++], Encoding.UTF8) });
    }

    private static readonly PackageIdentity Module = new("winps", "Pester", "PSGallery");

    private static string Feed(string id, string version, string? next = null) => $"""
        <feed xmlns="http://www.w3.org/2005/Atom" xmlns:d="http://schemas.microsoft.com/ado/2007/08/dataservices"
              xmlns:m="http://schemas.microsoft.com/ado/2007/08/dataservices/metadata">
          <title type="text">Search</title>
          <entry>
            <title type="text">{id}</title>
            <content />
            <m:properties><d:Version>{version}</d:Version><d:Description>Desc de {id}</d:Description></m:properties>
          </entry>
          {(next is null ? "" : $"<link rel=\"next\" href=\"{next}\" />")}
        </feed>
        """;

    [Fact]
    public async Task GallerySearchReadsEntriesAcrossPages()
    {
        var client = new NuGetLiteClient(new HttpClient(new Pages(
            Feed("Pester", "5.7.1", "https://example.test/next"), Feed("PSReadLine", "2.4.0"))));

        var found = await client.SearchV2Async(PowerShellGalleryCatalog.Gallery, "p", 10);

        Assert.Equal(["Pester 5.7.1", "PSReadLine 2.4.0"], found.Value!.Select(entry => $"{entry.Id} {entry.Version}"));
        Assert.Equal("Desc de Pester", found.Value![0].Field("Description"));
    }

    [Fact]
    public void ListingKeepsTheHighestVersionAndDerivesTheScope()
    {
        var output = "Pester\t3.4.0\tPSGallery\tC:\\Program Files\\WindowsPowerShell\\Modules\\Pester\\3.4.0\r\n"
            + "Pester\t5.7.1\tPSGallery\tC:\\Users\\a\\Documents\\WindowsPowerShell\\Modules\\Pester\\5.7.1\r\nruido\r\n";

        var package = Assert.Single(PowerShellModuleInventory.Parse("winps", output, "C:\\Program Files"));

        Assert.Equal(("5.7.1", PackageScope.User), (package.InstalledVersion, package.Scope));
    }

    [Theory]
    [InlineData("Pester; Remove-Item C:\\", null, null)]
    [InlineData("Pester", "1.0'; calc", null)]
    [InlineData("Pester", null, "-Verbose; calc")]
    [InlineData("Pester", null, "$(calc)")]
    public void InstallerRefusesValuesThatWouldRunAsCode(string id, string? version, string? custom)
    {
        var installer = new WindowsPowerShellInstaller(new WindowsPowerShellHost(new NoProcess()), new NoElevation());

        var plan = installer.Plan(PowerShellModuleAction.Install, Module with { PackageId = id }, PackageScope.User, version, custom);

        Assert.False(plan.IsSuccess);
    }

    [Fact]
    public void EachEditionUsesItsOwnCmdlets()
    {
        var windows = new WindowsPowerShellInstaller(new WindowsPowerShellHost(new NoProcess()), new NoElevation());
        var core = new PowerShell7Installer(new PowerShell7Host(new NoProcess()), new NoElevation());

        var install = windows.Plan(PowerShellModuleAction.Install, Module, PackageScope.User, "5.7.1", "-AllowClobber").Value;
        var update = windows.Plan(PowerShellModuleAction.Upgrade, Module, PackageScope.User).Value;
        var modern = core.Plan(PowerShellModuleAction.Install, Module, PackageScope.Machine).Value;

        Assert.Equal("Install-Module -Name 'Pester' -Force -Confirm:$false -Repository 'PSGallery' -Scope 'CurrentUser' -RequiredVersion '5.7.1' -AllowClobber",
            PowerShellModuleInstaller.BuildScript(install.Cmdlet, install.Arguments));
        Assert.DoesNotContain("-Scope", update.Arguments);
        Assert.Equal("Install-PSResource", modern.Cmdlet);
        Assert.Contains("PSGallery", modern.Arguments);
        Assert.Contains("AllUsers", modern.Arguments);
    }

    private sealed class StandardUser : IExecutionEnvironment
    {
        public ExecutionContextInfo GetCurrent(ExecutionPhase? phase = null) =>
            new(ExecutionPhase.Interactive, PrivilegeLevel.StandardUser, true, "x64");
    }

    [Fact]
    public async Task BootstrapIsNotReadyWithoutTheNuGetProvider()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var pin in WindowsPowerShellBootstrap.Pins)
            {
                Directory.CreateDirectory(Path.Combine(root, pin.Name));
                File.WriteAllText(Path.Combine(root, pin.Name, pin.Name + ".psd1"), "@{}");
            }

            var bootstrap = new WindowsPowerShellBootstrap(new WindowsPowerShellHost(new NoProcess()), new StandardUser(),
                new HttpClient(), () => [root], () => [root]);
            Assert.Equal("NuGetProviderMissing", (await bootstrap.CheckHealthAsync()).Message);

            var provider = Directory.CreateDirectory(Path.Combine(root, "nuget", "2.8.5.208")).FullName;
            File.WriteAllText(Path.Combine(provider, "Microsoft.PackageManagement.NuGetProvider.dll"), "");
            Assert.True((await bootstrap.CheckHealthAsync()).Value);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PinnedInstallerHasAWellFormedHash()
    {
        if (PowerShell7Package.Official is { } package)
            Assert.True(WinProvision.Core.Tools.FileHashing.IsSha256Hex(package.ExpectedSha256));
    }

    [Theory]
    [InlineData("PowerShell", "winps")]
    [InlineData("PowerShell7", "pwsh")]
    public void UniGetUiManagerNamesMapToProviders(string manager, string provider) =>
        Assert.Equal(provider, PackageBundleCodec.NormalizeProvider(manager));
}
