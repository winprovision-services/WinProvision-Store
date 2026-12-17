using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Provisioning;
using WinProvision.Providers.Provisioning.Orchestrator;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class ProvisioningProfilesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "wp-profiles-" + Guid.NewGuid().ToString("N"));

    private ProvisioningViewModel Create() =>
        new((_, _, _) => Task.FromResult(OperationResult.Ok()), _directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void BuiltInProfilesAreValidAndShownAsCards()
    {
        var vm = Create();

        Assert.All(vm.Profiles, entry => Assert.True(ProvisioningProfileCodec.Validate(entry.Profile).IsSuccess));
        Assert.Equal("3 perfis disponíveis • Modo: WinGet + GSudo", vm.Header);
        Assert.Equal(["Selecionado", "Padrão", "Pendente"], vm.VisibleItems.Select(card => card.StatusText));
        Assert.Equal(["Aplicar", "Aplicar", "Editar"], vm.VisibleItems.Select(card => card.ActionLabel));
        Assert.Equal("14 pacotes • 3 módulos PowerShell • Pronto para aplicar", vm.VisibleItems[0].Subtitle);
    }

    [Fact]
    public void SelectingACardMovesTheBadgeAndThePackages()
    {
        var vm = Create();

        vm.Current = vm.VisibleItems[1];

        Assert.Equal(9, vm.Packages.Count);
        Assert.Equal(["", "Selecionado", "Pendente"], vm.VisibleItems.Select(card => card.StatusText));
    }

    [Fact]
    public async Task SavedChangesAndRunHistorySurviveReopening()
    {
        var vm = Create();
        vm.NewId = "Valve.Steam";
        vm.AddPackage();
        await vm.SaveAsync(vm.FilePath);
        await vm.RunAsync();

        var reopened = Create();

        Assert.Equal(3, reopened.Profiles.Count);
        Assert.Contains(reopened.Packages, row => row.Id == "Valve.Steam");
        reopened.SelectFilter(reopened.Filters[2]);
        Assert.Contains("Perfil executado com sucesso.", Assert.Single(reopened.VisibleItems).Subtitle);
    }
}
