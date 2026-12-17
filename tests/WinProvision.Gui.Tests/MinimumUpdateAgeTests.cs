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

    [Fact]
    public void Filter_SemMinimoNaoRemoveNada()
    {
        var rows = new[] { Row("A", Now), Row("B", null) };

        Assert.Equal(2, UpdatesPackagesService.FilterByMinimumAge(rows, 0, Now).Count);
    }
}
