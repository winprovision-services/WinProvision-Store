using System.Text.Json;
using System.Collections.ObjectModel;
using System.Globalization;
using Windows.UI;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;
using WinProvision.Core.Models.Provisioning;
using WinProvision.Core.Services;
using WinProvision.Copy;
using WinProvision.Copy.Composition;
using WinProvision.Store.Services;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class ProvisioningViewModel : ObservableObject
{
    private readonly CollectionsViewModel _collections;
    private readonly IPresentationService _presentation;
    private readonly ProvisioningWallpaperCatalogService _wallpaperCatalog;
    private readonly ICopyProvider _copy;
    private readonly Describe _describe;
    private bool _wallpaperCatalogLoaded;

    [ObservableProperty] public partial string ProfileName { get; set; } = string.Empty;
    [ObservableProperty] public partial string Creator { get; set; } = string.Empty;
    [ObservableProperty] public partial string MachineName { get; set; } = string.Empty;
    [ObservableProperty] public partial string WallpaperFileName { get; private set; } = string.Empty;
    [ObservableProperty] public partial Microsoft.UI.Xaml.Media.ImageSource? WallpaperPreview { get; private set; }
    [ObservableProperty] public partial bool HasWallpaper { get; private set; }
    [ObservableProperty] public partial bool IsWallpaperPickerExpanded { get; set; }
    [ObservableProperty] public partial bool IsLoadingWallpaperCatalog { get; private set; }
    [ObservableProperty] public partial string WallpaperCatalogStatusText { get; private set; } = string.Empty;
    [ObservableProperty] public partial string WallpaperCatalogEmptySubtitle { get; private set; } = string.Empty;
    public ObservableCollection<ProvisioningWallpaperOption> WallpaperOptions { get; } = [];
    [ObservableProperty] public partial string AccentColor { get; set; } = "#0078D4";
    [ObservableProperty] public partial Color AccentColorValue { get; set; } = Color.FromArgb(255, 0, 120, 212);
    [ObservableProperty] public partial Choice<SystemThemeMode?>? SelectedSystemTheme { get; set; }
    [ObservableProperty] public partial Choice<SystemThemeMode?>? SelectedAppsTheme { get; set; }
    [ObservableProperty] public partial Choice<AccentColorMode?>? SelectedAccentMode { get; set; }
    [ObservableProperty] public partial Choice<TaskbarAlignmentMode?>? SelectedTaskbarAlignment { get; set; }
    [ObservableProperty] public partial Choice<TaskbarSearchBoxMode?>? SelectedTaskbarSearch { get; set; }
    [ObservableProperty] public partial Choice<PowerPlanMode?>? SelectedPowerPlan { get; set; }
    [ObservableProperty] public partial Choice<bool?>? SelectedTaskbarAutoHide { get; set; }
    [ObservableProperty] public partial Choice<bool?>? SelectedShowFileExtensions { get; set; }
    [ObservableProperty] public partial Choice<bool?>? SelectedShowHiddenFiles { get; set; }
    [ObservableProperty] public partial Choice<bool?>? SelectedOpenExplorerToThisPc { get; set; }
    [ObservableProperty] public partial Choice<bool?>? SelectedEnableAutomaticTime { get; set; }
    [ObservableProperty] public partial Choice<bool?>? SelectedEnableAutomaticTimeZone { get; set; }
    [ObservableProperty] public partial string StatusText { get; private set; } = string.Empty;
    [ObservableProperty] public partial string PageTitle { get; private set; } = string.Empty;
    [ObservableProperty] public partial string SaveActionLabel { get; private set; } = string.Empty;
    [ObservableProperty] public partial string ImportActionLabel { get; private set; } = string.Empty;
    [ObservableProperty] public partial string ExportActionLabel { get; private set; } = string.Empty;
    [ObservableProperty] public partial PreviewSurface OpenPreviewSurface { get; private set; }
    public bool IsPreviewStartOpen => OpenPreviewSurface == PreviewSurface.Start;
    public bool IsPreviewSearchOpen => OpenPreviewSurface == PreviewSurface.Search;
    public bool IsPreviewQuickSettingsOpen => OpenPreviewSurface == PreviewSurface.QuickSettings;
    public bool IsPreviewNotificationsOpen => OpenPreviewSurface == PreviewSurface.Notifications;
    public bool IsPreviewWidgetsOpen => OpenPreviewSurface == PreviewSurface.Widgets;
    public bool IsCustomAccentSelected => SelectedAccentMode?.Value == AccentColorMode.Personalizado;

    public List<Choice<SystemThemeMode?>> ThemeOptions { get; private set; } = [];
    public List<Choice<AccentColorMode?>> AccentOptions { get; private set; } = [];
    public List<Choice<TaskbarAlignmentMode?>> AlignmentOptions { get; private set; } = [];
    public List<Choice<TaskbarSearchBoxMode?>> SearchOptions { get; private set; } = [];
    public List<Choice<PowerPlanMode?>> PowerOptions { get; private set; } = [];
    public List<Choice<bool?>> BooleanOptions { get; private set; } = [];

    public string PageSubtitle => Copy("ui.subtitle");
    public string ProfileSection => Copy("ui.profile");
    public string IdentificationHeader => Copy("ui.identification");
    public string ProfileNameLabel => Copy("ui.profileName");
    public string ProfileNamePlaceholder => Copy("ui.profileNamePlaceholder");
    public string CreatorLabel => Copy("ui.creator");
    public string OptionalPlaceholder => Copy("ui.optional");
    public string DeviceNameLabel => Copy("ui.deviceName");
    public string DeviceNamePlaceholder => Copy("ui.deviceNamePlaceholder");
    public string CustomizationSection => Copy("ui.customization");
    public string AppearanceHeader => Copy("ui.appearance");
    public string SystemThemeLabel => Copy("ui.systemTheme");
    public string AppsThemeLabel => Copy("ui.appsTheme");
    public string AccentColorLabel => Copy("ui.accentColor");
    public string CustomAccentLabel => Copy("ui.customAccent");
    public string TaskbarAlignmentLabel => Copy("ui.taskbarAlignment");
    public string TaskbarSearchLabel => Copy("ui.taskbarSearch");
    public string TaskbarAutoHideLabel => Copy("ui.taskbarAutoHide");
    public string WallpaperLabel => Copy("ui.wallpaper");
    public string ImagesAvailableLabel => Copy("ui.imagesAvailable");
    public string ChooseLocalImageLabel => Copy("ui.chooseLocalImage");
    public string SystemExplorerHeader => Copy("ui.systemExplorer");
    public string PowerPlanLabel => Copy("ui.powerPlan");
    public string FileExtensionsLabel => Copy("ui.fileExtensions");
    public string HiddenFilesLabel => Copy("ui.hiddenFiles");
    public string OpenThisPcLabel => Copy("ui.openThisPc");
    public string DesktopPreviewLabel => Copy("ui.desktopPreview");
    public string PreviewComputer => Copy("preview.computer");
    public string PreviewRecycleBin => Copy("preview.recycleBin");
    public string PreviewFiles => Copy("preview.files");
    public string PreviewSearchStart => Copy("preview.searchStart");
    public string PreviewPinned => Copy("preview.pinned");
    public string PreviewAllApps => Copy("preview.allApps");
    public string PreviewEmail => Copy("preview.email");
    public string PreviewPhotos => Copy("preview.photos");
    public string PreviewSettingsShort => Copy("preview.settingsShort");
    public string PreviewExplorer => Copy("preview.explorer");
    public string PreviewCalendar => Copy("preview.calendar");
    public string PreviewSecurity => Copy("preview.security");
    public string PreviewRecommended => Copy("preview.recommended");
    public string PreviewMore => Copy("preview.more");
    public string PreviewRecentDocument => Copy("preview.recentDocument");
    public string PreviewRecent => Copy("preview.recent");
    public string PreviewFileExplorer => Copy("preview.fileExplorer");
    public string PreviewApplication => Copy("preview.application");
    public string PreviewDownloads => Copy("preview.downloads");
    public string PreviewRecentSheet => Copy("preview.recentSheet");
    public string PreviewUser => Copy("preview.user");
    public string PreviewSearchPlaceholder => Copy("preview.searchPlaceholder");
    public string PreviewSearchTabs => Copy("preview.searchTabs");
    public string PreviewTopApps => Copy("preview.topApps");
    public string PreviewQuickSettings => Copy("preview.quickSettings");
    public string PreviewConnectivity => Copy("preview.connectivity");
    public string PreviewBrightness => Copy("preview.brightness");
    public string PreviewVolume => Copy("preview.volume");
    public string PreviewPower => Copy("preview.power");
    public string PreviewNotifications => Copy("preview.notifications");
    public string PreviewNoNotifications => Copy("preview.noNotifications");
    public string PreviewCalendarDate => FormatCalendarDate();
    public string PreviewWeekdays => FormatWeekdays();
    public string PreviewCalendarFirstWeek => FormatCalendarDays(18, 24);
    public string PreviewCalendarSecondWeek => FormatCalendarDays(25, 31);
    public string PreviewWeather => Copy("preview.weather");
    public string PreviewCity => Copy("preview.city");
    public string PreviewAgenda => Copy("preview.agenda");
    public string PreviewNoEvents => Copy("preview.noEvents");
    public string PreviewNews => Copy("preview.news");
    public string PreviewSearchButton => Copy("preview.searchButton");
    public string PreviewTaskView => Copy("preview.taskView");
    public string PreviewHiddenTaskbar => Copy("preview.hiddenTaskbar");
    public string PreviewSystemTray => Copy("preview.systemTray");
    public string PreviewSearch => Copy("preview.search");
    public string PreviewOpenStart => Copy("preview.openStart");
    public string PreviewOpenSearch => Copy("preview.openSearch");
    public string PreviewOpenHiddenIcons => Copy("preview.openHiddenIcons");
    public string PreviewOpenNotifications => Copy("preview.openNotifications");
    public string PreviewWidgets => Copy("preview.widgets");

    public IRelayCommand SaveCommand { get; }
    public IAsyncRelayCommand ImportCommand { get; }
    public IAsyncRelayCommand ExportCommand { get; }
    public IAsyncRelayCommand SelectWallpaperCommand { get; }
    public IAsyncRelayCommand LoadWallpaperOptionsCommand { get; }
    public IAsyncRelayCommand<ProvisioningWallpaperOption> SelectCatalogWallpaperCommand { get; }
    public IRelayCommand ClearWallpaperCommand { get; }
    public IRelayCommand PreviewStartCommand { get; }
    public IRelayCommand PreviewSearchCommand { get; }
    public IRelayCommand PreviewQuickSettingsCommand { get; }
    public IRelayCommand PreviewNotificationsCommand { get; }
    public IRelayCommand PreviewWidgetsCommand { get; }
    public IRelayCommand ClosePreviewSurfaceCommand { get; }

    public ProvisioningViewModel(CollectionsViewModel collections, IPresentationService presentation, ProvisioningWallpaperCatalogService wallpaperCatalog, ICopyProvider copy, Describe describe)
    {
        _collections = collections;
        _presentation = presentation;
        _wallpaperCatalog = wallpaperCatalog;
        _copy = copy;
        _describe = describe;
        _copy.Changed += CopyProvider_Changed;
        UpdateCopy();
        WallpaperOptions.Add(new ProvisioningWallpaperOption("local", Copy("ui.chooseLocalImage"), string.Empty, 0, null, true));
        SaveCommand = new RelayCommand(Save);
        ImportCommand = new AsyncRelayCommand(ImportAsync);
        ExportCommand = new AsyncRelayCommand(ExportAsync);
        SelectWallpaperCommand = new AsyncRelayCommand(SelectWallpaperAsync);
        LoadWallpaperOptionsCommand = new AsyncRelayCommand(LoadWallpaperOptionsAsync);
        SelectCatalogWallpaperCommand = new AsyncRelayCommand<ProvisioningWallpaperOption>(SelectCatalogWallpaperAsync);
        ClearWallpaperCommand = new RelayCommand(ClearWallpaper);
        PreviewStartCommand = new RelayCommand(() => TogglePreviewSurface(PreviewSurface.Start));
        PreviewSearchCommand = new RelayCommand(() => TogglePreviewSurface(PreviewSurface.Search));
        PreviewQuickSettingsCommand = new RelayCommand(() => TogglePreviewSurface(PreviewSurface.QuickSettings));
        PreviewNotificationsCommand = new RelayCommand(() => TogglePreviewSurface(PreviewSurface.Notifications));
        PreviewWidgetsCommand = new RelayCommand(() => TogglePreviewSurface(PreviewSurface.Widgets));
        ClosePreviewSurfaceCommand = new RelayCommand(() => OpenPreviewSurface = PreviewSurface.None);
        SelectedSystemTheme = ThemeOptions[0]; SelectedAppsTheme = ThemeOptions[0];
        SelectedAccentMode = AccentOptions[0]; SelectedTaskbarAlignment = AlignmentOptions[0];
        SelectedTaskbarSearch = SearchOptions[0]; SelectedPowerPlan = PowerOptions[0];
        SelectedTaskbarAutoHide = BooleanOptions[0]; SelectedShowFileExtensions = BooleanOptions[0];
        SelectedShowHiddenFiles = BooleanOptions[0]; SelectedOpenExplorerToThisPc = BooleanOptions[0];
        SelectedEnableAutomaticTime = BooleanOptions[0]; SelectedEnableAutomaticTimeZone = BooleanOptions[0];
        Load(_collections.CreateProvisioningProfile().Provisioning);
    }

    private string Copy(string key, params CopyArgument[] arguments) => _copy.Get(new($"provisioning.{key}"), arguments);

    private string FormatCalendarDays(int first, int last)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(_copy.Language);
        return string.Join("   ", Enumerable.Range(first, last - first + 1).Select(day => day.ToString(culture)));
    }

    private string FormatCalendarDate()
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(_copy.Language);
        DateTime date = new(2020, 10, 22);
        string weekday = culture.DateTimeFormat.GetDayName(date.DayOfWeek);
        return $"{weekday}, {date.ToString("d MMMM", culture)}";
    }

    private string FormatWeekdays()
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(_copy.Language);
        return string.Join(" · ", culture.DateTimeFormat.AbbreviatedDayNames
            .Select(name => name[..1].ToUpper(culture)));
    }

    private void CopyProvider_Changed(object? sender, EventArgs e) => UpdateCopy();

    private void UpdateCopy()
    {
        PageTitle = Copy("title");
        SaveActionLabel = Copy("action.save");
        ImportActionLabel = Copy("action.import");
        ExportActionLabel = Copy("action.export");
        WallpaperCatalogStatusText = Copy("status.catalogPrompt");
        WallpaperCatalogEmptySubtitle = string.Empty;
        if (string.IsNullOrWhiteSpace(StatusText)) StatusText = Copy("status.ready");
        if (string.IsNullOrWhiteSpace(ProfileName)) ProfileName = Copy("default.profileName");
        if (string.IsNullOrWhiteSpace(WallpaperFileName)) WallpaperFileName = Copy("status.noImage");
        foreach (ProvisioningWallpaperOption option in WallpaperOptions.Where(item => item.IsLocalChoice))
            option.UpdateLocalChoiceLabel(Copy("ui.chooseLocalImage"));
        UpdateChoiceOptions();
        foreach (string property in new[] { nameof(PageSubtitle), nameof(ProfileSection), nameof(IdentificationHeader), nameof(ProfileNameLabel), nameof(ProfileNamePlaceholder), nameof(CreatorLabel), nameof(OptionalPlaceholder), nameof(DeviceNameLabel), nameof(DeviceNamePlaceholder), nameof(CustomizationSection), nameof(AppearanceHeader), nameof(SystemThemeLabel), nameof(AppsThemeLabel), nameof(AccentColorLabel), nameof(CustomAccentLabel), nameof(TaskbarAlignmentLabel), nameof(TaskbarSearchLabel), nameof(TaskbarAutoHideLabel), nameof(WallpaperLabel), nameof(ImagesAvailableLabel), nameof(ChooseLocalImageLabel), nameof(SystemExplorerHeader), nameof(PowerPlanLabel), nameof(FileExtensionsLabel), nameof(HiddenFilesLabel), nameof(OpenThisPcLabel), nameof(DesktopPreviewLabel), nameof(PreviewComputer), nameof(PreviewRecycleBin), nameof(PreviewFiles), nameof(PreviewSearchStart), nameof(PreviewPinned), nameof(PreviewAllApps), nameof(PreviewEmail), nameof(PreviewPhotos), nameof(PreviewSettingsShort), nameof(PreviewExplorer), nameof(PreviewCalendar), nameof(PreviewSecurity), nameof(PreviewRecommended), nameof(PreviewMore), nameof(PreviewRecentDocument), nameof(PreviewRecent), nameof(PreviewFileExplorer), nameof(PreviewApplication), nameof(PreviewDownloads), nameof(PreviewRecentSheet), nameof(PreviewUser), nameof(PreviewSearchPlaceholder), nameof(PreviewSearchTabs), nameof(PreviewTopApps), nameof(PreviewQuickSettings), nameof(PreviewConnectivity), nameof(PreviewBrightness), nameof(PreviewVolume), nameof(PreviewPower), nameof(PreviewNotifications), nameof(PreviewNoNotifications), nameof(PreviewCalendarDate), nameof(PreviewWeekdays), nameof(PreviewCalendarFirstWeek), nameof(PreviewCalendarSecondWeek), nameof(PreviewWeather), nameof(PreviewCity), nameof(PreviewAgenda), nameof(PreviewNoEvents), nameof(PreviewNews), nameof(PreviewSearchButton), nameof(PreviewTaskView), nameof(PreviewHiddenTaskbar), nameof(PreviewSystemTray), nameof(PreviewSearch), nameof(PreviewOpenStart), nameof(PreviewOpenSearch), nameof(PreviewOpenHiddenIcons), nameof(PreviewOpenNotifications), nameof(PreviewWidgets) })
            OnPropertyChanged(property);
        OnPropertyChanged(nameof(ThemeOptions)); OnPropertyChanged(nameof(AccentOptions));
        OnPropertyChanged(nameof(AlignmentOptions)); OnPropertyChanged(nameof(SearchOptions));
        OnPropertyChanged(nameof(PowerOptions)); OnPropertyChanged(nameof(BooleanOptions));
    }

    private void UpdateChoiceOptions()
    {
        var system = SelectedSystemTheme?.Value;
        var apps = SelectedAppsTheme?.Value;
        var accent = SelectedAccentMode?.Value;
        var alignment = SelectedTaskbarAlignment?.Value;
        var search = SelectedTaskbarSearch?.Value;
        var power = SelectedPowerPlan?.Value;
        var autoHide = SelectedTaskbarAutoHide?.Value;
        var extensions = SelectedShowFileExtensions?.Value;
        var hidden = SelectedShowHiddenFiles?.Value;
        var thisPc = SelectedOpenExplorerToThisPc?.Value;
        var automaticTime = SelectedEnableAutomaticTime?.Value;
        var automaticZone = SelectedEnableAutomaticTimeZone?.Value;
        string choice(string key) => Copy($"ui.choice.{key}");
        ThemeOptions = [new(choice("noChange"), null), new(choice("light"), SystemThemeMode.Claro), new(choice("dark"), SystemThemeMode.Escuro)];
        AccentOptions = [new(choice("noChange"), null), new(choice("automatic"), AccentColorMode.Automatico), new(choice("custom"), AccentColorMode.Personalizado)];
        AlignmentOptions = [new(choice("noChange"), null), new(choice("left"), TaskbarAlignmentMode.Esquerda), new(choice("center"), TaskbarAlignmentMode.Centro)];
        SearchOptions = [new(choice("noChange"), null), new(choice("hidden"), TaskbarSearchBoxMode.Oculta), new(choice("iconOnly"), TaskbarSearchBoxMode.ApenasIcone), new(choice("fullBox"), TaskbarSearchBoxMode.CaixaCompleta)];
        PowerOptions = [new(choice("noChange"), null), new(choice("saveEnergy"), PowerPlanMode.Economia), new(choice("balanced"), PowerPlanMode.Equilibrado), new(choice("highPerformance"), PowerPlanMode.AltoDesempenho)];
        BooleanOptions = [new(choice("noChange"), null), new(choice("yes"), true), new(choice("no"), false)];
        SelectedSystemTheme = ThemeOptions.FirstOrDefault(option => EqualityComparer<SystemThemeMode?>.Default.Equals(option.Value, system)) ?? ThemeOptions[0];
        SelectedAppsTheme = ThemeOptions.FirstOrDefault(option => EqualityComparer<SystemThemeMode?>.Default.Equals(option.Value, apps)) ?? ThemeOptions[0];
        SelectedAccentMode = AccentOptions.FirstOrDefault(option => EqualityComparer<AccentColorMode?>.Default.Equals(option.Value, accent)) ?? AccentOptions[0];
        SelectedTaskbarAlignment = AlignmentOptions.FirstOrDefault(option => EqualityComparer<TaskbarAlignmentMode?>.Default.Equals(option.Value, alignment)) ?? AlignmentOptions[0];
        SelectedTaskbarSearch = SearchOptions.FirstOrDefault(option => EqualityComparer<TaskbarSearchBoxMode?>.Default.Equals(option.Value, search)) ?? SearchOptions[0];
        SelectedPowerPlan = PowerOptions.FirstOrDefault(option => EqualityComparer<PowerPlanMode?>.Default.Equals(option.Value, power)) ?? PowerOptions[0];
        SelectedTaskbarAutoHide = BooleanOptions.FirstOrDefault(option => option.Value == autoHide) ?? BooleanOptions[0];
        SelectedShowFileExtensions = BooleanOptions.FirstOrDefault(option => option.Value == extensions) ?? BooleanOptions[0];
        SelectedShowHiddenFiles = BooleanOptions.FirstOrDefault(option => option.Value == hidden) ?? BooleanOptions[0];
        SelectedOpenExplorerToThisPc = BooleanOptions.FirstOrDefault(option => option.Value == thisPc) ?? BooleanOptions[0];
        SelectedEnableAutomaticTime = BooleanOptions.FirstOrDefault(option => option.Value == automaticTime) ?? BooleanOptions[0];
        SelectedEnableAutomaticTimeZone = BooleanOptions.FirstOrDefault(option => option.Value == automaticZone) ?? BooleanOptions[0];
        OnPropertyChanged(nameof(ThemeOptions)); OnPropertyChanged(nameof(AccentOptions));
        OnPropertyChanged(nameof(AlignmentOptions)); OnPropertyChanged(nameof(SearchOptions));
        OnPropertyChanged(nameof(PowerOptions)); OnPropertyChanged(nameof(BooleanOptions));
    }

    private async Task LoadWallpaperOptionsAsync(CancellationToken token)
    {
        if (_wallpaperCatalogLoaded || IsLoadingWallpaperCatalog) return;
        IsLoadingWallpaperCatalog = true;
        WallpaperCatalogStatusText = Copy("status.catalogLoading");
        WallpaperCatalogEmptySubtitle = string.Empty;
        try
        {
            var entries = await _wallpaperCatalog.GetWallpapersAsync(token);
            token.ThrowIfCancellationRequested();
            WallpaperOptions.Clear();
            WallpaperOptions.Add(new ProvisioningWallpaperOption("local", Copy("ui.chooseLocalImage"), string.Empty, 0, null, true));
            foreach (var entry in entries)
                WallpaperOptions.Add(new ProvisioningWallpaperOption(entry.Id, entry.FileName, entry.Url, entry.SizeBytes, entry.ETag));
            _wallpaperCatalogLoaded = true;
            SyncSelectedWallpaperOption();
            if (entries.Count == 0)
            {
                EmptyStateDescription empty = _describe.EmptyState("provisioning.wallpapers");
                WallpaperCatalogStatusText = empty.Title;
                WallpaperCatalogEmptySubtitle = empty.Subtitle ?? string.Empty;
            }
            else
                WallpaperCatalogStatusText = _copy.Plural(new("provisioning.status.wallpapers"), entries.Count);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Provisioning.LoadWallpaperCatalog");
            WallpaperCatalogStatusText = Copy("status.catalogFailed");
            WallpaperCatalogEmptySubtitle = string.Empty;
        }
        finally { IsLoadingWallpaperCatalog = false; }
    }

    partial void OnIsWallpaperPickerExpandedChanged(bool value)
    {
        if (value)
            LoadWallpaperOptionsCommand.Execute(null);
    }

    private async Task SelectCatalogWallpaperAsync(ProvisioningWallpaperOption? option, CancellationToken token)
    {
        if (option is null) return;
        WallpaperCatalogStatusText = Copy("status.downloadingImage");
        try
        {
            var descriptor = new ProvisioningWallpaperDescriptor(option.Id, option.FileName, option.Url, option.SizeBytes, option.ETag);
            byte[] bytes = await _wallpaperCatalog.DownloadWallpaperAsync(descriptor, token);
            token.ThrowIfCancellationRequested();
            using var encodedStream = new MemoryStream(bytes, writable: false);
            using var stream = encodedStream.AsRandomAccessStream();
            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            await bitmap.SetSourceAsync(stream).AsTask(token);
            token.ThrowIfCancellationRequested();
            _wallpaperBase64 = Convert.ToBase64String(bytes);
            WallpaperFileName = option.FileName;
            WallpaperPreview = bitmap;
            HasWallpaper = true;
            SyncSelectedWallpaperOption();
            StatusText = Copy("status.imageAdded");
            WallpaperCatalogStatusText = Copy("status.imageSelected");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Provisioning.SelectCatalogWallpaper");
            WallpaperCatalogStatusText = Copy("status.imageFailed");
        }
    }

    private void SyncSelectedWallpaperOption()
    {
        foreach (var option in WallpaperOptions)
            option.IsSelected = HasWallpaper && option.FileName.Equals(WallpaperFileName, StringComparison.OrdinalIgnoreCase);
    }

    partial void OnWallpaperFileNameChanged(string value) => SyncSelectedWallpaperOption();
    partial void OnHasWallpaperChanged(bool value) => SyncSelectedWallpaperOption();

    private void TogglePreviewSurface(PreviewSurface surface) =>
        OpenPreviewSurface = OpenPreviewSurface == surface ? PreviewSurface.None : surface;

    partial void OnOpenPreviewSurfaceChanged(PreviewSurface value)
    {
        OnPropertyChanged(nameof(IsPreviewStartOpen));
        OnPropertyChanged(nameof(IsPreviewSearchOpen));
        OnPropertyChanged(nameof(IsPreviewQuickSettingsOpen));
        OnPropertyChanged(nameof(IsPreviewNotificationsOpen));
        OnPropertyChanged(nameof(IsPreviewWidgetsOpen));
    }

    partial void OnSelectedAccentModeChanged(Choice<AccentColorMode?>? value) =>
        OnPropertyChanged(nameof(IsCustomAccentSelected));

    partial void OnAccentColorChanged(string value)
    {
        if (TryParseAccentColor(value, out Color color) && AccentColorValue != color)
            AccentColorValue = color;
    }

    partial void OnAccentColorValueChanged(Color value)
    {
        string hex = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
        if (!AccentColor.Equals(hex, StringComparison.OrdinalIgnoreCase))
            AccentColor = hex;
    }

    private static bool TryParseAccentColor(string? value, out Color color)
    {
        color = Color.FromArgb(255, 0, 120, 212);
        return value is { Length: 7 } && value[0] == '#'
            && uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb)
            && AssignColor(rgb, out color);
    }

    private static bool AssignColor(uint rgb, out Color color)
    {
        color = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private void Load(ProvisioningManifest? manifest)
    {
        if (manifest is null) return;
        ProfileName = manifest.Name ?? Copy("default.profileName");
        Creator = manifest.Creator ?? string.Empty;
        MachineName = manifest.MachineName ?? string.Empty;
        WallpaperFileName = manifest.WallpaperFileName ?? Copy("status.noImage");
        _wallpaperBase64 = manifest.WallpaperImageBase64;
        WallpaperPreview = !string.IsNullOrWhiteSpace(manifest.WallpaperImageBase64)
            ? DecodeWallpaper(manifest.WallpaperImageBase64) : null;
        HasWallpaper = WallpaperPreview is not null;
        AccentColor = manifest.AccentColor ?? "#0078D4";
        Select(ThemeOptions, manifest.SystemTheme ?? manifest.Theme, value => SelectedSystemTheme = value);
        Select(ThemeOptions, manifest.AppsTheme ?? manifest.Theme, value => SelectedAppsTheme = value);
        Select(AccentOptions, manifest.AccentColorMode, value => SelectedAccentMode = value);
        Select(AlignmentOptions, manifest.TaskbarAlignment, value => SelectedTaskbarAlignment = value);
        Select(SearchOptions, manifest.TaskbarSearchBox, value => SelectedTaskbarSearch = value);
        Select(PowerOptions, manifest.PowerPlan, value => SelectedPowerPlan = value);
        Select(BooleanOptions, manifest.TaskbarAutoHide, value => SelectedTaskbarAutoHide = value);
        Select(BooleanOptions, manifest.ShowFileExtensions, value => SelectedShowFileExtensions = value);
        Select(BooleanOptions, manifest.ShowHiddenFiles, value => SelectedShowHiddenFiles = value);
        Select(BooleanOptions, manifest.OpenExplorerToThisPc, value => SelectedOpenExplorerToThisPc = value);
        Select(BooleanOptions, manifest.EnableAutomaticTime, value => SelectedEnableAutomaticTime = value);
        Select(BooleanOptions, manifest.EnableAutomaticTimeZone, value => SelectedEnableAutomaticTimeZone = value);
    }

    private static void Select<T>(IEnumerable<Choice<T>> choices, T? value, Action<Choice<T>> set)
    {
        Choice<T>? choice = choices.FirstOrDefault(candidate => EqualityComparer<T?>.Default.Equals(candidate.Value, value));
        if (choice is not null) set(choice);
    }

    private async Task SelectWallpaperAsync(CancellationToken token)
    {
        try
        {
            string? path = await _presentation.PickImageAsync();
            if (path is null) return;
            await LoadWallpaperFromFileAsync(path, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "Provisioning.SelectWallpaper"); StatusText = Copy("status.imageFailed"); }
    }

    internal async Task LoadWallpaperFromFileAsync(string path, CancellationToken token)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > 25L * 1024 * 1024) { StatusText = Copy("status.imageTooLarge"); return; }
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".jpg" or ".jpeg" or ".png")) { StatusText = Copy("status.imageFormat"); return; }
            byte[] bytes = await File.ReadAllBytesAsync(path, token);
            token.ThrowIfCancellationRequested();
            string base64 = Convert.ToBase64String(bytes);
            var preview = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            using (var imageStream = File.OpenRead(path))
                await preview.SetSourceAsync(imageStream.AsRandomAccessStream()).AsTask(token);
            _wallpaperBase64 = base64;
            WallpaperFileName = Path.GetFileName(path);
            WallpaperPreview = preview;
            HasWallpaper = true;
            StatusText = Copy("status.imageAdded");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "Provisioning.SelectWallpaper"); StatusText = Copy("status.imageFailed"); }
    }

    private string? _wallpaperBase64;

    private static Microsoft.UI.Xaml.Media.ImageSource? DecodeWallpaper(string base64)
    {
        try
        {
            byte[] bytes = Convert.FromBase64String(base64);
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var writer = new Windows.Storage.Streams.DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                writer.StoreAsync().AsTask().GetAwaiter().GetResult();
                writer.FlushAsync().AsTask().GetAwaiter().GetResult();
            }
            stream.Seek(0);
            var bitmap = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
            bitmap.SetSource(stream);
            return bitmap;
        }
        catch (Exception exception) when (exception is FormatException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private void ClearWallpaper()
    {
        _wallpaperBase64 = null;
        WallpaperFileName = Copy("status.noImage");
        WallpaperPreview = null;
        HasWallpaper = false;
        StatusText = Copy("status.imageRemoved");
    }

    internal void SetWallpaperForValidation(string fileName, string base64, Microsoft.UI.Xaml.Media.ImageSource preview)
    {
        WallpaperFileName = fileName;
        _wallpaperBase64 = base64;
        WallpaperPreview = preview;
        HasWallpaper = true;
    }

    private ProvisioningManifest CreateManifest() => new()
    {
        Name = ProfileName.Trim(), Creator = string.IsNullOrWhiteSpace(Creator) ? null : Creator.Trim(),
        MachineName = string.IsNullOrWhiteSpace(MachineName) ? null : MachineName.Trim(),
        WallpaperFileName = _wallpaperBase64 is null ? null : WallpaperFileName,
        WallpaperImageBase64 = _wallpaperBase64,
        SystemTheme = SelectedSystemTheme?.Value, AppsTheme = SelectedAppsTheme?.Value, AccentColorMode = SelectedAccentMode?.Value,
        AccentColor = SelectedAccentMode?.Value == AccentColorMode.Personalizado ? AccentColor : null,
        TaskbarAlignment = SelectedTaskbarAlignment?.Value, TaskbarSearchBox = SelectedTaskbarSearch?.Value,
        PowerPlan = SelectedPowerPlan?.Value, TaskbarAutoHide = SelectedTaskbarAutoHide?.Value,
        ShowFileExtensions = SelectedShowFileExtensions?.Value, ShowHiddenFiles = SelectedShowHiddenFiles?.Value,
        OpenExplorerToThisPc = SelectedOpenExplorerToThisPc?.Value,
        EnableAutomaticTime = SelectedEnableAutomaticTime?.Value, EnableAutomaticTimeZone = SelectedEnableAutomaticTimeZone?.Value
    };

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(ProfileName)) { StatusText = Copy("status.nameRequired"); return; }
        if (SelectedAccentMode?.Value == AccentColorMode.Personalizado
            && (AccentColor.Length != 7 || AccentColor[0] != '#' || !uint.TryParse(AccentColor.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out _)))
        { StatusText = Copy("status.invalidAccent"); return; }
        if (MachineName.Length > 15 || MachineName.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(MachineName, "^[A-Za-z0-9](?:[A-Za-z0-9-]{0,13}[A-Za-z0-9])?$"))
        { StatusText = Copy("status.invalidMachineName"); return; }
        _collections.SaveProvisioning(CreateManifest());
        StatusText = Copy("status.saved");
    }

    private async Task ImportAsync(CancellationToken token)
    {
        try
        {
            string? path = await _presentation.PickOpenAsync();
            if (path is null) return;
            token.ThrowIfCancellationRequested();
            string json = await File.ReadAllTextAsync(path, token);
            ProfileBackupSet parsed = ProfileDocumentService.Parse(json, Path.GetFileNameWithoutExtension(path));
            ProvisioningManifest? manifest = parsed.Provisioning ?? parsed.Tabs.FirstOrDefault(tab => tab.Provisioning is not null)?.Provisioning;
            if (manifest is null) throw new InvalidDataException("O JSON selecionado não contém configurações de provisionamento.");
            Load(manifest);
            _collections.SaveProvisioning(manifest);
            StatusText = Copy("status.imported");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "Provisioning.Import"); StatusText = Copy("status.importFailed"); }
    }

    private async Task ExportAsync(CancellationToken token)
    {
        try
        {
            string? path = await _presentation.PickSaveAsync("perfil-provisionamento.json");
            if (path is null) return;
            token.ThrowIfCancellationRequested();
            var profile = new ProfileManifest { Name = ProfileName.Trim(), Apps = [], Provisioning = CreateManifest() };
            await File.WriteAllTextAsync(path, AotJson.Serialize(profile, WinProvisionJsonOptions.Profile), token);
            StatusText = Copy("status.exported");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "Provisioning.Export"); StatusText = Copy("status.exportFailed"); }
    }

    public sealed record Choice<T>(string Label, T Value);
    public enum PreviewSurface { None, Start, Search, QuickSettings, Notifications, Widgets }
}
