// Testes da data de lançamento nas linhas de pacote (BLOCO-121).
using System.ComponentModel;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class ReleaseDateTests
{
    private static PackageRow Row(string id) => new(new PackageIdentity("winget", id), id, "1.0", "2.0");

    [Theory]
    [InlineData("2024-05-14")]
    [InlineData("2024-05-14T10:30:00Z")]
    [InlineData("5/14/2024 10:30:00 AM")]
    public void ParseReleaseDate_AceitaFormatosDosProvedores(string text)
    {
        var parsed = PackageRow.ParseReleaseDate(text);

        Assert.NotNull(parsed);
        Assert.Equal(2024, parsed.Value.Year);
        Assert.Equal(5, parsed.Value.Month);
        Assert.Equal(14, parsed.Value.Day);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("não é data")]
    public void ParseReleaseDate_SemDataValida_DevolveNulo(string? text) =>
        Assert.Null(PackageRow.ParseReleaseDate(text));

    [Fact]
    public void ReleaseDateText_VazioSemData_PreenchidoComData()
    {
        var row = Row("A");
        Assert.Equal("", row.ReleaseDateText);

        row.ReleaseDate = new DateTimeOffset(2024, 5, 14, 12, 0, 0, TimeSpan.Zero);

        Assert.NotEqual("", row.ReleaseDateText);
        Assert.Contains("2024", row.ReleaseDateText);
    }

    [Fact]
    public void Wrapper_NotificaQuandoADataChega()
    {
        var row = Row("A");
        var wrapper = new PackageWrapper(row);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)wrapper).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.ReleaseDate = DateTimeOffset.UtcNow;

        Assert.Contains(nameof(PackageWrapper.ReleaseDateText), changed);
        Assert.Equal(row.ReleaseDateText, wrapper.ReleaseDateText);
    }

    [Fact]
    public void OrdenarPorData_MaisAntigaPrimeiro_SemDataAntesDeTodas()
    {
        var old = Row("Old");
        old.ReleaseDate = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var recent = Row("Recent");
        recent.ReleaseDate = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var none = Row("None");

        var collection = new ObservablePackageCollection();
        collection.SortBy(ObservablePackageCollection.Sorter.ReleaseDate);

        var ordered = collection.ApplyToList([new(recent), new(old), new(none)]);

        Assert.Equal(["None", "Old", "Recent"], ordered.Select(w => w.Package.Id));

        collection.SetSortDirection(false);
        Assert.Equal(["Recent", "Old", "None"], collection.ApplyToList([new(recent), new(old), new(none)]).Select(w => w.Package.Id));
    }
}
