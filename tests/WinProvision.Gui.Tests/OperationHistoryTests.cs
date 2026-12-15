using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Features.History;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-38: painel de operações e histórico. Sem provedores registrados, toda operação falha na hora.</summary>
public sealed class OperationHistoryTests
{
    private static InstallRequest Request => new(new PackageIdentity(ProviderIds.WinGet, "Contoso.App"));

    [Fact]
    public async Task FailedOperationStaysInPanelAndCanBeCleared()
    {
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        var vm = new MainWindowViewModel(orchestrator);
        Assert.False(vm.OperationsPanelVisible);

        await orchestrator.InstallAsync(Request, description: new OperationDescription("Contoso"));

        var item = Assert.Single(vm.Operations);
        Assert.True(item.IsFailed);
        Assert.Equal("Instalação de Contoso", item.Title);
        Assert.Equal("Fechar", item.ButtonText);
        Assert.Equal("1 de 1 operações concluídas", vm.OperationsHeaderText);

        vm.ClearSuccessfulOperationsCommand.Execute(null);
        Assert.Single(vm.Operations);
        vm.ClearFinishedOperationsCommand.Execute(null);
        Assert.Empty(vm.Operations);
        Assert.False(vm.OperationsPanelVisible);
    }

    [Fact]
    public async Task HistoryPersistsAcrossInstancesAndSupportsFilterAndRemoval()
    {
        var file = Path.Combine(Path.GetTempPath(), $"wp-history-{Guid.NewGuid():N}.json");
        try
        {
            using (var orchestrator = new MultiProviderOrchestrator(
                       new ProviderRegistry(), new OperationHistory(filePath: file)))
                await orchestrator.InstallAsync(Request, description: new OperationDescription("Contoso", VersionAfter: "2.0"));

            var history = new OperationHistory(filePath: file);
            using var reopened = new MultiProviderOrchestrator(new ProviderRegistry(), history);
            var vm = new HistoryViewModel(history, new OperationActions(reopened));

            var row = Assert.Single(vm.Entries);
            Assert.Equal("Contoso", row.TargetName);
            Assert.Equal("2.0", row.VersionChange);
            Assert.Equal("Falhou", row.StatusLabel);
            Assert.Contains("Contoso", vm.LogText);

            vm.SetFilter("inexistente");
            Assert.True(vm.IsEmpty);
            vm.SetFilter("");
            vm.Remove(row);
            Assert.Empty(vm.Entries);
            Assert.Empty(new OperationHistory(filePath: file).Snapshot());
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(0, "agora mesmo")]
    [InlineData(5, "há 5 min")]
    [InlineData(180, "há 3 h")]
    [InlineData(2880, "há 2 d")]
    public void TimestampIsRelative(int minutesAgo, string expected)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(expected, HistoryRowViewModel.FormatRelative(now.AddMinutes(-minutesAgo), now));
    }
}
