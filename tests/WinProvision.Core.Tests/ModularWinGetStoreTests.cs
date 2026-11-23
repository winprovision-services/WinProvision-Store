using WinProvision.Core.Services;
using WinProvision.Store.Services;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class ModularWinGetStoreTests
{
    private static string Row(string name, string id, string version, string available, string source) =>
        $"{name,-12}{id,-24}{version,-10}{available,-12}{source}";

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 0, 5)]
    [InlineData(5, 2, 3)]
    public void Structured_inventory_keeps_every_offer_with_an_engine_selected_installer(int candidates, int excluded, int expected)
    {
        string data = "[" + string.Join(",", Enumerable.Range(0, candidates).Select(index =>
            $$"""{"Id":"{{index}}","Version":"1","AvailableVersion":"2","IsUpdateAvailable":true,"HasApplicableInstaller":{{(index >= excluded ? "true" : "false")}}}""")) + "]";
        using var document = System.Text.Json.JsonDocument.Parse(data);
        Assert.Equal(candidates, UpdateInventory.Count(document.RootElement));
        var parsed = UpdateInventory.Parse(document.RootElement);
        Assert.Equal(candidates, parsed.Count);
        Assert.Equal(Enumerable.Range(excluded, expected).Select(index => index.ToString()),
            UpdateInventory.Select(parsed, updates: true).Select(item => item.Id));
    }

    [Theory]
    [InlineData("", "", false, 0)]
    [InlineData("Nome        ID                      Versão    Disponível  Origem", "", true, 1)]
    [InlineData("-\r|\r  50%\r\nNome        ID                      Versão    Disponível  Origem", "", true, 1)]
    [InlineData("Nome        ID                      VersÃ£o    DisponÃ­vel  Origem", "\n9 atualizaÃ§Ãµes disponÃ­veis.", false, 0)]
    public void Legacy_console_parser_handles_decoded_pt_br_empty_and_progress(string header, string footer, bool success, int expected)
    {
        string output = header.Length == 0 ? "" : header + "\n" + new string('-', 70) + "\n"
            + Row("Package", "1", "1", "2", "source") + footer;
        Assert.Equal(success, WinProvision.Providers.WinGet.Cli.Parsing.WinGetCliUpgradeTableParser.TryParse(output, out var rows));
        Assert.Equal(expected, rows.Count);
    }

    [Theory]
    [InlineData(0x8A150103u, null, WingetFailureReason.FilesInUse)]
    [InlineData(0x8A150006u, 32, WingetFailureReason.FilesInUse)]
    [InlineData(0x8A150006u, 1, WingetFailureReason.InstallError)]
    [InlineData(0x8A150030u, 1603, WingetFailureReason.UninstallCommandFailed)]
    public void Installer_failure_uses_structured_codes(uint code, int? installerCode, WingetFailureReason expected)
    {
        var actual = ModularWinGetInstallerFailure.Classify(
            WinProvision.Packages.Contracts.PackageOperation.Upgrade,
            WinProvision.Packages.Contracts.PackageResultCategory.InstallerFailure,
            unchecked((int)code), installerCode);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("queued")]
    [InlineData("running")]
    [InlineData("completed")]
    [InlineData("failed")]
    [InlineData("canceled")]
    [InlineData("unconfirmed")]
    public void Operation_panel_icons_resolve_before_the_view_loads(string state)
    {
        using Stream stream = typeof(ModularWinGetStoreTests).Assembly
            .GetManifestResourceStream("OperationStateTests.icon-manifest.json")!;
        using var manifest = System.Text.Json.JsonDocument.Parse(stream);
        string key = OperationStatePresentationCatalog.Defaults[state].IconId;
        if (manifest.RootElement.GetProperty("aliases").TryGetProperty(key, out var alias))
            key = alias.GetString()!;
        Assert.Contains(manifest.RootElement.GetProperty("icons").EnumerateArray(),
            icon => icon.GetProperty("key").GetString() == key);
    }

    [Theory]
    [InlineData(false, 0x80131577u)]
    [InlineData(true, 0x80010108u)]
    public void Progress_fault_preserves_hresult_and_does_not_escape_callback(bool comException, uint code)
    {
        var boundary = new WinGetStoreFaultBoundary();
        boundary.Report(() =>
        {
            if (comException)
                throw new System.Runtime.InteropServices.COMException("Callback indisponível", unchecked((int)code));
            throw new KeyNotFoundException("IconKeyNotFound: apps");
        });
        var completed = boundary.Complete(new(WinProvision.Packages.Contracts.PackageResultCategory.Success,
            OperationStarted: WinProvision.Packages.Contracts.PackageOperationStarted.Yes), CancellationToken.None);

        Assert.Equal(WinProvision.Packages.Contracts.PackageResultCategory.InternalFailure, completed.Category);
        Assert.Equal(WinProvision.Packages.Contracts.RawResultDomain.HResult, completed.RawCode!.Domain);
        Assert.Equal(code, unchecked((uint)completed.RawCode.Value));
        Assert.Equal(WinProvision.Packages.Contracts.PackageOperationStarted.Yes, completed.OperationStarted);
    }
}
