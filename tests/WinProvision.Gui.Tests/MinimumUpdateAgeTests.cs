// Testes da idade mínima das atualizações (BLOCO-122).
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Models;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class MinimumUpdateAgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 30, 12, 0, 0, TimeSpan.Zero);

    private static PackageRow Row(string id, DateTimeOffset? released)
    {
        var row = new PackageRow(new PackageIdentity("winget", id), id, "1.0", "2.0");
        row.ReleaseDate = released;
        return row;
    }

    [Theory]
    [InlineData("none", 7, 0)]
    [InlineData("1", 7, 1)]
    [InlineData("14", 7, 14)]
    [InlineData("30", 7, 30)]
    [InlineData("custom", 10, 10)]
    [InlineData("custom", 9999, 365)]
    [InlineData("custom", -3, 0)]
    [InlineData("desconhecido", 7, 0)]
    [InlineData("-5", 7, 0)]
    public void ResolveMinimumUpdateAgeDays(string age, int custom, int expected) =>
        Assert.Equal(expected, new PackageSettings { MinimumUpdateAge = age, MinimumUpdateAgeCustomDays = custom }.ResolveMinimumUpdateAgeDays());

    [Fact]
    public void Filter_RespeitaOLimiteExatoEMantemPacotesSemData()
    {
        var exactly = Row("Exato", Now.AddDays(-7));
        var tooNew = Row("Novo", Now.AddDays(-7).AddMinutes(1));
        var old = Row("Antigo", Now.AddDays(-30));
        var unknown = Row("SemData", null);

        var kept = UpdatesPackagesService.FilterByMinimumAge([exactly, tooNew, old, unknown], 7, Now);

        Assert.Equal(["Exato", "Antigo", "SemData"], kept.Select(r => r.Id));
    }

    [Theory]
    [InlineData(7, -7, true)]
    [InlineData(7, -6, false)]
    [InlineData(0, 0, true)]
    public void ReleaseDates_IsOldEnough(int minimumDays, int releasedDaysFromNow, bool expected) =>
        Assert.Equal(expected, ReleaseDates.IsOldEnough(Now.AddDays(releasedDaysFromNow), minimumDays, Now));

    [Fact]
    public void ReleaseDates_SemDataSempreVale() => Assert.True(ReleaseDates.IsOldEnough(null, 30, Now));

    [Theory]
    [InlineData("7", "none", "", 0)]       // o gerenciador desliga o mínimo global
    [InlineData("none", "30", "", 30)]     // o gerenciador cria um mínimo sem global
    [InlineData("none", "custom", "5", 5)] // dias próprios
    [InlineData("7", "custom", "x", 0)]    // dias inválidos não filtram
    [InlineData("7", "", "", 7)]           // vazio herda a global
    public void ResolvePorGerenciador_OPropriooTemPrioridade(string global, string managerAge, string managerDays, int expected)
    {
        var settings = new PackageSettings
        {
            MinimumUpdateAge = global,
            ManagerMinimumUpdateAge = new Dictionary<string, string> { ["WINGET"] = managerAge },
            ManagerMinimumUpdateAgeCustomDays = new Dictionary<string, string> { ["winget"] = managerDays },
        };

        Assert.Equal(expected, settings.ResolveMinimumUpdateAgeDays("winget"));
    }

    [Fact]
    public void ResolvePorGerenciador_OutroGerenciadorUsaAGlobal()
    {
        var settings = new PackageSettings
        {
            MinimumUpdateAge = "14",
            ManagerMinimumUpdateAge = new Dictionary<string, string> { ["winget"] = "none" },
        };

        Assert.Equal(0, settings.ResolveMinimumUpdateAgeDays("winget"));
        Assert.Equal(14, settings.ResolveMinimumUpdateAgeDays("choco"));
    }

    [Fact]
    public void Filter_PorGerenciadorAplicaOMinimoDeCadaUm()
    {
        var wingetNew = Row("WingetNovo", Now.AddDays(-2));
        var chocoNew = new PackageRow(new PackageIdentity("choco", "ChocoNovo"), "ChocoNovo", "1.0", "2.0") { ReleaseDate = Now.AddDays(-2) };

        var kept = UpdatesPackagesService.FilterByMinimumAge([wingetNew, chocoNew], id => id == "winget" ? 7 : 0, Now);

        Assert.Equal(["ChocoNovo"], kept.Select(r => r.Id));
    }

    [Fact]
    public void Filter_SemMinimoNaoRemoveNada()
    {
        var rows = new[] { Row("A", Now), Row("B", null) };

        Assert.Equal(2, UpdatesPackagesService.FilterByMinimumAge(rows, 0, Now).Count);
    }
}
