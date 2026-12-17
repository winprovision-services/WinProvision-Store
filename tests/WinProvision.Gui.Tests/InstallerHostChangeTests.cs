// Testes do aviso de mudança de host do instalador (BLOCO-124).
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Models;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class InstallerHostChangeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-hostchange-" + Guid.NewGuid().ToString("N"));

    public InstallerHostChangeTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static PackageRow Row() => new(new PackageIdentity("winget", "A.One"), "One", "1.0", "2.0");

    [Fact]
    public void FromUrls_ExtraiHostsSemRepetirEIgnoraInvalidos()
    {
        var hosts = InstallerHosts.FromUrls(["https://CDN.example.com/a.exe", "https://cdn.example.com/b.exe", "nao-e-url", null, "ftp://x.test/a", "http://other.test/c"]);

        Assert.Equal(["cdn.example.com", "other.test"], hosts);
    }

    [Theory]
    [InlineData("a.test", "b.test", true)]
    [InlineData("a.test", "A.TEST", false)]
    [InlineData("", "b.test", false)]
    [InlineData("a.test", "", false)]
    public void Compare_SoSinalizaConjuntosTotalmenteDistintos(string oldHost, string newHost, bool changed)
    {
        IReadOnlyList<string> Hosts(string h) => h.Length == 0 ? [] : [h];

        Assert.Equal(changed, InstallerHosts.Compare(Hosts(oldHost), Hosts(newHost)) is not null);
    }

    [Fact]
    public void Compare_UmHostEmComumBastaParaNaoAlertar() =>
        Assert.Null(InstallerHosts.Compare(["a.test", "cdn.old.test"], ["a.test", "cdn.new.test"]));

    [Fact]
    public void Wrapper_RefleteAMudancaEEscondeOIconeDeNovaVersao()
    {
        var row = Row();
        var wrapper = new PackageWrapper(row);
        var changed = new List<string?>();
        ((System.ComponentModel.INotifyPropertyChanged)wrapper).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.False(wrapper.InstallerHostChanged);
        Assert.True(wrapper.ShowsNewVersionIcon);

        row.InstallerHostChange = new InstallerHostChange(["old.test"], ["new.test"]);

        Assert.True(wrapper.InstallerHostChanged);
        Assert.False(wrapper.ShowsNewVersionIcon);
        Assert.Contains("old.test", wrapper.InstallerHostChangeTooltip);
        Assert.Contains("new.test", wrapper.InstallerHostChangeTooltip);
        Assert.Contains(nameof(PackageWrapper.InstallerHostChanged), changed);
    }

    [Fact]
    public async Task AutoInstall_NaoInstalaPacoteComHostMudadoENotifica()
    {
        var installed = new List<string>();
        var settings = new JsonSettingsStore(Path.Combine(_root, "settings.json"));
        var config = (await settings.LoadAsync()).Value!;
        await settings.SaveAsync(config with { AutoUpdate = config.AutoUpdate with { Enabled = true } });
        var suspicious = Row();
        var fine = new PackageRow(new PackageIdentity("winget", "B.Two"), "Two", "1.0", "2.0");
        var installer = new UpdatesAutoInstaller(
            settings, rows => { installed.AddRange(rows.Select(r => r.Id)); return Task.CompletedTask; }, _ => false,
            installerHostChanged: row => Task.FromResult(row.Id == "A.One"));

        await installer.HandleAsync([suspicious, fine]);

        Assert.Equal(["B.Two"], installed);
    }
}
