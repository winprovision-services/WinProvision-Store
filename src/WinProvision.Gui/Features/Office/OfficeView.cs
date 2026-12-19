// Página Office sobre o molde único das extensões (BLOCO-87): só liga diálogos, seletores e preferências.
using WinProvision.Platform.Localization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.Office;

public sealed class OfficeView : UserControl
{
    private readonly OfficeViewModel _model;
    private readonly ISettingsStore? _settings;
    private readonly SemaphoreSlim _saving = new(1, 1);
    private bool _inDialog;

    public OfficeView(OfficeActions actions, ISettingsStore? settings, string? toolUrl, string? toolSha256)
    {
        _settings = settings;
        _model = new OfficeViewModel(
            actions, message => MessageDialog.ShowAsync(this, Localizer.T("Install Office"), message, Localizer.T("Install")), toolUrl, toolSha256)
        {
            PickExportPath = PickExportAsync,
        };
        _model.OpenSettings = () => _ = ShowOptionsAsync();
        Content = new OfficePageView { DataContext = _model };
        _ = LoadSettingsAsync();
    }

    public OfficeViewModel Model => _model;

    private async Task<string?> PickExportAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return null;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "configuration.xml",
            FileTypeChoices = [new FilePickerFileType("XML") { Patterns = ["*.xml"] }],
        });
        return file?.TryGetLocalPath();
    }

    private async Task LoadSettingsAsync()
    {
        if (_settings is not null && (await _settings.LoadAsync()).Value is { } stored)
        {
            _model.Load(stored.Office);
            _model.StatusMessage = Localizer.T("Settings loaded.");
        }

        _model.Refresh();
        // Só depois da leitura: daqui em diante, o que o painel lateral mudar fica gravado.
        _model.PropertyChanged += (_, e) =>
        {
            if (!_inDialog && e.PropertyName is nameof(OfficeViewModel.SelectedProduct) or nameof(OfficeViewModel.SelectedChannel)
                or nameof(OfficeViewModel.SelectedArchitecture) or nameof(OfficeViewModel.SelectedLanguage)
                or nameof(OfficeViewModel.UpdatesEnabled))
                _ = SaveSettingsAsync();
        };
    }

    private async Task SaveSettingsAsync()
    {
        if (_settings is null)
            return;

        await _saving.WaitAsync();
        try
        {
            if ((await _settings.LoadAsync()).Value is not { } stored)
                return;

            var saved = await _settings.SaveAsync(stored with { Office = _model.ToSettings() });
            if (!saved.IsSuccess)
                _model.StatusMessage = Localizer.T("Could not save the options: ") + saved.Message;
        }
        finally
        {
            _saving.Release();
        }
    }

    /// <summary>"Opções de instalação": as configurações gerais, valendo para todos os produtos.</summary>
    private async Task ShowOptionsAsync()
    {
        var before = _model.ToSettings();
        var ids = _model.SelectedIds();
        _inDialog = true;
        var proceed = await ModalDialog.ShowAsync<bool?>(this, Localizer.T("Office installation options"), close =>
        {
            var save = ModalDialog.Button(Localizer.T("Save and close"), () => close(false));
            var install = ids.Count == 0 || _model.IsBusy
                ? null
                : ModalDialog.Button(Localizer.T("Install"), () => close(true), accent: true);
            ModalDialog.FocusWhenShown(save);
            return ModalDialog.Options(new OfficeOptionsView { DataContext = _model }, save, install);
        });

        if (proceed is null)
            _model.Load(before);
        _inDialog = false;
        if (proceed is null)
            return;

        await SaveSettingsAsync();

        if (proceed == true)
            await _model.InstallAsync(ids);
    }
}
