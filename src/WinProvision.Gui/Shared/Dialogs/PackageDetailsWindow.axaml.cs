// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.PackageDetailsWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-34-DETAILS).
// Reescrito sobre os contratos do WinProvision. Não portado: o carrossel animado de capturas (sem fonte de capturas),
// a troca de layout por largura (a janela tem largura mínima fixa) e o envio de telemetria do original.
using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public partial class PackageDetailsWindow : Window, IDisposable
{
    private readonly PackageDetailsViewModel _vm;
    private readonly PackageDetailsActions _actions;
    private readonly InstallOptionsForm _form;
    private readonly CancellationTokenSource _cts = new();
    private readonly SelectableTextBlock _descriptionText;
    private readonly TextBlock _errorText;

    public PackageDetailsWindow(PackageRow package, PackageDetailsActions actions)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(actions);

        InitializeComponent();

        _actions = actions;
        _vm = new PackageDetailsViewModel(package, actions.MainActionLabel, actions.ShowInstallOptions);
        DataContext = _vm;

        _form = new InstallOptionsForm(actions.AllowVersion);
        InstallOptionsHolder.Content = _form.Content;
        InstallOptionsBorder.IsVisible = actions.ShowInstallOptions;
        MainActionButton.IsEnabled = actions.RunMainAction is not null;

        _descriptionText = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
        _errorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C)),
            IsVisible = false,
        };
        DescriptionPanel.Children.Add(_descriptionText);
        DescriptionPanel.Children.Add(_errorText);

        MainActionButton.Click += OnMainActionClick;
        ActionVariantsButton.Click += OnActionVariantsClick;
        InstallOptionsSaveButton.Click += OnSaveOptionsClick;
        ContributeButton.Click += async (_, _) => await OpenHomepageAsync();

        _vm.PropertyChanged += OnVmPropertyChanged;
        Opened += (_, _) => _ = LoadDetailsAsync();
        Closed += (_, _) => Dispose();

        RebuildPanels();
    }

    /// <summary>Cancela a consulta de detalhes em andamento e libera o token ao fechar a janela.</summary>
    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        GC.SuppressFinalize(this);
    }

    // ── Carregamento dos metadados (GetDetailsAsync do orquestrador) ─────────────────────

    private async Task LoadDetailsAsync()
    {
        if (_actions.LoadDetails is null)
        {
            _vm.ErrorMessage = "Este provedor não informa detalhes do pacote.";
            _vm.IsLoading = false;
            return;
        }

        try
        {
            OperationResult<PackageDetails> result = await _actions.LoadDetails(_vm.Package.Identity, _cts.Token);
            if (result.IsSuccess && result.Value is not null)
                _vm.Details = result.Value;
            else
                _vm.ErrorMessage = result.Message ?? "Não foi possível obter os detalhes deste pacote.";
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // A janela foi fechada antes do fim da consulta.
        }
        catch (Exception ex)
        {
            _vm.ErrorMessage = ex.Message;
        }
        finally
        {
            _vm.IsLoading = false;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PackageDetailsViewModel.Details)
            or nameof(PackageDetailsViewModel.ErrorMessage))
        {
            RebuildPanels();
        }
    }

    // ── Ação principal, menu e opções ────────────────────────────────────────────────────

    private async void OnMainActionClick(object? sender, RoutedEventArgs e)
    {
        if (_actions.RunMainAction is null)
            return;

        var options = _form.Read();
        MainActionButton.IsEnabled = false;
        try
        {
            await _actions.RunMainAction(options);
            Close();
        }
        catch (Exception ex)
        {
            MainActionButton.IsEnabled = true;
            await MessageDialog.ShowAsync(this, _vm.PackageName, ex.Message);
        }
    }

    private void OnActionVariantsClick(object? sender, RoutedEventArgs e)
    {
        // O menu é recriado a cada abertura para refletir os detalhes já carregados (página, instalador, URL).
        FlyoutBase.SetAttachedFlyout(ActionVariantsButton, BuildActionFlyout());
        FlyoutBase.ShowAttachedFlyout(ActionVariantsButton);
    }

    private void OnSaveOptionsClick(object? sender, RoutedEventArgs e)
    {
        // As opções já ficam no formulário desta janela; "Salvar" recolhe a seção para confirmar a escolha.
        InstallOptionsExpander.IsExpanded = false;
        e.Handled = true;
    }

    private MenuFlyout BuildActionFlyout()
    {
        var flyout = new MenuFlyout();

        var options = new MenuItem
        {
            Header = _vm.LabelInstallationOptions,
            IsEnabled = _vm.ShowInstallOptions,
            Command = new RelayCommand(() => InstallOptionsExpander.IsExpanded = true),
        };

        // O WinProvision não recebe a URL do instalador dos provedores; o item aparece desativado com o motivo.
        var download = new MenuItem
        {
            Header = "Baixar instalador",
            IsEnabled = false,
        };
        ToolTip.SetTip(download, "O provedor não informa a URL do instalador para este pacote.");

        var copyId = new MenuItem
        {
            Header = "Copiar ID do pacote",
            Command = new AsyncRelayCommand(CopyIdAsync),
        };

        var homepage = new MenuItem
        {
            Header = "Abrir página do pacote",
            IsEnabled = _vm.HasHomepage,
            Command = new AsyncRelayCommand(OpenHomepageAsync),
        };

        flyout.Items.Add(options);
        flyout.Items.Add(download);
        flyout.Items.Add(new Separator());
        flyout.Items.Add(copyId);
        flyout.Items.Add(homepage);
        return flyout;
    }

    private async Task CopyIdAsync()
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(_vm.PackageId);
    }

    private async Task OpenHomepageAsync()
    {
        var uri = _vm.HomepageUri;
        var launcher = TopLevel.GetTopLevel(this)?.Launcher;
        if (uri is null || launcher is null)
            return;

        await launcher.LaunchUriAsync(uri);
    }

    // ── Linhas de informação (montadas a partir dos metadados atuais) ───────────────────

    private void RebuildPanels()
    {
        _descriptionText.Text = _vm.Description;
        _errorText.Text = _vm.ErrorMessage;
        _errorText.IsVisible = !string.IsNullOrEmpty(_vm.ErrorMessage);

        BasicInfoPanel.Children.Clear();
        BasicInfoPanel.Children.Add(InfoLine("Editor", _vm.Publisher));
        BasicInfoPanel.Children.Add(InfoLine("Licença", _vm.License));
        BasicInfoPanel.Children.Add(HomepageLine());
        BasicInfoPanel.Children.Add(InfoLine("Fonte", _vm.SourcesText));

        DetailsPanel.Children.Clear();
        DetailsPanel.Children.Add(InfoLine("ID", _vm.PackageId));
        DetailsPanel.Children.Add(InfoLine("Versão", _vm.VersionText));
        DetailsPanel.Children.Add(InfoLine("Nova versão", _vm.NewVersionText));
        DetailsPanel.Children.Add(InfoLine("Gerenciador", _vm.ProviderText));
        DetailsPanel.Children.Add(InfoLine("Manifesto", PackageDetailsViewModel.NotAvailable));
        DetailsPanel.Children.Add(InfoLine("Tipo de instalador", PackageDetailsViewModel.NotAvailable));
        DetailsPanel.Children.Add(InfoLine("URL do instalador", PackageDetailsViewModel.NotAvailable));
        DetailsPanel.Children.Add(InfoLine("SHA256", PackageDetailsViewModel.NotAvailable));
        DetailsPanel.Children.Add(InfoLine("Dependências", "Não informadas pelo provedor"));
    }

    private static SelectableTextBlock InfoLine(string label, string value) => new()
    {
        TextWrapping = TextWrapping.Wrap,
        Inlines = new InlineCollection
        {
            new Run(label + ": ") { FontWeight = FontWeight.SemiBold },
            new Run(value),
        },
    };

    private StackPanel HomepageLine()
    {
        var label = new TextBlock
        {
            Text = "Página: ",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var link = new Button
        {
            Content = _vm.HasHomepage ? _vm.Homepage : PackageDetailsViewModel.NotAvailable,
            IsEnabled = _vm.HasHomepage,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        link.Click += async (_, _) => await OpenHomepageAsync();

        return new StackPanel { Orientation = Orientation.Horizontal, Children = { label, link } };
    }
}
