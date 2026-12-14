using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Interop.WinRt;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetComActivationTests
{
    private static string ToolsRoot => Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tools"));

    [Fact]
    public void SelectorPrefersComActivationWhenAvailable()
    {
        var choice = WinGetTransportSelector.Select(comActivationAvailable: true, commandLineAvailable: true);

        Assert.Equal(WinGetTransport.ComActivation, choice.Transport);
    }

    [Fact]
    public void SelectorFallsBackToCommandLineWhenComUnavailable()
    {
        var choice = WinGetTransportSelector.Select(comActivationAvailable: false, commandLineAvailable: true);

        Assert.Equal(WinGetTransport.CommandLine, choice.Transport);
        Assert.Contains("CLI", choice.Reason);
    }

    [Fact]
    public void SelectorIsUnavailableWhenNeitherTransportWorks()
    {
        var choice = WinGetTransportSelector.Select(comActivationAvailable: false, commandLineAvailable: false);

        Assert.Equal(WinGetTransport.Unavailable, choice.Transport);
    }

    [Fact]
    public async Task ProbeWithoutVerifiedDllFailsWithoutLoadingAnything()
    {
        // Sem ferramenta verificada, o activator não tenta carregar nenhuma DLL.
        var activator = new WinRtActivator(new FakeToolLocator());

        var probe = await activator.ProbeAsync();

        Assert.False(probe.IsSuccess);
        Assert.Equal(OperationErrorCode.ProviderUnavailable, probe.ErrorCode);
    }

    [Fact]
    public async Task ProbeReportsLibraryLoadFailureForNonLibraryFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "winprovision-winrt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var fake = Path.Combine(root, "winrtact.dll");
            File.WriteAllText(fake, "isto não é uma DLL");
            var tools = new FakeToolLocator();
            tools.Tools[WinGetClient.WinRtActivatorToolName] = OperationResults.Ok(
                new ToolLocation("winget-interop", "test", fake, new string('a', 64)));

            var probe = await new WinRtActivator(tools).ProbeAsync();

            Assert.True(probe.IsSuccess);
            Assert.Equal(WinRtActivationStatus.LibraryLoadFailed, probe.Value!.Status);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ProbeReportsMissingExportForValidLibraryWithoutActivationFactory()
    {
        var tools = new FakeToolLocator();
        tools.Tools[WinGetClient.WinRtActivatorToolName] = OperationResults.Ok(
            new ToolLocation("winget-interop", "test", Path.Combine(Environment.SystemDirectory, "kernel32.dll"), new string('a', 64)));

        var probe = await new WinRtActivator(tools).ProbeAsync();

        Assert.True(probe.IsSuccess);
        Assert.Equal(WinRtActivationStatus.ExportMissing, probe.Value!.Status);
    }

    [Fact]
    public async Task VerifiedWinRtActivatorLoadsAndExportsManualActivation()
    {
        // winrtact.dll verificada (SHA-256 em Tools/winget-interop/tool.json) deve carregar e expor WinGetServerManualActivation_CreateInstance.
        // A criação do objeto pode ser recusada fora de um contexto elevado/SYSTEM; isso é um resultado de dados, não uma falha de carga.
        var registry = new ToolRegistry(ToolsRoot, "win-x64");

        var probe = await new WinRtActivator(registry).ProbeAsync();

        Assert.True(probe.IsSuccess, probe.Message);
        Assert.NotEqual(WinRtActivationStatus.LibraryLoadFailed, probe.Value!.Status);
        Assert.NotEqual(WinRtActivationStatus.ExportMissing, probe.Value.Status);
    }
}
