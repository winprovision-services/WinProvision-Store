// Porte adaptado de UniGetUI.Avalonia.Views.DialogPages.PackageDetailsWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Reescrito sobre os contratos do WinProvision. Mantidos: layout responsivo, texto rico selecionável com links,
// menu do botão de ação, opções de instalação salvas por pacote, download do instalador e carrossel de capturas.
// Não portados: telemetria e a física própria de rolagem por touchpad do carrossel.
using WinProvision.Platform.Localization;
using WinProvision.Gui.Shell;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using WinProvision.Gui.Features.Manual;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Shared.Dialogs;

public partial class PackageDetailsView : UserControl
{
    private const double WideThreshold = 950;

    private enum LayoutMode { Unset, Normal, Wide }

    private readonly PackageDetailsViewModel _vm;
    private readonly PackageDetailsActions _actions;
    private readonly InstallOptionsViewModel _options;
    private readonly LinkTextBlock _basicInfoText = new() { LineSpacing = 6 };
    private readonly LinkTextBlock _detailsText = new() { LineSpacing = 6 };
    private readonly List<Bitmap> _screenshots = [];
    private readonly bool _embedded;
    private readonly double _wideColumnSpacing;
    private CancellationTokenSource? _cts;
    private LayoutMode _layoutMode = LayoutMode.Unset;

    private readonly Grid _mainGrid;
    private readonly StackPanel _leftPanel;
    private readonly StackPanel _rightPanel;
    private readonly StackPanel _screenshotsPanel;
    private readonly StackPanel _detailsPanel;
    private readonly Border _screenshotsBorder;
    private readonly Carousel _carousel;
    private readonly StackPanel _pips;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _mainAction;
    private readonly Expander _optionsExpander;
    private readonly TextBlock _errorText;

    public PackageDetailsView(PackageRow package, PackageDetailsActions actions, bool embedded = false)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(actions);

        AvaloniaXamlLoader.Load(this);

        _actions = actions;
        _embedded = embedded;
        _vm = new PackageDetailsViewModel(package, actions);
        DataContext = _vm;

        _mainGrid = Find<Grid>("MainGrid");
        _leftPanel = Find<StackPanel>("LeftPanel");
        _rightPanel = Find<StackPanel>("RightPanel");
        _screenshotsPanel = Find<StackPanel>("ScreenshotsPanel");
        _detailsPanel = Find<StackPanel>("DetailsPanel");
        _screenshotsBorder = Find<Border>("ScreenshotsBorder");
        _carousel = Find<Carousel>("ScreenshotCarousel");
        _pips = Find<StackPanel>("ScreenshotPips");
        _previous = Find<Button>("PrevScreenshotButton");
        _next = Find<Button>("NextScreenshotButton");
        _mainAction = Find<Button>("MainActionButton");
        _optionsExpander = Find<Expander>("InstallOptionsExpander");
        _errorText = Find<TextBlock>("ErrorText");

        _options = new InstallOptionsViewModel(package, actions.Role switch
        {
            PackageDetailsRole.Update => ManualOperationKind.Update,
            PackageDetailsRole.Uninstall => ManualOperationKind.Uninstall,
            _ => ManualOperationKind.Install,
        });
        _options.CloseRequested += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        if (actions.ShowInstallOptions)
            Find<ContentControl>("InstallOptionsHolder").Content = new InstallOptionsControl { DataContext = _options };
        Find<Border>("InstallOptionsBorder").IsVisible = actions.ShowInstallOptions;
        _mainAction.IsEnabled = actions.RunMainAction is not null;

        _wideColumnSpacing = _mainGrid.ColumnSpacing;
        if (embedded)
            ApplyEmbeddedLayout();

        Find<StackPanel>("BasicInfoPanel").Children.Add(_basicInfoText);
        _detailsPanel.Children.Add(_detailsText);

        _mainAction.Click += (_, _) => _ = RunActionAsync(options => options);
        var variants = Find<Button>("ActionVariantsButton");
        variants.Flyout = BuildActionFlyout();
        variants.IsEnabled = actions.RunMainAction is not null;
        Find<Button>("InstallOptionsSaveButton").Click += (_, e) =>
        {
            e.Handled = true;
            _ = SaveOptionsAsync(collapse: true);
        };
        _previous.Click += (_, _) => ShowScreenshot(_carousel.SelectedIndex - 1);
        _next.Click += (_, _) => ShowScreenshot(_carousel.SelectedIndex + 1);

        _vm.PropertyChanged += OnVmPropertyChanged;
        SizeChanged += (_, _) => ApplyLayoutForCurrentSize();

        RebuildTextBlocks();
    }

    public event EventHandler? CloseRequested;

    public PackageRow Package => _vm.Package;

    public void FocusMainAction() => _mainAction.Focus();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_cts is not null)
            return;

        _cts = new CancellationTokenSource();
        ApplyLayoutForCurrentSize();
        _ = LoadDetailsAsync(_cts.Token);
        _ = LoadMediaAsync(_cts.Token);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private T Find<T>(string name) where T : Control =>
        this.FindControl<T>(name) ?? throw new InvalidOperationException($"Controle '{name}' ausente no XAML.");

    // No painel lateral o cabeçalho é menor, como no original.
    private void ApplyEmbeddedLayout()
    {
        _mainGrid.Margin = new Thickness(16, 12, 16, 16);
        var iconBorder = Find<Border>("TitleIconBorder");
        iconBorder.Width = iconBorder.Height = 64;
        iconBorder.CornerRadius = new CornerRadius(12);
        var icon = Find<Image>("TitleIcon");
        icon.Width = icon.Height = 44;
        icon.Margin = new Thickness(10);
        Find<TextBlock>("TitleText").FontSize = 24;
    }

    // ── Carregamento ─────────────────────────────────────────────────────

    private async Task LoadDetailsAsync(CancellationToken token)
    {
        if (_vm.Details is not null)
            return;

        _vm.IsLoading = true;
        _vm.ErrorMessage = null;
        try
        {
            if (_actions.LoadDetails is null)
                return;

            OperationResult<PackageDetails> result = await _actions.LoadDetails(_vm.Package.Identity, token);
            if (result.IsSuccess && result.Value is not null)
                _vm.Details = result.Value;
            else
                _vm.ErrorMessage = result.Message ?? Localizer.T("Could not get the details of this package.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _vm.ErrorMessage = ex.Message;
        }
        finally
        {
            _vm.IsLoading = false;
        }

        if (_vm.Details?.InstallerUrl is { } url && !token.IsCancellationRequested)
        {
            try
            {
                if (await PackageMediaDatabase.ContentLengthAsync(url, token) is > 0 and var size)
                    _vm.InstallerSize = FormatSize(size);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task LoadMediaAsync(CancellationToken token)
    {
        try
        {
            var identity = _vm.Package.Identity;
            var media = await Task.Run(() => PackageMediaDatabase.FindAsync(identity.ProviderId, identity.PackageId, identity.Source, token), token);

            if (InterfacePreferences.Current.ShowIcons && !_vm.HasPackageIcon && media.IconUrl is not null && await DecodeAsync(media.IconUrl, 224, token) is { } icon)
                _vm.PackageIcon = icon;

            if (_screenshots.Count > 0 || !InterfacePreferences.Current.ShowIllustrations)
                return;

            foreach (var url in media.ScreenshotUrls)
            {
                if (await DecodeAsync(url, 1280, token) is { } screenshot)
                    AddScreenshot(screenshot);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task<Bitmap?> DecodeAsync(string url, int width, CancellationToken token)
    {
        var bytes = await PackageMediaDatabase.DownloadImageAsync(url, token);
        token.ThrowIfCancellationRequested();
        if (bytes is null)
            return null;

        try
        {
            using var stream = new MemoryStream(bytes);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NullReferenceException)
        {
            // Formato que o Skia não decodifica (ex.: SVG).
            return null;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PackageDetailsViewModel.Details)
            or nameof(PackageDetailsViewModel.ErrorMessage)
            or nameof(PackageDetailsViewModel.IsLoading)
            or nameof(PackageDetailsViewModel.InstallerSize))
        {
            RebuildTextBlocks();
        }
    }

    // ── Carrossel ────────────────────────────────────────────────────────

    private void AddScreenshot(Bitmap bitmap)
    {
        _screenshots.Add(bitmap);
        _carousel.Items.Add(new Image { Source = bitmap, Stretch = Stretch.Uniform });

        var index = _screenshots.Count - 1;
        var dot = new Ellipse();
        dot.Classes.Add("pip");
        var pip = new Button { Content = dot };
        pip.Classes.Add("pip");
        Avalonia.Automation.AutomationProperties.SetName(pip, string.Format(Localizer.T("Screenshot {0}"), index + 1));
        pip.Click += (_, _) => ShowScreenshot(index);
        _pips.Children.Add(pip);

        Find<TextBlock>("NoScreenshotsText").IsVisible = false;
        _carousel.IsVisible = true;
        _pips.IsVisible = _previous.IsVisible = _next.IsVisible = true;
        ShowScreenshot(Math.Max(0, _carousel.SelectedIndex));
    }

    private void ShowScreenshot(int index)
    {
        if (_screenshots.Count == 0)
            return;

        index = Math.Clamp(index, 0, _screenshots.Count - 1);
        _carousel.SelectedIndex = index;
        for (var i = 0; i < _pips.Children.Count; i++)
        {
            if (_pips.Children[i] is Button { Content: Ellipse ellipse })
                ellipse.Classes.Set("active", i == index);
        }

        UpdateScreenshotHeight();
    }

    private void UpdateScreenshotHeight()
    {
        var wide = _layoutMode == LayoutMode.Wide;
        var index = _carousel.SelectedIndex;
        if (index < 0 || index >= _screenshots.Count)
        {
            _screenshotsBorder.Height = wide ? 150 : 130;
            return;
        }

        var pixels = _screenshots[index].PixelSize;
        var content = Math.Max(0, Bounds.Width - 48);
        var width = wide ? Math.Max(0, (content - _wideColumnSpacing) / 2) : content;
        if (pixels.Width <= 0 || pixels.Height <= 0 || width <= 0)
            return;

        _screenshotsBorder.Height = Math.Clamp(width * pixels.Height / pixels.Width, 180, wide ? 420 : 560);
    }

    // ── Ação principal, menu e opções ────────────────────────────────────

    private MenuFlyout BuildActionFlyout()
    {
        var provider = _vm.Package.Identity.ProviderId;
        var winget = provider == "winget";
        var uninstall = _vm.Role == PackageDetailsRole.Uninstall;

        var (adminLabel, interactiveLabel, extraLabel) = _vm.Role switch
        {
            PackageDetailsRole.Update => (Localizer.T("Update as administrator"), Localizer.T("Interactive update"), Localizer.T("Skip hash check")),
            PackageDetailsRole.Uninstall => (Localizer.T("Uninstall as administrator"), Localizer.T("Interactive uninstall"), Localizer.T("Uninstall and remove data")),
            _ => (Localizer.T("Install as administrator"), Localizer.T("Interactive installation"), Localizer.T("Skip hash check")),
        };

        MenuItem Item(string header, bool enabled, Func<InstallOptions, InstallOptions> change)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => _ = RunActionAsync(change);
            return item;
        }

        var flyout = new MenuFlyout();
        flyout.Items.Add(Item(adminLabel, winget, options => options with { RunElevated = true }));
        flyout.Items.Add(Item(interactiveLabel, winget || provider == "chocolatey", options => options with { Silent = false }));
        flyout.Items.Add(Item(extraLabel, winget, options => uninstall
            ? options with { RemoveData = true }
            : options with { SkipHashCheck = true }));
        return flyout;
    }

    private async Task RunActionAsync(Func<InstallOptions, InstallOptions> change)
    {
        if (_actions.RunMainAction is null)
            return;

        try
        {
            if (_actions.Confirm is not null && !await _actions.Confirm(this))
                return;

            var options = _actions.ShowInstallOptions ? _options.Effective() : InstallOptionsStore.Load(Package);
            if (_actions.ShowInstallOptions)
                await SaveOptionsAsync(collapse: false);

            // Como no original, a janela fecha já e a operação segue na barra de operações.
            var running = _actions.RunMainAction(change(options));
            CloseRequested?.Invoke(this, EventArgs.Empty);
            await running;
        }
        catch (Exception ex)
        {
            await MessageDialog.ShowAsync(this, _vm.PackageName, ex.Message);
        }
    }

    private async Task SaveOptionsAsync(bool collapse)
    {
        try
        {
            await _options.SaveAsync();
            if (collapse)
                _optionsExpander.IsExpanded = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await MessageDialog.ShowAsync(this, _vm.PackageName, Localizer.T("Could not save the options: ") + ex.Message);
        }
    }

    private async Task DownloadInstallerAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null || _actions.DownloadInstaller is null)
            return;

        if (await PackageFileActions.ChooseDirectoryAsync(top.StorageProvider, Localizer.T("Choose where to save the installer")) is not { } directory)
            return;

        _vm.IsLoading = true;
        OperationResult result;
        try
        {
            result = await _actions.DownloadInstaller(_vm.Package.Identity, directory, CancellationToken.None);
        }
        finally
        {
            _vm.IsLoading = false;
        }

        await MessageDialog.ShowAsync(this, Localizer.T("Download installer"),
            result.Message ?? (result.IsSuccess ? Localizer.T("Download completed.") : result.ErrorCode.ToString()));
    }

    private async Task OpenUriAsync(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
        {
            await launcher.LaunchUriAsync(uri);
        }
    }

    // ── Texto das informações: um bloco selecionável por painel, para que a seleção atravesse linhas e links ─────

    private void RebuildTextBlocks()
    {
        _errorText.Text = _vm.ErrorMessage ?? string.Empty;
        _errorText.IsVisible = !string.IsNullOrEmpty(_vm.ErrorMessage);
        BuildBasicInfoInlines();
        BuildDetailsInlines();
    }

    private string? Pending(string? value) => _vm.IsLoading ? PackageDetailsViewModel.Loading : value;

    private void BuildBasicInfoInlines()
    {
        var text = _basicInfoText;
        var details = _vm.Details;
        text.Clear();

        var description = Pending(details?.Description ?? _vm.Package.Description);
        if (!string.IsNullOrWhiteSpace(description))
        {
            text.AddRun(new Run(description));
            AddSpacer(text);
        }

        AddUrlRow(text, Localizer.T("Homepage"), details?.Homepage);
        AddRow(text, Localizer.T("Publisher"), Pending(details?.Publisher ?? _vm.Package.Publisher));
        AddRow(text, Localizer.T("Author"), Pending(details?.Author));
        AddLicenseRow(text);
        AddRow(text, Localizer.T("Last update"), Pending(details?.ReleaseDate));
        AddRow(text, Localizer.T("Package manager"), _vm.SourceDisplay);
    }

    private void BuildDetailsInlines()
    {
        var text = _detailsText;
        var details = _vm.Details;
        var provider = _vm.Package.Identity.ProviderId;
        text.Clear();

        AddRow(text, Localizer.T("Package ID"), _vm.PackageId);
        AddUrlRow(text, Localizer.T("Manifest"), details?.ManifestUrl);
        AddRow(text, _vm.VersionLabel, _vm.VersionDisplay);

        AddSpacer(text);

        AddRow(text, Localizer.T("Installer type"), Pending(details?.InstallerType));
        AddUrlRow(text, Localizer.T("Installer URL"), details?.InstallerUrl);
        AddRow(text, provider == "chocolatey" ? Localizer.T("Installer SHA512") : Localizer.T("Installer SHA256"), Pending(details?.InstallerSha256));

        text.StartLine();
        if (_actions.DownloadInstaller is not null && provider == "winget" && details?.InstallerUrl is not null)
        {
            text.AddLink(Localizer.T("Download installer"), null, () => _ = DownloadInstallerAsync(), LinkBrush, FontWeight.SemiBold);
            if (_vm.InstallerSize is { } size)
                text.AddRun(new Run($" ({size})"));
        }
        else
        {
            text.AddRun(NotAvailableRun(Localizer.T("Installer not available")));
        }

        AddSpacer(text);

        text.StartLine();
        text.AddRun(new Run(Localizer.T("Dependencies:")) { FontWeight = FontWeight.Bold });
        if (details is { Dependencies.Count: > 0 })
        {
            foreach (var dependency in details.Dependencies)
            {
                text.StartLine();
                text.AddRun(new Run("  • " + dependency));
            }
        }
        else
        {
            var note = _vm.IsLoading ? PackageDetailsViewModel.Loading
                : details is not null && provider == "winget" ? Localizer.T("No dependencies specified")
                : PackageDetailsViewModel.NotAvailable;
            text.StartLine();
            text.AddRun(NotAvailableRun("  " + note));
        }

        AddSpacer(text);

        text.StartLine();
        text.AddRun(new Run(Localizer.T("Release notes:")) { FontWeight = FontWeight.Bold });
        text.StartLine();
        text.AddRun(Pending(details?.ReleaseNotes) is { Length: > 0 } notes ? new Run(notes) : NotAvailableRun());
        AddSpacer(text);
        AddUrlRow(text, Localizer.T("Release notes URL"), details?.ReleaseNotesUrl);
    }

    private void AddLicenseRow(LinkTextBlock text)
    {
        var name = _vm.Details?.License;
        var url = _vm.Details?.LicenseUrl;
        if (url is null)
        {
            AddRow(text, Localizer.T("License"), Pending(name));
            return;
        }

        text.StartLine();
        text.AddRun(new Run(Localizer.T("License: ")) { FontWeight = FontWeight.Bold });
        if (!string.IsNullOrWhiteSpace(name))
            text.AddRun(new Run(name + " "));
        text.AddLink(url, url, () => _ = OpenUriAsync(url), LinkBrush);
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
        if (string.IsNullOrWhiteSpace(value))
            text.AddRun(NotAvailableRun());
        else
            text.AddRun(new Run(value));
    }

    private void AddUrlRow(LinkTextBlock text, string label, string? url)
    {
        if (url is null)
        {
            AddRow(text, label, Pending(null));
            return;
        }

        text.StartLine();
        text.AddRun(new Run(label + ": ") { FontWeight = FontWeight.Bold });
        text.AddLink(url, url, () => _ = OpenUriAsync(url), LinkBrush);
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1 << 20
            ? (bytes / (double)(1 << 20)).ToString("0.##", CultureInfo.CurrentCulture) + " MB"
            : (bytes / 1024d).ToString("0.##", CultureInfo.CurrentCulture) + " KB";

    private IBrush LinkBrush =>
        this.TryFindResource("HyperlinkForeground", ActualThemeVariant, out var res) && res is IBrush brush
            ? brush
            : this.TryFindResource("AccentFillColorDefaultBrush", ActualThemeVariant, out var accent) && accent is IBrush accentBrush
                ? accentBrush
                : new SolidColorBrush(Color.FromArgb(255, 0, 95, 184));

    // ── Layout responsivo ────────────────────────────────────────────────

    private void ApplyLayoutForCurrentSize()
    {
        var mode = !_embedded && Bounds.Width >= WideThreshold ? LayoutMode.Wide : LayoutMode.Normal;
        if (mode != _layoutMode)
        {
            _layoutMode = mode;
            if (mode == LayoutMode.Wide)
            {
                // Duas colunas: capturas e detalhes ficam na coluna direita.
                EnsureChild(_rightPanel, _screenshotsPanel, 0);
                EnsureChild(_rightPanel, _detailsPanel, 1);
                _rightPanel.IsVisible = true;
                _mainGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
                _mainGrid.ColumnSpacing = _wideColumnSpacing;
            }
            else
            {
                // Uma coluna: capturas e detalhes descem para a coluna esquerda, após as opções de instalação.
                EnsureChild(_leftPanel, _screenshotsPanel, _leftPanel.Children.Count);
                EnsureChild(_leftPanel, _detailsPanel, _leftPanel.Children.Count);
                _rightPanel.IsVisible = false;
                _mainGrid.ColumnDefinitions[1].Width = new GridLength(0);
                _mainGrid.ColumnSpacing = 0;
            }
        }

        UpdateScreenshotHeight();
    }

    /// <summary>Move <paramref name="child"/> para <paramref name="target"/> na posição dada, tirando-o do pai antigo.</summary>
    private static void EnsureChild(Panel target, Control child, int index)
    {
        if (child.Parent is Panel current && current != target)
            current.Children.Remove(child);
        if (!target.Children.Contains(child))
            target.Children.Insert(Math.Min(index, target.Children.Count), child);
    }
}
