using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using WinProvision.Core.Services;
using WinProvision.Copy;
using WinProvision.Copy.Composition;
using WinProvision.Store.Services;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial record SettingsThemeOption(string Label, AppThemePreference Preference);

[WinRT.GeneratedBindableCustomProperty]
public sealed partial record WindowBackdropOption(string Id, string Label, bool IsSupported, string SupportDescription);

[WinRT.GeneratedBindableCustomProperty]
public sealed partial record StartupPageOption(string Label, ApplicationStartupPage Page);

 [WinRT.GeneratedBindableCustomProperty]
public sealed partial class PackageVisualPreferenceOption(string id, string label, string description, bool isEnabled) : ObservableObject
{
    public string Id { get; } = id;
    public string Label { get; } = label;
    public string Description { get; } = description;
    [ObservableProperty] public partial bool IsEnabled { get; set; } = isEnabled;
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ApplicationThemeService _themeService;
    private readonly ApplicationPreferencesService _applicationPreferences;
    private readonly PackageVisualPreferencesService _packageVisualPreferences;
    private readonly ICopyProvider _copy;
    private readonly Describe _describe;
    private readonly IReadOnlyDictionary<string, ISettingsCatalogPreferenceProvider> _catalogPreferenceProviders;
    private bool _isInitializing;
    private string? _activeStatusKey;
    private CopyArgument[] _activeStatusArguments = [];
    private decimal? _activeStatusCount;

    public IReadOnlyList<SettingsThemeOption> ThemeOptions =>
    (SettingsThemeOption[])[
        new(SettingsText("interface.system", LanguageRevision), AppThemePreference.System),
        new(SettingsText("interface.light", LanguageRevision), AppThemePreference.Light),
        new(SettingsText("interface.dark", LanguageRevision), AppThemePreference.Dark)
    ];

    public IReadOnlyList<WindowBackdropOption> BackdropOptions { get; private set; } = [];
    public IReadOnlyList<PackageVisualPreferenceOption> PackageVisualPreferences { get; private set; } = [];
    public ObservableCollection<NoticeOption> ElevatorNotices { get; } = [];
    public ObservableCollection<NoticeOption> LanServerNotices { get; } = [];
    public ObservableCollection<NoticeOption> LanCredentialNotices { get; } = [];

    public IReadOnlyList<StartupPageOption> StartupPageOptions =>
    (StartupPageOption[])[
        new(SettingsText("startup.discover", LanguageRevision), ApplicationStartupPage.Discover),
        new(SettingsText("startup.updates", LanguageRevision), ApplicationStartupPage.Updates),
        new(SettingsText("startup.installed", LanguageRevision), ApplicationStartupPage.Installed)
    ];

    private int _languageRevision;
    public int LanguageRevision => _languageRevision;

    [ObservableProperty]
    public partial StartupPageOption? SelectedStartupPageOption { get; set; }

    [ObservableProperty]
    public partial SettingsThemeOption? SelectedThemeOption { get; set; }

    [ObservableProperty]
    public partial WindowBackdropOption? SelectedBackdropOption { get; set; }

    [ObservableProperty]
    public partial bool SearchOnDemand { get; set; }

    [ObservableProperty]
    public partial bool ProvisioningMenuEnabled { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    public SettingsViewModel(
        ApplicationThemeService themeService,
        ApplicationPreferencesService preferences,
        InstallationPreferencesService installation,
        IDesktopIntegrationService desktop,
        WinProvision.Core.Services.CacheService cache,
        WinProvision.Core.Services.AppUpdateService updater,
        IPresentationService presentation,
        IBackgroundUpdateStartupService? backgroundUpdates = null,
        IElevatorSettingsService? elevator = null,
        ICacheSettingsService? cacheSettings = null,
        WinProvision.Core.Services.OperationPreferencesService? operationPreferences = null,
        PackageVisualPreferencesService? packageVisualPreferences = null,
        LanProvisioningService? lanProvisioning = null,
        IClipboardService? clipboard = null,
        IUiDispatcher? dispatcher = null,
        ToastMessageService? toastMessages = null,
        AppLogSettingsStore? appLogSettings = null,
        IAppLog? appLog = null,
        ElevationPreferencesService? elevationPreferences = null,
        NoticeCatalogService? noticeCatalog = null,
        NoticeDismissalStore? noticeDismissals = null,
        ICopyProvider? copy = null)
    {
        _operationPreferences = operationPreferences ?? new();
        LoadExecutionOptions(toastMessages);
        _cacheSettings = cacheSettings ?? new CacheSettingsService(cache);
        _catalogPreferenceProviders = new ISettingsCatalogPreferenceProvider[]
        {
            new ImageCacheCatalogPreferenceProvider(_cacheSettings)
        }.ToDictionary(provider => provider.Id, StringComparer.OrdinalIgnoreCase);
        RegisterCacheDescriptionProviders();
        _elevator = elevator ?? new ElevatorSettingsService();
        _backgroundUpdates = backgroundUpdates;
        _themeService = themeService;
        _applicationPreferences = preferences;
        _preferences = preferences;
        _packageVisualPreferences = packageVisualPreferences ?? new PackageVisualPreferencesService(preferences);
        _installation = installation;
        _desktop = desktop;
        _cache = cache;
        _updater = updater;
        _presentation = presentation;
        _appLogSettings = appLogSettings ?? AppLogRuntime.Settings;
        _appLog = appLog ?? AppLogRuntime.Log;
        _elevationPreferences = elevationPreferences ?? new ElevationPreferencesService();
        _noticeDismissals = noticeDismissals ?? new NoticeDismissalStore();
        _copy = copy ?? App.CurrentApp.Services.GetRequiredService<ICopyProvider>();
        _elevationCatalog = new(_copy);
        SetUpdateSubtitle("settings.general.update.status.notChecked");
        SetCacheUsageText(_copy.Get(new("settings.cache.status.notMeasured")));
        LoadOperationSettings();
        ReloadLocalizedInterfaceOptions();
        _copy.Changed += (_, _) =>
        {
            _languageRevision++;
            OnPropertyChanged(nameof(LanguageRevision));
            OnPropertyChanged("Item[]");
            OnPropertyChanged(nameof(ThemeOptions));
            OnPropertyChanged(nameof(StartupPageOptions));
            OnPropertyChanged(nameof(WinGetEngineDescription));
            OnPropertyChanged(nameof(VersionText));
            OnPropertyChanged(nameof(SearchResultSummary));
            OnSearchTextChanged(SearchText);
            if (_activeStatusKey is not null)
                RenderActiveCopyStatus();
            if (_activeUpdateSubtitleKey is not null)
                RenderUpdateSubtitle();
            _isInitializing = true;
            string selectedBackdropId = SelectedBackdropOption?.Id ?? _preferences.BackdropPreference;
            SelectedThemeOption = ThemeOptions.First(option => option.Preference == _themeService.Preference);
            SelectedStartupPageOption = StartupPageOptions.First(option => option.Page == _preferences.StartupPage);
            ReloadLocalizedInterfaceOptions();
            SelectedBackdropOption = BackdropOptions.FirstOrDefault(option => option.Id.Equals(selectedBackdropId, StringComparison.OrdinalIgnoreCase));
            _isInitializing = false;
            OnPropertyChanged(nameof(BackdropOptions));
            OnPropertyChanged(nameof(PackageVisualPreferences));
            LoadGeneralSettings();
            LoadElevatorOptions();
            ReloadScheduledMaintenance();
            LoadOperationSettings();
            LoadCacheOptions();
        };
        _noticeCatalog = noticeCatalog ?? new NoticeCatalogService(_copy);
        _describe = new Describe(_copy);
        _settingsClipboard = clipboard;
        ConfigureLanProvisioning(lanProvisioning, clipboard, dispatcher);
        WindowBackdropCatalog backdropCatalog = WindowBackdropCatalog.Default;
        _isInitializing = true;
        SelectedThemeOption = ThemeOptions.First(option => option.Preference == themeService.Preference);
        SelectedBackdropOption = BackdropOptions.FirstOrDefault(option =>
            option.Id.Equals(preferences.BackdropPreference, StringComparison.OrdinalIgnoreCase))
            ?? BackdropOptions.First(option => option.Id == backdropCatalog.Document.Default);
        SearchOnDemand = preferences.SearchOnDemand;
        ProvisioningMenuEnabled = preferences.ProvisioningMenuEnabled;
        SelectedStartupPageOption = StartupPageOptions.First(option => option.Page == preferences.StartupPage);
        _isInitializing = false;
        preferences.ProvisioningMenuEnabledChanged += OnProvisioningPreferenceChanged;
        ReloadScheduledMaintenance();
        LoadPortabilitySettings();
    }

    public string SettingsText(string key, int languageRevision) => _copy.Get(new($"settings.{key}"));
    public string this[string key] => _copy.Get(new(key));

    private void SetCopyStatus(string key, params CopyArgument[] arguments)
    {
        _activeStatusKey = key;
        _activeStatusArguments = arguments;
        _activeStatusCount = null;
        RenderActiveCopyStatus();
    }

    private void SetCopyPluralStatus(string key, decimal count, params CopyArgument[] arguments)
    {
        _activeStatusKey = key;
        _activeStatusArguments = arguments;
        _activeStatusCount = count;
        RenderActiveCopyStatus();
    }

    private void RenderActiveCopyStatus()
    {
        if (_activeStatusKey is null)
            return;
        StatusText = _activeStatusCount is { } count
            ? _copy.Plural(new(_activeStatusKey), count, _activeStatusArguments)
            : _copy.Get(new(_activeStatusKey), _activeStatusArguments);
    }

    private void ReloadLocalizedInterfaceOptions()
    {
        foreach (PackageVisualPreferenceOption option in PackageVisualPreferences)
            option.PropertyChanged -= PackageVisualPreferenceChanged;
        PackageVisualPreferences = _packageVisualPreferences.Fields.Select(field =>
        {
            string suffix = field.Id switch
            {
                "showPackageIcons" => "icons",
                "showPackageScreenshots" => "screenshots",
                _ => field.Id
            };
            return new PackageVisualPreferenceOption(field.Id,
                SettingsText($"interface.visual.{suffix}.title", LanguageRevision),
                SettingsText($"interface.visual.{suffix}.description", LanguageRevision),
                _packageVisualPreferences.GetValue(field.Id));
        }).ToArray();
        foreach (PackageVisualPreferenceOption option in PackageVisualPreferences)
            option.PropertyChanged += PackageVisualPreferenceChanged;

        WindowBackdropCatalog catalog = WindowBackdropCatalog.Default;
        WindowBackdropSupport support = WindowBackdropSupport.Current;
        BackdropOptions = catalog.Backdrops.Select(backdrop =>
        {
            bool supported = backdrop.Kind switch { "mica" => support.Mica, "acrylic" => support.Acrylic, _ => true };
            string suffix = backdrop.Id switch
            {
                "mica" => "standard",
                "mica-alt" => "alternate",
                "acrylic" => "translucent",
                "acrylic-thin" => "translucentLight",
                _ => "none"
            };
            return new WindowBackdropOption(backdrop.Id,
                SettingsText($"interface.backdrop.{suffix}", LanguageRevision), supported,
                SettingsText(supported ? "interface.backdrop.available" : "interface.backdrop.unsupported", LanguageRevision));
        }).ToArray();
    }

    private void PackageVisualPreferenceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_isInitializing || args.PropertyName != nameof(PackageVisualPreferenceOption.IsEnabled)
            || sender is not PackageVisualPreferenceOption option)
            return;

        try
        {
            _packageVisualPreferences.SetValue(option.Id, option.IsEnabled);
            _appLog.Write(AppLogLevel.Debug, "App", "Settings.PackageVisualPreferences",
                "Preferência visual alterada.", eventName: "PreferenceChanged");
            StatusText = _copy.Get(new("settings.status.visualSaved"));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "SettingsViewModel.SetPackageVisualPreference");
            StatusText = _copy.Get(new("settings.status.visualSaveFailed"), CopyArgument.Text("name", option.Label));
            option.IsEnabled = _packageVisualPreferences.GetValue(option.Id);
        }
    }

    public void ResetPackageVisualPreferences()
    {
        foreach (PackageVisualPreferenceOption option in PackageVisualPreferences)
            option.IsEnabled = PackageVisualPreferencesCatalog.Default.GetDefaultValue(option.Id);
    }

    partial void OnSelectedThemeOptionChanged(SettingsThemeOption? value)
    {
        if (_isInitializing || value is null)
            return;

        try
        {
            _themeService.SetTheme(value.Preference);
            StatusText = _copy.Get(new("settings.status.themeApplied"));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "SettingsViewModel.SetTheme");
            StatusText = _copy.Get(new("settings.status.themeSaveFailed"));
            _isInitializing = true;
            SelectedThemeOption = ThemeOptions.First(option => option.Preference == _themeService.Preference);
            _isInitializing = false;
        }
    }

    partial void OnSelectedBackdropOptionChanged(WindowBackdropOption? value)
    {
        if (_isInitializing || value is null || !value.IsSupported)
            return;

        try
        {
            _preferences.SetBackdropPreference(value.Id);
            StatusText = _copy.Get(new("settings.status.backdropApplied"), CopyArgument.Text("backdrop", value.Label));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "SettingsViewModel.SetBackdrop");
            StatusText = _copy.Get(new("settings.status.backdropSaveFailed"));
            _isInitializing = true;
            SelectedBackdropOption = BackdropOptions.FirstOrDefault(option =>
                option.Id.Equals(_preferences.BackdropPreference, StringComparison.OrdinalIgnoreCase))
                ?? BackdropOptions.First(option => option.Id == WindowBackdropCatalog.Default.Document.Default);
            _isInitializing = false;
        }
    }

    partial void OnSelectedStartupPageOptionChanged(StartupPageOption? value)
    {
        if (_isInitializing || value is null) return;
        try
        {
            _preferences.SetStartupPage(value.Page);
            StatusText = _copy.Get(new("settings.status.startupApplied"), CopyArgument.Text("page", value.Label));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "SettingsViewModel.SetStartupPage");
            StatusText = _copy.Get(new("settings.status.startupSaveFailed"));
            _isInitializing = true;
            SelectedStartupPageOption = StartupPageOptions.First(option => option.Page == _preferences.StartupPage);
            _isInitializing = false;
        }
    }

    partial void OnSearchOnDemandChanged(bool value)
    {
        if (_isInitializing) return;
        try
        {
            _preferences.SetSearchOnDemand(value);
            StatusText = _copy.Get(new(value ? "settings.status.searchOn" : "settings.status.searchOff"));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "SettingsViewModel.SetSearchOnDemand");
            StatusText = _copy.Get(new("settings.status.searchSaveFailed"));
            _isInitializing = true;
            SearchOnDemand = _preferences.SearchOnDemand;
            _isInitializing = false;
        }
    }

    partial void OnProvisioningMenuEnabledChanged(bool value)
    {
        if (_isInitializing) return;
        try
        {
            _preferences.SetProvisioningMenuEnabled(value);
            StatusText = _copy.Get(new(value ? "settings.status.provisioningOn" : "settings.status.provisioningOff"));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "SettingsViewModel.SetProvisioningMenuEnabled");
            StatusText = _copy.Get(new("settings.status.provisioningSaveFailed"));
            _isInitializing = true;
            ProvisioningMenuEnabled = _preferences.ProvisioningMenuEnabled;
            _isInitializing = false;
        }
    }

    private void OnProvisioningPreferenceChanged(bool enabled)
    {
        if (ProvisioningMenuEnabled == enabled) return;
        _appLog.Write(AppLogLevel.Debug, "App", "Settings.ProvisioningMenu",
            "Preferência de menu alterada.", eventName: "PreferenceChanged");
        _isInitializing = true;
        ProvisioningMenuEnabled = enabled;
        _isInitializing = false;
    }
}
