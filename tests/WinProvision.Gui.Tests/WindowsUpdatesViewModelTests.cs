using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Extensions.Updates;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class WindowsUpdatesViewModelTests
{
    private sealed class Fake : IWindowsUpdateExtension
    {
        public Task<OperationResult<WindowsUpdateScan>> ScanAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new WindowsUpdateScan(
            [
                new() { Id = "a", Title = "Atualização Cumulativa para Windows 11, version 24H2", Kb = "KB1", Severity = "Critical" },
                new() { Id = "b", Title = "Microsoft Defender (KB2267602) - Versão 1.421.842.0", Kb = "KB2267602", Categories = ["E0789628-CE08-4437-BE74-2495B842F43B"] },
                new() { Id = "c", Title = "Prévia do .NET Framework", Optional = true },
            ], false)));

        public Task<OperationResult<WindowsUpdateInstallReport>> InstallAsync(IReadOnlyCollection<string> updateIds) =>
            Task.FromResult(OperationResults.Ok(new WindowsUpdateInstallReport(
                [.. updateIds.Select(id => new WindowsUpdateItemResult { Id = id, ResultCode = WindowsUpdateResultCode.Succeeded })], false)));
    }

    [Fact]
    public async Task Scan_ClassifiesCountsAndInstalls()
    {
        var model = new WindowsUpdatesViewModel(new Fake());
        await model.ScanCommand.ExecuteAsync(null);

        Assert.StartsWith("2 pendentes • Última verificação: hoje, ", model.Summary);
        Assert.Contains(model.Actions, a => a.Label == "Instalar selecionadas (2)");
        Assert.Equal(["Pendente", "Segurança", "Opcional"], model.Rows.Select(r => r.StatusText));
        Assert.EndsWith("(KB1)", model.Rows[0].Title);
        Assert.Equal("24H2  •  Crítica", model.Rows[0].Subtitle);
        Assert.Equal("Microsoft Defender (KB2267602)", model.Rows[1].Title);
        Assert.Equal("v1.421.842.0", model.Rows[1].Subtitle);

        model.SelectFilter(model.Filters[1]);
        Assert.Equal(2, model.VisibleItems.Count);
        model.SelectFilter(model.Filters[2]);
        Assert.Single(model.VisibleItems);

        await model.InstallCommand.ExecuteAsync(null);
        Assert.StartsWith("Nenhuma pendente", model.Summary);
        Assert.False(model.InstallCommand.CanExecute(null));
        Assert.False(model.Rows[0].HasAction);
    }
}
