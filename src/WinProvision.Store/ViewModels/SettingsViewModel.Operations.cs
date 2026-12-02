using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Copy;
using WinProvision.Store.Services;
namespace WinProvision.Store.ViewModels;
public sealed partial class SettingsViewModel
{
    private string? _activeUpdateSubtitleKey;
    private CopyArgument[] _activeUpdateSubtitleArguments = [];

    private readonly ApplicationPreferencesService _preferences;
    private readonly InstallationPreferencesService _installation;
    private readonly IDesktopIntegrationService _desktop;
    private readonly CacheService _cache;
    private readonly AppUpdateService _updater;
    private readonly IPresentationService _presentation;
    private readonly AppLogSettingsStore _appLogSettings;
    private readonly IAppLog _appLog;
    private readonly IClipboardService? _settingsClipboard;
    private readonly AppUpdateWorkflow _updateWorkflow = new();
    private AppUpdateCheckResult? _pendingUpdate;
    private string? _downloadedUpdateInstallerPath;
    private bool _hasCheckedForUpdates;
    public Task EnsureUpdateCheckAsync() => _hasCheckedForUpdates ? Task.CompletedTask : CheckUpdateCommand.ExecuteAsync(null);
    public string VersionText => _copy.Get(new("settings.general.version"),
        CopyArgument.Text("version", AppUpdateService.GetCurrentVersion().ToString(3)));
    public bool LaunchAtStartup => _preferences.LaunchAtStartup;
    public string LogDirectoryPath => _appLog.LogDirectory;
    public string LogMinimumLevelName
    {
        get => _appLogSettings.Current.MinimumLevel switch
        {
            AppLogLevel.Trace or AppLogLevel.Debug => nameof(AppLogLevel.Trace),
            AppLogLevel.Warning => nameof(AppLogLevel.Warning),
            AppLogLevel.Error => nameof(AppLogLevel.Error),
            _ => nameof(AppLogLevel.Info)
        };
        set
        {
            if (Enum.TryParse(value, out AppLogLevel level) && level != _appLogSettings.Current.MinimumLevel)
                UpdateAppLogSettings(current => current with { MinimumLevel = level });
        }
    }
    public double LogRetentionDays
    {
        get => _appLogSettings.Current.RetentionDays;
        set
        {
            int days = (int)Math.Clamp(Math.Round(value), 1, 3650);
            if (days != _appLogSettings.Current.RetentionDays)
                UpdateAppLogSettings(current => current with { RetentionDays = days });
        }
    }
    public double LogMaximumMegabytes
    {
        get => _appLogSettings.Current.MaximumTotalMegabytes;
        set
        {
            int megabytes = (int)Math.Clamp(Math.Round(value), 1, 10_240);
            if (megabytes != _appLogSettings.Current.MaximumTotalMegabytes)
                UpdateAppLogSettings(current => current with { MaximumTotalMegabytes = megabytes });
        }
    }
    public bool UseViperOfficeDownload
    {
        get => _preferences.UseViperOfficeDownload;
        set
        {
            if (value == _preferences.UseViperOfficeDownload) return;
            Run(() => _preferences.SetUseViperOfficeDownload(value), "settings.operations.office.status.saved");
            OnPropertyChanged();
        }
    }
    public string SelectedWinGetEngineName
    {
        get => _installation.PreferredWinGetEngine.ToString();
        set
        {
            if (Enum.TryParse<WinGetEnginePreference>(value, out var engine) && engine != _installation.PreferredWinGetEngine)
                Run(() => _installation.SetPreferredWinGetEngine(engine), "settings.developer.engine.saved");
            OnPropertyChanged();
            OnPropertyChanged(nameof(WinGetEngineDescription));
        }
    }
    public string WinGetEngineDescription => _copy.Get(new(_installation.PreferredWinGetEngine switch
    {
        WinGetEnginePreference.ComApi => "settings.developer.engine.windows.description",
        WinGetEnginePreference.Automatic => "settings.developer.engine.automatic.description",
        _ => "settings.developer.engine.command.description"
    }));
    [ObservableProperty] public partial string UpdateSubtitle { get; set; } = string.Empty;
    public AppUpdateWorkflowState UpdateState => _updateWorkflow.State;
    public bool IsUpdateBusy => UpdateState is AppUpdateWorkflowState.Checking
        or AppUpdateWorkflowState.Downloading or AppUpdateWorkflowState.Applying;
    public bool IsDownloadingUpdate => UpdateState == AppUpdateWorkflowState.Downloading;
    public bool IsCheckingUpdate => UpdateState == AppUpdateWorkflowState.Checking;
    public bool HasPendingUpdate => UpdateState is AppUpdateWorkflowState.UpdateAvailable
        or AppUpdateWorkflowState.Downloading or AppUpdateWorkflowState.ReadyToApply
        or AppUpdateWorkflowState.Applying;
    public bool HasCancelableUpdateOperation => IsCheckingUpdate || IsDownloadingUpdate;
    public string CancelUpdateText => IsDownloadingUpdate
        ? _elevationCatalog.ResolveText("general.update.cancelDownload.button")
        : _elevationCatalog.ResolveText("general.update.cancelCheck.button");
    [ObservableProperty] public partial double UpdateProgress { get; private set; }
    public bool CanCheckUpdate => UpdateState is AppUpdateWorkflowState.ReadyToCheck
        or AppUpdateWorkflowState.UpdateAvailable;
    public bool CanDownloadUpdate => UpdateState == AppUpdateWorkflowState.UpdateAvailable && _updater.CanSelfUpdate;
    public bool CanApplyUpdate => UpdateState == AppUpdateWorkflowState.ReadyToApply
        && !string.IsNullOrWhiteSpace(_downloadedUpdateInstallerPath);
    public event EventHandler? RestartRequested;
    partial void OnUpdateProgressChanged(double value) => RefreshGeneralUpdateAction();

    private void SetUpdateSubtitle(string key, params CopyArgument[] arguments)
    {
        _activeUpdateSubtitleKey = key;
        _activeUpdateSubtitleArguments = arguments;
        RenderUpdateSubtitle();
    }

    private void RenderUpdateSubtitle()
    {
        if (_activeUpdateSubtitleKey is not null)
            UpdateSubtitle = _copy.Get(new(_activeUpdateSubtitleKey), _activeUpdateSubtitleArguments);
    }

    private async Task CheckUpdateAsync(CancellationToken cancellationToken)
    {
        _hasCheckedForUpdates = true;
        _updateWorkflow.BeginCheck();
        NotifyUpdateState();
        _pendingUpdate = null;
        _downloadedUpdateInstallerPath = null;
        try
        {
            SetUpdateSubtitle("settings.general.update.status.checking");
            NotifyUpdateState();
            var result = await _updater.CheckForUpdateAsync(
                cancellationToken, _preferences.IncludePrereleaseAppUpdates);
            cancellationToken.ThrowIfCancellationRequested();
            try { _preferences.MarkAppUpdateCheck(DateTimeOffset.UtcNow); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                WinProvisionLog.Warning(exception, "Settings.UpdateCheck.SaveTimestamp");
            }

            if (!result.Success)
            {
                _updateWorkflow.CompleteCheck(updateAvailable: false);
                SetUpdateSubtitle("settings.general.update.status.unavailable");
                NotifyUpdateState();
                return;
            }

            if (!result.UpdateAvailable)
            {
                _updateWorkflow.CompleteCheck(updateAvailable: false);
                SetUpdateSubtitle("settings.general.update.status.current");
                NotifyUpdateState();
                return;
            }

            _pendingUpdate = result;
            _updateWorkflow.CompleteCheck(updateAvailable: true);
            if (result.LatestVersion is { } latestVersion)
                SetUpdateSubtitle("settings.general.update.status.available",
                    CopyArgument.Text("version", latestVersion.ToString(3)));
            else
                SetUpdateSubtitle("settings.general.update.status.nightly");
            NotifyUpdateState();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _updateWorkflow.CancelCheck();
            SetUpdateSubtitle("settings.general.update.status.checkCanceled");
            NotifyUpdateState();
        }
        catch (Exception ex)
        {
            WinProvisionLog.Error(ex, "Settings.CheckUpdate");
            _updateWorkflow.CompleteCheck(updateAvailable: false);
            SetUpdateSubtitle("settings.general.update.status.checkFailed");
            NotifyUpdateState();
        }
    }

    private async Task DownloadUpdateAsync(CancellationToken cancellationToken)
    {
        if (_pendingUpdate is not { Success: true, UpdateAvailable: true } update || !_updater.CanSelfUpdate)
            return;

        _updateWorkflow.BeginDownload();
        NotifyUpdateState();
        UpdateProgress = 0;
        SetUpdateSubtitle("settings.general.update.status.downloading");
        string? setupPath = null;
        var progress = new Progress<double>(fraction => UpdateProgress = Math.Clamp(fraction, 0, 1));

        try
        {
            setupPath = await _updater.DownloadInstallerAsync(update, progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _downloadedUpdateInstallerPath = setupPath;
            setupPath = null;
            _updateWorkflow.CompleteDownload();
            SetUpdateSubtitle("settings.general.update.status.ready");
            NotifyUpdateState();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _updateWorkflow.CancelDownload();
            SetUpdateSubtitle("settings.general.update.status.downloadCanceled");
            NotifyUpdateState();
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "Settings.DownloadUpdate");
            _updateWorkflow.FailDownload();
            SetUpdateSubtitle("settings.general.update.status.downloadFailed");
            NotifyUpdateState();
        }
        finally
        {
            if (setupPath is not null)
                TryDeleteUpdateInstaller(setupPath);
            UpdateProgress = 0;
            NotifyUpdateState();
        }
    }

    private async Task ApplyUpdateAsync(CancellationToken cancellationToken)
    {
        string? setupPath = _downloadedUpdateInstallerPath;
        if (setupPath is null)
            return;

        _updateWorkflow.BeginApply();
        NotifyUpdateState();
        try
        {
            if (!await _presentation.ConfirmAsync(_copy.Get(new("settings.general.update.confirm.title")),
                    _copy.Get(new("settings.general.update.confirm.message")),
                    _copy.Get(new("settings.general.update.confirm.action")),
                    _copy.Get(new("settings.general.update.confirm.cancel"))))
            {
                _updateWorkflow.CancelApply();
                SetUpdateSubtitle("settings.general.update.status.notApplied");
                NotifyUpdateState();
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            SetUpdateSubtitle("settings.general.update.status.applying");
            await AppUpdateService.ScheduleSilentInstallAndRestartAsync(setupPath, "WinProvision.Store.exe", cancellationToken);
            _downloadedUpdateInstallerPath = null;
            _updateWorkflow.CompleteApply();
            SetUpdateSubtitle("settings.general.update.status.applied");
            NotifyUpdateState();
            await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken.None);
            RestartRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _updateWorkflow.CancelApply();
            SetUpdateSubtitle("settings.general.update.status.applyCanceled");
            NotifyUpdateState();
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "Settings.ApplyUpdate");
            if (_downloadedUpdateInstallerPath is { } failedPath)
                TryDeleteUpdateInstaller(failedPath);
            _downloadedUpdateInstallerPath = null;
            _updateWorkflow.FailApply();
            SetUpdateSubtitle("settings.general.update.status.applyFailed");
            NotifyUpdateState();
        }
    }

    private void CancelUpdate()
    {
        switch (UpdateState)
        {
            case AppUpdateWorkflowState.Checking:
                CheckUpdateCommand.Cancel();
                break;
            case AppUpdateWorkflowState.Downloading:
                DownloadUpdateCommand.Cancel();
                break;
        }
    }

    private static void TryDeleteUpdateInstaller(string path)
    {
        try { File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            WinProvisionLog.Warning(exception, "Settings.DeleteUpdateInstaller");
        }
    }
    private void LightTheme() => ApplyTheme(AppThemePreference.Light);
    private async Task OpenReleaseAsync()
    {
        try
        {
            if (Uri.TryCreate(_pendingUpdate?.ReleaseUrl ?? _updater.ReleasePageUrl, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "github.com")
                await _desktop.OpenUriAsync(uri);
        }
        catch (Exception ex) { WinProvisionLog.Error(ex, "Settings.OpenRelease"); SetUpdateSubtitle("settings.general.update.status.releaseFailed"); }
    }
    private void DarkTheme() => ApplyTheme(AppThemePreference.Dark);
    private void SystemTheme() => ApplyTheme(AppThemePreference.System);
    private void ApplyTheme(AppThemePreference theme) => SelectedThemeOption = ThemeOptions.Single(o => o.Preference == theme);
    public async void ChangeStartup(bool enabled)
    {
        try
        {
            var result = _backgroundUpdates is null
                ? (true, (string?)null)
                : await _backgroundUpdates.ConfigureApplicationStartupAsync(enabled);
            if (!result.Item1)
            {
                SetCopyStatus("settings.general.startup.status.failed");
                return;
            }
            _preferences.SetLaunchAtStartup(enabled);
            SetCopyStatus(enabled
                ? "settings.general.startup.status.enabled"
                : "settings.general.startup.status.disabled");
            OnPropertyChanged(nameof(LaunchAtStartup));
        }
        catch (Exception ex)
        {
            WinProvisionLog.Error(ex, "Settings.ChangeStartup");
            SetCopyStatus("settings.general.startup.status.failed");
        }
    }
    private async Task ResetPreferencesAsync()
    {
        bool confirmed = await _presentation.ConfirmAsync(
            _copy.Get(new("settings.general.reset.confirm.title")),
            _copy.Get(new("settings.general.reset.confirm.message")),
            _copy.Get(new("settings.general.reset.confirm.action")));
        if (!confirmed)
            return;

        Run(() => { ApplyTheme(AppThemePreference.System); _preferences.SetBackdropPreference(WindowBackdropCatalog.Default.Document.Default); SelectedBackdropOption = BackdropOptions.Single(option => option.Id == WindowBackdropCatalog.Default.Document.Default); ResetPackageVisualPreferences(); SelectedStartupPageOption = StartupPageOptions.Single(option => option.Page == ApplicationStartupPage.Discover); _preferences.SetLaunchAtStartup(false); _installation.SetPreferredWinGetEngine(WinGetEnginePreference.WingetCli); }, "settings.general.reset.status.done");
        NotifyPreferences();
    }
    private async Task ClearCacheAsync()
    {
        try
        {
            await _cache.ClearAsync();
            AsyncImage.ClearCache();
            SetCopyStatus("settings.operations.cache.status.cleared");
        }
        catch (Exception ex) { WinProvisionLog.Error(ex, "Settings.ClearCache"); SetCopyStatus("settings.operations.cache.status.failed"); }
    }
    private async Task RefreshCatalogAsync(CancellationToken token)
    {
        SetCopyStatus("settings.operations.catalog.status.refreshing");
        try
        {
            int count = await _cache.RefreshCatalogAsync(token);
            SetCopyPluralStatus("settings.operations.catalog.status.updated", count);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { SetCopyStatus("settings.operations.catalog.status.canceled"); }
        catch (Exception ex) { WinProvisionLog.Error(ex, "Settings.RefreshCatalog"); SetCopyStatus("settings.operations.catalog.status.failed"); }
    }
    private void OpenLogs() => Run(() =>
    {
        string path = _appLog.LogDirectory;
        Directory.CreateDirectory(path);
        _desktop.OpenFolder(path);
    }, "settings.operations.logs.status.opened");

    private void CopyLogsPath()
    {
        SetCopyStatus(_settingsClipboard?.TrySetText(_appLog.LogDirectory) == true
            ? "settings.operations.logs.status.pathCopied"
            : "settings.operations.logs.status.copyFailed");
    }

    private async Task ExportLogsAsync(CancellationToken cancellationToken)
    {
        try
        {
            string? path = await _presentation.PickSaveAsync("WinProvision-logs.zip", ".zip");
            cancellationToken.ThrowIfCancellationRequested();
            if (path is null)
                return;
            await AppLogExportService.ExportRedactedZipAsync(_appLog.LogDirectory, path, cancellationToken);
            SetCopyStatus("settings.operations.logs.status.exported");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetCopyStatus("settings.operations.logs.status.exportCanceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "Settings.ExportLogs");
            SetCopyStatus("settings.operations.logs.status.exportFailed");
        }
    }

    private async Task CleanOldLogsAsync()
    {
        try
        {
            await _appLog.CleanupAsync();
            SetCopyStatus("settings.operations.logs.status.cleaned");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "Settings.CleanLogs");
            SetCopyStatus("settings.operations.logs.status.cleanFailed");
        }
    }

    private void UpdateAppLogSettings(Func<AppLogSettings, AppLogSettings> update)
    {
        try
        {
            _appLogSettings.Save(update(_appLogSettings.Current));
            _appLog.MinimumLevel = _appLogSettings.Current.MinimumLevel;
            OnPropertyChanged(nameof(LogMinimumLevelName));
            OnPropertyChanged(nameof(LogRetentionDays));
            OnPropertyChanged(nameof(LogMaximumMegabytes));
            SetCopyStatus("settings.operations.logs.status.preferencesSaved");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "Settings.SaveLogPreferences");
            SetCopyStatus("settings.operations.logs.status.preferencesFailed");
            OnPropertyChanged(nameof(LogMinimumLevelName));
            OnPropertyChanged(nameof(LogRetentionDays));
            OnPropertyChanged(nameof(LogMaximumMegabytes));
        }
    }
    private void Run(Action action, string statusKey)
    {
        try { action(); SetCopyStatus(statusKey); }
        catch (Exception ex) { WinProvisionLog.Error(ex, "Settings.Preferences"); SetCopyStatus("settings.operations.status.applyFailed"); }
    }
    private void NotifyPreferences() { OnPropertyChanged(nameof(LaunchAtStartup)); OnPropertyChanged(nameof(SelectedWinGetEngineName)); OnPropertyChanged(nameof(WinGetEngineDescription)); }
    public async Task ShutdownAsync()
    {
        var commands = new IAsyncRelayCommand[] { CheckUpdateCommand, DownloadUpdateCommand, ApplyUpdateCommand, ResetPreferencesCommand, ClearCacheCommand, RefreshCatalogCommand, OpenReleaseCommand, ExportLogsCommand, CleanOldLogsCommand, AuthorizeElevationCommand, RefreshElevatorCommand, RevokeElevationCommand, MeasureCacheCommand, ReleaseImageMemoryCommand, ClearImagesCacheCommand, ClearCatalogCacheCommand, ClearInstallerCacheCommand, StartLanServerCommand, StopLanServerCommand, TestLanConnectionCommand, SyncLanFolderCommand, InstallLanPackagesCommand };
        foreach (var command in commands) command.Cancel();
        foreach (var command in commands) if (command.ExecutionTask is { } task) await task;
        if (_lanProvisioning is not null)
        {
            try { await _lanProvisioning.StopServerAsync(); }
            catch (Exception exception) { WinProvisionLog.Warning(exception, "ShutdownLanServer"); }
        }
    }

    private void NotifyUpdateState()
    {
        OnPropertyChanged(nameof(UpdateState));
        OnPropertyChanged(nameof(IsUpdateBusy));
        OnPropertyChanged(nameof(IsDownloadingUpdate));
        OnPropertyChanged(nameof(IsCheckingUpdate));
        OnPropertyChanged(nameof(HasPendingUpdate));
        OnPropertyChanged(nameof(HasCancelableUpdateOperation));
        OnPropertyChanged(nameof(CancelUpdateText));
        OnPropertyChanged(nameof(CanCheckUpdate));
        OnPropertyChanged(nameof(CanDownloadUpdate));
        OnPropertyChanged(nameof(CanApplyUpdate));
        CheckUpdateCommand?.NotifyCanExecuteChanged();
        DownloadUpdateCommand?.NotifyCanExecuteChanged();
        ApplyUpdateCommand?.NotifyCanExecuteChanged();
        CancelUpdateCommand?.NotifyCanExecuteChanged();
        RefreshGeneralUpdateAction();
    }
}
