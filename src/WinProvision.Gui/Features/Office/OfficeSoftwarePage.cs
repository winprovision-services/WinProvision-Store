// Página Office montada pela mesma receita das demais páginas de pacotes (BLOCO-84): cada aplicativo é uma linha.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Providers.Provisioning.Office;

namespace WinProvision.Gui.Features.Office;

public sealed class OfficeSoftwarePage : AbstractPackagesPage
{
    public const string ProviderId = "office";

    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";

    private readonly OfficeViewModel _model;
    private readonly ISettingsStore? _settings;

    public OfficeSoftwarePage(OfficeActions actions, ISettingsStore? settings, string? toolUrl, string? toolSha256)
        : this(settings, new Holder(), actions, toolUrl, toolSha256)
    {
    }

    private OfficeSoftwarePage(
        ISettingsStore? settings, Holder holder, OfficeActions actions, string? toolUrl, string? toolSha256)
        : base(CreateData(holder))
    {
        _settings = settings;
        _model = new OfficeViewModel(
            actions, message => MessageDialog.ShowAsync(this, "Instalar o Office", message, "Instalar"), toolUrl, toolSha256);
        holder.Model = _model;
        _model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OfficeViewModel.IsBusy))
                RefreshSelectionGates();
        };
        SetPageOptions(StatusBar());
        ViewModel.TriggerReload();
        _ = LoadSettingsAsync();
    }

    public OfficeViewModel Model => _model;

    // A base pede as linhas antes de o construtor desta página terminar.
    private sealed class Holder
    {
        public OfficeViewModel? Model { get; set; }
    }

    private static PackagesPageData CreateData(Holder holder) => new()
    {
        PageName = "OfficePackages",
        PageTitle = "Office",
        IconName = "apps_20_regular.svg",
        DisableReload = true,
        DisableSuggestedResultsRadio = true,
        LoadRows = (query, _) => Task.FromResult(Rows(holder.Model, query)),
        NoPackages_BackgroundText = "Nenhum aplicativo do Office disponível",
        NoPackages_SubtitleText_Base = "Os aplicativos do produto escolhido aparecem aqui",
        MainSubtitle_StillLoading = "Carregando aplicativos",
        NoMatches_BackgroundText = "Nenhum aplicativo corresponde à busca",
    };

    private static IReadOnlyList<PackageRow> Rows(OfficeViewModel? model, string query) => model is null
        ? []
        :
        [
            .. model.AvailableApps().Select(app =>
            {
                var product = OfficeCatalog.Products.First(p => p.ProductId == (app.ProductId ?? model.SelectedProduct.Value));
                return new PackageRow(
                    new PackageIdentity(ProviderId, app.Id, product.DisplayName),
                    app.Name,
                    app.ProductId is null ? model.ChannelFor(product.ProductId) : OfficeCatalog.DefaultChannel(product.ProductId));
            }),
        ];

    protected override PageRecipe CreateRecipe() => new()
    {
        MainButton = new(Symbols + "arrow_download_20_regular.svg", "Instalar seleção", () => InstallAsync(CheckedRows()))
        {
            Menu = [new("Baixar offline selecionados", () => DownloadAsync(CheckedRows()))],
        },
        Toolbar =
        [
            ToolbarItem.Separator,
            new(Symbols + "options_20_regular.svg", "Opções de instalação")
                { Run = () => _ = ShowOptionsAsync(), CanExecute = () => !_model.IsBusy },
            ToolbarItem.Separator,
            new("code_20_regular.svg", "Exportar configuration.xml")
                { Run = () => _ = ExportAsync(CheckedRows()), CanExecute = () => HasCheckedPackages },
            ToolbarItem.Separator,
            new("dismiss_16_regular.svg", "Cancelar operação")
                { Run = () => _model.CancelCommand.Execute(null), CanExecute = () => _model.IsBusy },
        ],
        RowMenu =
        [
            new("Instalar", Symbols + "arrow_download_20_regular.svg", () => InstallAsync(Focused())) { Shortcut = MainActionShortcut },
            RowMenuItem.Separator,
            new("Opções de instalação", Symbols + "options_20_regular.svg", ShowOptionsAsync) { Shortcut = OptionsShortcut },
            new("Baixar offline", "cloud_20_regular.svg", () => DownloadAsync(Focused())),
            new("Exportar configuration.xml", "code_20_regular.svg", () => ExportAsync(Focused())),
        ],
        RowAction = package => InstallAsync([package]),
        Details = _ => null,
        Options = _ => ShowOptionsAsync(),
    };

    private StackPanel StatusBar()
    {
        var progress = new ProgressBar { IsIndeterminate = true, Width = 160, VerticalAlignment = VerticalAlignment.Center };
        var text = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(4, 0, 4, 8),
            IsVisible = false,
            Children = { progress, text },
        };
        _model.PropertyChanged += (_, _) =>
        {
            progress.IsVisible = _model.IsBusy;
            text.Text = _model.StatusMessage;
            bar.IsVisible = _model.StatusMessage.Length > 0;
        };
        return bar;
    }

    private Task InstallAsync(List<PackageRow> rows) => _model.InstallAsync(Ids(rows), Mark(rows));

    private async Task DownloadAsync(List<PackageRow> rows)
    {
        if (rows.Count == 0 || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } folder)
            await _model.DownloadAsync(Ids(rows), folder, Mark(rows));
    }

    private async Task ExportAsync(List<PackageRow> rows)
    {
        if (rows.Count == 0 || TopLevel.GetTopLevel(this) is not { } top)
            return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = "configuration.xml",
            FileTypeChoices = [new FilePickerFileType("XML") { Patterns = ["*.xml"] }],
        });
        if (file?.TryGetLocalPath() is { } path)
            await _model.ExportAsync(Ids(rows), path);
    }

    private static List<string> Ids(List<PackageRow> rows) => [.. rows.Select(row => row.Id)];

    private static Action<string, bool> Mark(List<PackageRow> rows) => (id, working) =>
    {
        foreach (var row in rows.Where(row => row.Id == id))
            row.State = working ? PackageRowState.Processing : PackageRowState.Idle;
    };

    private async Task LoadSettingsAsync()
    {
        if (_settings is null || (await _settings.LoadAsync()).Value is not { } stored)
            return;

        _model.Load(stored.Office);
        ViewModel.TriggerReload();
    }

    /// <summary>"Opções de instalação": as configurações gerais, valendo para todos os produtos.</summary>
    private async Task ShowOptionsAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var before = _model.ToSettings();
        var window = new Window
        {
            Title = "Opções de instalação: Office",
            Width = 720,
            Height = 760,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var cancel = new Button { Content = "Cancelar", MinWidth = 96 };
        cancel.Click += (_, _) => window.Close(false);
        var save = new Button { Content = "Salvar", MinWidth = 96 };
        save.Classes.Add("accent");
        save.Click += (_, _) => window.Close(true);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 8, 16, 16),
            Children = { cancel, save },
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        window.Content = new DockPanel { Children = { buttons, new OfficeOptionsView { DataContext = _model } } };

        if (!await window.ShowDialog<bool>(owner))
        {
            _model.Load(before);
            return;
        }

        ViewModel.TriggerReload();
        if (_settings is null || (await _settings.LoadAsync()).Value is not { } stored)
            return;

        var saved = await _settings.SaveAsync(stored with { Office = _model.ToSettings() });
        if (!saved.IsSuccess)
            _model.StatusMessage = "Não foi possível salvar as opções: " + saved.Message;
    }
}
