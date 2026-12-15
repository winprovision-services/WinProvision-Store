// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.PackageDetailsWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-34-DETAILS).
// Reescrito sobre os contratos do WinProvision. Mantidos: layout responsivo (duas colunas acima de 950 px, uma coluna
// abaixo), texto rico selecionável com links, menu do botão de ação e recolhimento das opções de instalação.
// Não portados: carrossel de capturas (os provedores não as fornecem), telemetria, desinstalação com confirmação
// própria (a página de origem confirma) e a persistência de opções em disco do original.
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
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public partial class PackageDetailsWindow : Window, IDisposable
{
    private const double WideThreshold = 950;

    private enum LayoutMode { Unset, Normal, Wide }

    private readonly PackageDetailsViewModel _vm;
    private readonly PackageDetailsActions _actions;
    private readonly InstallOptionsForm _form;
    private readonly CancellationTokenSource _cts = new();
    private readonly LinkTextBlock _basicInfoText = new() { LineSpacing = 6 };
    private readonly LinkTextBlock _detailsText = new() { LineSpacing = 6 };
    private readonly double _wideColumnSpacing;
    private readonly Thickness _contentMargin;
    private LayoutMode _layoutMode = LayoutMode.Unset;
    private bool _disposed;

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

        _wideColumnSpacing = MainGrid.ColumnSpacing;
        _contentMargin = MainGrid.Margin;
        ContentScrollViewer.TemplateApplied += OnContentScrollViewerTemplateApplied;

        BasicInfoPanel.Children.Add(_basicInfoText);
        DetailsPanel.Children.Clear();
        DetailsPanel.Children.Add(_detailsText);

        MainActionButton.Click += OnMainActionClick;
        ActionVariantsButton.Click += OnActionVariantsClick;
        InstallOptionsSaveButton.Click += OnSaveOptionsClick;

        _vm.PropertyChanged += OnVmPropertyChanged;
        Opened += (_, _) =>
        {
            ApplyLayoutForCurrentSize();
            _ = LoadDetailsAsync();
        };
        SizeChanged += (_, _) => ApplyLayoutForCurrentSize();
        Closed += (_, _) => Dispose();

        RebuildTextBlocks();
    }

    /// <summary>Cancela a consulta de detalhes em andamento e libera o token ao fechar a janela.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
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
            or nameof(PackageDetailsViewModel.ErrorMessage)
            or nameof(PackageDetailsViewModel.IsLoading))
        {
            RebuildTextBlocks();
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
        // O menu é recriado a cada abertura para refletir os detalhes já carregados (página, URL).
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
            Header = _vm.LabelDownloadInstaller,
            IsEnabled = false,
        };
        ToolTip.SetTip(download, _vm.LabelInstallerNotAvailable);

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
        await OpenUriAsync(uri);
    }

    private async Task OpenUriAsync(Uri? uri)
    {
        var launcher = TopLevel.GetTopLevel(this)?.Launcher;
        if (uri is null || launcher is null)
            return;

        await launcher.LaunchUriAsync(uri);
    }

    // ── Texto das informações: um bloco selecionável por painel, para que a seleção atravesse linhas e links ─────

    private void RebuildTextBlocks()
    {
        ErrorText.Text = _vm.ErrorMessage ?? string.Empty;
        ErrorText.IsVisible = !string.IsNullOrEmpty(_vm.ErrorMessage);
        BuildBasicInfoInlines();
        BuildDetailsInlines();
    }

    private void BuildBasicInfoInlines()
    {
        var text = _basicInfoText;
        text.Clear();

        if (!string.IsNullOrWhiteSpace(_vm.Description) && _vm.Description != PackageDetailsViewModel.NotAvailable)
        {
            text.AddRun(new Run(_vm.Description));
            AddSpacer(text);
        }

        AddUriRow(text, _vm.LabelHomepage, _vm.HomepageUri);
        AddRow(text, _vm.LabelPublisher, _vm.Publisher);
        AddRow(text, _vm.LabelAuthor, null);
        AddRow(text, _vm.LabelLicense, _vm.License);
        AddRow(text, _vm.LabelUpdateDate, null);
        AddRow(text, _vm.LabelSource, _vm.SourcesText);
    }

    private void BuildDetailsInlines()
    {
        var text = _detailsText;
        text.Clear();

        AddRow(text, _vm.LabelPackageId, _vm.PackageId);
        AddRow(text, _vm.LabelManifest, null);
        AddRow(text, _vm.LabelVersion, _vm.VersionText);
        if (_vm.HasNewVersion)
            AddRow(text, _vm.LabelNewVersion, _vm.NewVersionText);

        AddSpacer(text);

        AddRow(text, _vm.LabelInstallerType, null);
        AddRow(text, _vm.LabelInstallerUrl, null);
        AddRow(text, _vm.LabelInstallerHash, null);
        AddRow(text, _vm.LabelLastDownload, null);

        // O download do instalador depende da URL do provedor, que o WinProvision ainda não recebe.
        text.StartLine();
        text.AddRun(NotAvailableRun(_vm.LabelInstallerNotAvailable));

        AddSpacer(text);

        text.StartLine();
        text.AddRun(new Run(_vm.LabelDependencies + ":") { FontWeight = FontWeight.Bold });
        text.StartLine();
        text.AddRun(NotAvailableRun());

        AddSpacer(text);

        text.StartLine();
        text.AddRun(new Run(_vm.LabelReleaseNotes + ":") { FontWeight = FontWeight.Bold });
        text.StartLine();
        text.AddRun(NotAvailableRun());
        AddSpacer(text);
        AddUriRow(text, _vm.LabelReleaseNotesUrl, null);
    }

    /// <summary>Termina a linha e adiciona uma linha vazia, para separar grupos de linhas.</summary>
    private static void AddSpacer(LinkTextBlock text)
    {
        text.StartLine();
        text.AddLineBreak();
    }

    private static Run NotAvailableRun(string? text = null) => new(text ?? PackageDetailsViewModel.NotAvailable)
    {
        Foreground = NotAvailableBrush,
        FontStyle = FontStyle.Italic,
    };

    private static readonly IBrush NotAvailableBrush =
        new SolidColorBrush(Color.FromArgb(255, 127, 127, 127));

    /// <summary>Adiciona "<negrito>Rótulo:</negrito> valor", no mesmo layout de parágrafo do RichTextBlock original.</summary>
    private static void AddRow(LinkTextBlock text, string label, string? value)
    {
        text.StartLine();
        text.AddRun(new Run(label + ": ") { FontWeight = FontWeight.Bold });
        if (string.IsNullOrWhiteSpace(value) || value == PackageDetailsViewModel.NotAvailable)
            text.AddRun(NotAvailableRun());
        else
            text.AddRun(new Run(value));
    }

    private void AddUriRow(LinkTextBlock text, string label, Uri? uri)
    {
        text.StartLine();
        text.AddRun(new Run(label + ": ") { FontWeight = FontWeight.Bold });
        if (uri is null)
            text.AddRun(NotAvailableRun());
        else
            text.AddLink(uri.ToString(), uri.ToString(), () => _ = OpenUriAsync(uri), LinkBrush);
    }

    private IBrush LinkBrush =>
        this.TryFindResource("HyperlinkForeground", ActualThemeVariant, out var res) && res is IBrush brush
            ? brush
            : this.TryFindResource("AccentFillColorDefaultBrush", ActualThemeVariant, out var accent) && accent is IBrush accentBrush
                ? accentBrush
                : new SolidColorBrush(Color.FromArgb(255, 0, 95, 184));

    // ── Layout responsivo ────────────────────────────────────────────────────

    private void ApplyLayoutForCurrentSize()
    {
        var mode = Bounds.Width >= WideThreshold ? LayoutMode.Wide : LayoutMode.Normal;
        if (mode == _layoutMode)
            return;

        _layoutMode = mode;
        if (mode == LayoutMode.Wide)
        {
            // Duas colunas: capturas e detalhes ficam na coluna direita.
            EnsureChild(RightPanel, ScreenshotsPanel, 0);
            EnsureChild(RightPanel, DetailsPanel, 1);
            RightPanel.IsVisible = true;
            MainGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            MainGrid.ColumnSpacing = _wideColumnSpacing;
        }
        else
        {
            // Uma coluna: capturas e detalhes descem para a coluna esquerda, após as opções de instalação.
            EnsureChild(LeftPanel, ScreenshotsPanel, LeftPanel.Children.Count);
            EnsureChild(LeftPanel, DetailsPanel, LeftPanel.Children.Count);
            RightPanel.IsVisible = false;
            MainGrid.ColumnDefinitions[1].Width = new GridLength(0);
            MainGrid.ColumnSpacing = 0;
        }
    }

    /// <summary>Move <paramref name="child"/> para <paramref name="target"/> na posição dada, tirando-o do pai antigo.</summary>
    private static void EnsureChild(Panel target, Control child, int index)
    {
        if (child.Parent is Panel current && current != target)
            current.Children.Remove(child);
        if (!target.Children.Contains(child))
            target.Children.Insert(Math.Min(index, target.Children.Count), child);
    }

    private void OnContentScrollViewerTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<ScrollBar>("PART_VerticalScrollBar") is not { } scrollBar)
            return;

        scrollBar.PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty || args.Property == BoundsProperty)
                UpdateContentRightMargin(scrollBar);
        };
        UpdateContentRightMargin(scrollBar);
    }

    // A barra de rolagem ocupa espaço próprio quando não recolhe sozinha; o conteúdo deixa esse espaço livre.
    private void UpdateContentRightMargin(ScrollBar scrollBar)
    {
        double scrollBarWidth = scrollBar.IsVisible && !ContentScrollViewer.AllowAutoHide
            ? scrollBar.Bounds.Width
            : 0;
        MainGrid.Margin = new Thickness(
            _contentMargin.Left,
            _contentMargin.Top,
            Math.Max(0, _contentMargin.Right - scrollBarWidth),
            _contentMargin.Bottom);
    }
}
