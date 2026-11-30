using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Core.Services.Backup;
using WinProvision.Copy;
using WinProvision.Copy.Composition;
using WinProvision.Store.Services;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class AccountSyncViewModel : ObservableObject, IDisposable
{
    private const string GitHubClientId = "Ov23lii0QqRFfDSt5UA8";
    private const string DeviceCodeEndpoint = "https://github.com/login/device/code";
    private const string AccessTokenEndpoint = "https://github.com/login/oauth/access_token";
    private readonly IAccountBackupService _backup;
    private readonly WinUiBackupSyncService _syncService;
    private readonly CollectionsViewModel _collections;
    private readonly IPresentationService _presentation;
    private readonly IUiDispatcher _dispatcher;
    private readonly ICopyProvider _copy;
    private readonly Describe _describe;
    private bool _disposed;
    private int _cloudRefreshGeneration;
    private string? _lastStatusKey;
    private CopyArgument[] _lastStatusArguments = [];
    private string? _lastOAuthKey;

    [ObservableProperty]
    public partial bool IsConnected { get; private set; }

    [ObservableProperty]
    public partial string ConnectedLogin { get; private set; } = "";

    [ObservableProperty]
    public partial string? AvatarUrl { get; private set; }

    [ObservableProperty]
    public partial string LastSyncText { get; private set; } = "—";

    [ObservableProperty]
    public partial string LocalBackupStatus { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAuthenticating { get; private set; }

    [ObservableProperty]
    public partial bool IsWaitingForAuthorization { get; private set; }

    [ObservableProperty]
    public partial string UserCode { get; private set; } = "";

    [ObservableProperty]
    public partial string OAuthStatus { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    public ObservableCollection<CloudBackupFileRow> CloudFiles { get; } = new();

    [ObservableProperty]
    public partial CloudBackupFileRow? SelectedCloudFile { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingCloudFiles { get; private set; }

    public bool CanRefreshCloudFiles => IsConnected && !IsBusy && !IsLoadingCloudFiles;
    public bool CanRestoreSelectedCloudFile => CanRefreshCloudFiles && SelectedCloudFile?.CanImport == true;
    public bool CanDeleteSelectedCloudFile => CanRefreshCloudFiles && SelectedCloudFile is not null;

    public bool CanStartAuthentication => !IsAuthenticating;
    public bool CanSaveBackup => !IsBusy;
    public bool CanImportCloudBackup => IsConnected && !IsBusy;
    public bool CanImportProfile => !IsBusy;
    public bool CanExportProfile => !IsBusy;
    public event EventHandler<Uri>? VerificationUriRequested;

    public string PageTitle => Copy("page.title");
    public string PageSubtitle => Copy("page.subtitle");
    public string AccountTitle => Copy("header.title");
    public string AccountDescription => Copy("header.description");
    public string AccountAutomationName => Copy("header.name");
    public string NotConnectedText => Copy("status.notConnected");
    public string ConnectedText => Copy("state.connected");
    public string ConnectButtonText => Copy("action.connect");
    public string CopyCodeTooltip => Copy("action.copyCode");
    public string LastSyncLabel => Copy("status.lastSyncLabel");
    public string CloudTitle => Copy("section.cloudFiles");
    public string EmptyCloudFilesTitle => _describe.EmptyState("account.backups").Title;
    public string EmptyCloudFilesSubtitle => _describe.EmptyState("account.backups").Subtitle ?? string.Empty;
    public bool ShowEmptyCloudFiles => IsConnected && !IsLoadingCloudFiles && CloudFiles.Count == 0;
    public string AuthorizeHint => Copy("hint.authorize");
    public string ConnectAction => Copy("action.connect");
    public string CancelAction => _copy.Get(new("common.cancel"));
    public string DisconnectAction => Copy("action.unlink");
    public string CopyCodeAction => Copy("action.copyCode");
    public string BackupAction => Copy("action.backup");
    public string RefreshAction => Copy("action.refresh");
    public string ImportSelectedAction => Copy("action.importSelected");
    public string DeleteSelectedAction => Copy("action.deleteSelected");
    public string DeleteAllAction => Copy("action.deleteAll");
    public string BackupSectionTitle => Copy("section.backup");
    public string BackupSectionDescription => Copy("section.backupDescription");
    public string CloudSectionTitle => Copy("section.cloudFiles");
    public string CloudSectionDescription => Copy("section.cloudFilesDescription");
    public string CloudSectionAutomationName => Copy("section.cloudFilesAutomation");
    public string BackupLabel => Copy("status.backupLabel");
    public string ManualSyncLabel => Copy("status.manualSync");
    public string EmptyBackupsTitle => _describe.EmptyState("account.backups").Title;
    public string EmptyBackupsSubtitle => _describe.EmptyState("account.backups").Subtitle ?? string.Empty;
    public bool HasCloudFileRows => CloudFiles.Count > 0;

    private string Copy(string key, params CopyArgument[] arguments) => _copy.Get(new($"account.{key}"), arguments);
    public string GetCopy(string key) => Copy(key);
    public void SetUiStatus(string key) => SetStatus(key.StartsWith("status.", StringComparison.Ordinal) ? key : $"status.{key}");
    private void SetStatus(string key, params CopyArgument[] arguments)
    {
        _lastStatusKey = $"account.{key}";
        _lastStatusArguments = arguments;
        StatusText = Copy(key, arguments);
    }

    private void SetSharedStatus(CopyKey key)
    {
        _lastStatusKey = key.Value;
        _lastStatusArguments = [];
        StatusText = _copy.Get(key);
    }

    private void SetOAuthStatus(string key)
    {
        _lastOAuthKey = key;
        OAuthStatus = Copy(key);
    }

    private void Copy_Changed(object? sender, EventArgs e)
    {
        foreach (string property in new[]
        {
            nameof(PageTitle), nameof(PageSubtitle), nameof(AccountTitle), nameof(AccountDescription), nameof(AccountAutomationName),
            nameof(NotConnectedText), nameof(AuthorizeHint), nameof(ConnectAction), nameof(CancelAction), nameof(DisconnectAction),
            nameof(CopyCodeAction), nameof(BackupAction), nameof(RefreshAction), nameof(ImportSelectedAction), nameof(DeleteSelectedAction),
            nameof(DeleteAllAction), nameof(BackupSectionTitle), nameof(BackupSectionDescription), nameof(CloudSectionTitle),
            nameof(CloudSectionDescription), nameof(CloudSectionAutomationName), nameof(BackupLabel), nameof(ManualSyncLabel),
            nameof(EmptyBackupsTitle), nameof(EmptyBackupsSubtitle), nameof(ConnectedText), nameof(ConnectButtonText), nameof(CopyCodeTooltip),
            nameof(LastSyncLabel), nameof(CloudTitle), nameof(EmptyCloudFilesTitle), nameof(EmptyCloudFilesSubtitle), nameof(ShowEmptyCloudFiles),
            nameof(LocalBackupStatus), nameof(LastSyncText), nameof(StatusText)
        }) OnPropertyChanged(property);
        Refresh();
        if (_lastStatusKey is not null) StatusText = _copy.Get(new(_lastStatusKey), _lastStatusArguments);
        if (_lastOAuthKey is not null) OAuthStatus = Copy(_lastOAuthKey);
        foreach (CloudBackupFileRow file in CloudFiles) file.RefreshCopy();
    }

    public AccountSyncViewModel(
        IAccountBackupService backup,
        WinUiBackupSyncService syncService,
        CollectionsViewModel collections,
        IPresentationService presentation,
        IUiDispatcher dispatcher,
        ApplicationPreferencesService preferences,
        ICopyProvider copy,
        Describe describe)
    {
        _backup = backup;
        _syncService = syncService;
        _collections = collections;
        _presentation = presentation;
        _dispatcher = dispatcher;
        _copy = copy;
        _describe = describe;
        _copy.Changed += Copy_Changed;
        Refresh();
    }

    partial void OnIsAuthenticatingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStartAuthentication));
        ConnectCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSaveBackup));
        OnPropertyChanged(nameof(CanImportCloudBackup));
        OnPropertyChanged(nameof(CanImportProfile));
        OnPropertyChanged(nameof(CanExportProfile));
        SaveBackupCommand.NotifyCanExecuteChanged();
        RestoreFromCloudCommand.NotifyCanExecuteChanged();
        ImportJsonCommand.NotifyCanExecuteChanged();
        ExportJsonCommand.NotifyCanExecuteChanged();
        NotifyCloudCommands();
    }

    partial void OnIsConnectedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanImportCloudBackup));
        RestoreFromCloudCommand.NotifyCanExecuteChanged();
        NotifyCloudCommands();
    }

    partial void OnSelectedCloudFileChanged(CloudBackupFileRow? value) => NotifyCloudCommands();
    partial void OnIsLoadingCloudFilesChanged(bool value) => NotifyCloudCommands();

    private void NotifyCloudCommands()
    {
        OnPropertyChanged(nameof(ShowEmptyCloudFiles));
        OnPropertyChanged(nameof(CanRefreshCloudFiles));
        OnPropertyChanged(nameof(CanRestoreSelectedCloudFile));
        OnPropertyChanged(nameof(CanDeleteSelectedCloudFile));
        RefreshCloudFilesCommand.NotifyCanExecuteChanged();
        RestoreSelectedCloudFileCommand.NotifyCanExecuteChanged();
        DeleteSelectedCloudFileCommand.NotifyCanExecuteChanged();
        DeleteAllAppGistsCommand.NotifyCanExecuteChanged();
    }

    public void Refresh()
    {
        IsConnected = _backup.IsConnected;
        OnPropertyChanged(nameof(ShowEmptyCloudFiles));
        ConnectedLogin = IsConnected && !string.IsNullOrWhiteSpace(_backup.ConnectedLogin)
            ? $"@{_backup.ConnectedLogin}"
            : "";
        AvatarUrl = IsConnected ? _backup.AvatarUrl : null;
        LastSyncText = _backup.LastSyncUtc is { } syncedUtc
            ? Copy("status.lastSync", CopyArgument.Date("date", new DateTimeOffset(syncedUtc.ToLocalTime())))
            : Copy("status.neverSynced");
        LocalBackupStatus = _backup.LastBackupUtc is { } backupUtc
            ? Copy("status.lastBackup", CopyArgument.Date("date", new DateTimeOffset(backupUtc.ToLocalTime())))
            : Copy("status.noBackup");
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        IsAuthenticating = true;
        SetStatus("status.connecting");

        try
        {
            using var http = new HttpClient(new WinProvision.Core.Services.RequestRateLimitHandler(new SocketsHttpHandler())) { Timeout = TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WinProvision-Store", "1.0"));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var deviceRequest = new HttpRequestMessage(HttpMethod.Post, DeviceCodeEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = GitHubClientId,
                    ["scope"] = "gist offline_access"
                })
            };
            using HttpResponseMessage deviceResponse = await http.SendAsync(deviceRequest, cancellationToken);
            if (!deviceResponse.IsSuccessStatusCode)
            {
                SetStatus("status.connectionStartFailed");
                return;
            }

            DeviceCodeResponse? deviceData = await deviceResponse.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<DeviceCodeResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: cancellationToken);
            if (string.IsNullOrWhiteSpace(deviceData?.DeviceCode) || string.IsNullOrWhiteSpace(deviceData.UserCode))
            {
                SetStatus("status.loginStartFailed");
                return;
            }

            UserCode = deviceData.UserCode;
            IsWaitingForAuthorization = true;
            SetOAuthStatus("status.waitingForBrowser");
            SetStatus("status.confirmCode");

            Uri verificationUri = Uri.TryCreate(deviceData.VerificationUri, UriKind.Absolute, out Uri? returnedUri)
                && returnedUri.Scheme == Uri.UriSchemeHttps
                && returnedUri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                    ? returnedUri
                    : new Uri("https://github.com/login/device");
            VerificationUriRequested?.Invoke(this, verificationUri);

            int intervalSeconds = Math.Max(5, deviceData.Interval);
            DateTime expiresAt = DateTime.UtcNow.AddSeconds(deviceData.ExpiresIn > 0 ? deviceData.ExpiresIn : 900);
            while (DateTime.UtcNow < expiresAt)
            {
                await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), cancellationToken);
                using var pollRequest = new HttpRequestMessage(HttpMethod.Post, AccessTokenEndpoint)
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["client_id"] = GitHubClientId,
                        ["device_code"] = deviceData.DeviceCode,
                        ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code"
                    })
                };
                using HttpResponseMessage pollResponse = await http.SendAsync(pollRequest, cancellationToken);
                if (!pollResponse.IsSuccessStatusCode)
                    continue;

                TokenResponse? tokenData = await pollResponse.Content.ReadFromJsonAsync(WinProvision.Core.Services.AotJson.TypeInfo<TokenResponse>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), cancellationToken: cancellationToken);
                if (!string.IsNullOrWhiteSpace(tokenData?.AccessToken))
                {
                    SetOAuthStatus("status.authorized");
                    CloudConnectResult result = await _backup.ConnectAsync(tokenData.AccessToken, cancellationToken, tokenData.RefreshToken);
                    if (!result.Success)
                    {
                        SetStatus("status.loginFailed");
                        return;
                    }

                    Refresh();
                    SetStatus("status.linked", CopyArgument.Text("login", ConnectedLogin));
                    await RefreshCloudFilesAsync(cancellationToken);
                    return;
                }

                switch (tokenData?.Error)
                {
                    case "authorization_pending":
                        continue;
                    case "slow_down":
                        intervalSeconds += 5;
                        continue;
                    case "expired_token":
                        SetStatus("status.codeExpired");
                        return;
                    case "access_denied":
                        SetStatus("status.loginCanceled");
                        return;
                    case { Length: > 0 }:
                        SetStatus("status.loginFailed");
                        return;
                }
            }

            SetStatus("status.loginExpired");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("status.loginCanceledShort");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.Connect");
            SetSharedStatus(OperationCopy.NetworkFailure());
        }
        finally
        {
            IsAuthenticating = false;
            IsWaitingForAuthorization = false;
            UserCode = "";
            Refresh();
        }
    }

    private void CancelAuthentication() => ConnectCommand.Cancel();

    private void Disconnect()
    {
        _cloudRefreshGeneration++;
        IsLoadingCloudFiles = false;
        _backup.Disconnect();
        CloudFiles.Clear();
        SelectedCloudFile = null;
        Refresh();
        SetStatus("status.disconnected");
    }

    private async Task SaveBackupAsync(CancellationToken cancellationToken)
    {
        ProfileBackupSet snapshot = _collections.CreateSelectedBackupSnapshot();
        if (snapshot.Tabs.Count == 0 && snapshot.Provisioning is null)
        {
            SetStatus("status.noDataToBackup");
            return;
        }

        IsBusy = true;
        SetStatus("status.savingBackup");
        try
        {
            WinUiBackupSyncResult result = await _syncService.RunSyncAsync(snapshot, cancellationToken);
            Refresh();
            SetStatus(result.AlreadyRunning ? "status.backupRunning"
                : !result.LocalSucceeded ? "status.backupFailed"
                : result.CloudSucceeded ? "status.backupSynced"
                : result.CloudAttempted ? "status.backupCloudFailed"
                : "status.backupLocalSaved");
            if (result.CloudAttempted)
                await RefreshCloudFilesCoreAsync(cancellationToken, announce: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("status.backupCanceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.SaveBackup");
            SetSharedStatus(OperationCopy.Failure(WingetFailureReason.Unknown));
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private async Task RestoreFromCloudAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        SetStatus("status.loadingFiles");
        _collections.StatusText = StatusText;
        try
        {
            IReadOnlyList<CloudBackupFile> files = await _backup.ListCloudFilesAsync(cancellationToken);
            CloudBackupFile[] importable = files.Where(file => file.CanImport).ToArray();
            if (importable.Length == 0)
            {
                SetStatus("status.noCompatibleFiles");
                return;
            }
            int? selectedIndex = await _presentation.ChooseAsync(Copy("status.chooseFile"),
                importable.Select(file => Copy("status.fileOption", CopyArgument.Text("file", file.FileName), CopyArgument.Text("description", file.Description), CopyArgument.Text("collections", _copy.Plural(new("account.file.collectionCount"), file.CollectionCount)), CopyArgument.Text("apps", _copy.Plural(new("account.file.appCount"), file.AppCount)))).ToArray());
            if (selectedIndex is null || selectedIndex < 0 || selectedIndex >= importable.Length)
            {
                SetStatus("status.importCanceled");
                return;
            }
            CloudBackupFile selectedFile = importable[selectedIndex.Value];
            SetStatus("status.downloadingFile", CopyArgument.Text("file", selectedFile.FileName));
            CloudBackupDownloadResult result = await _backup.DownloadCloudFileAsync(selectedFile.FileName, cancellationToken, selectedFile.GistId);
            if (!result.Success || result.BackupSet is null)
            {
                SetSharedStatus(OperationCopy.NetworkFailure());
                return;
            }

            int imported = _collections.ImportJsonBackup(
                WinProvision.Core.Services.AotJson.Serialize(result.BackupSet, WinProvisionJsonOptions.Profile),
                selectedFile.FileName);
            SetStatus(imported == 1 ? "status.fileImported.one" : "status.fileImported.other", CopyArgument.Number("count", imported), CopyArgument.Text("file", selectedFile.FileName));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("status.restoreCanceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.RestoreFromCloud");
            SetSharedStatus(OperationCopy.NetworkFailure());
        }
        finally
        {
            IsBusy = false;
            Refresh();
            _collections.StatusText = StatusText;
        }
    }

    private async Task RefreshCloudFilesAsync(CancellationToken cancellationToken) =>
        await RefreshCloudFilesCoreAsync(cancellationToken, announce: true);

    private async Task<bool> RefreshCloudFilesCoreAsync(CancellationToken cancellationToken, bool announce)
    {
        if (!IsConnected) return false;
        int generation = ++_cloudRefreshGeneration;
        IsLoadingCloudFiles = true;
        try
        {
            var files = await _backup.ListCloudFilesAsync(cancellationToken);
            if (generation != _cloudRefreshGeneration || !IsConnected) return false;
            string? selectedName = SelectedCloudFile?.FileName;
            string? selectedGist = SelectedCloudFile?.GistId;
            CloudFiles.Clear();
            foreach (var file in files)
                CloudFiles.Add(new CloudBackupFileRow(file, _copy));
            SelectedCloudFile = CloudFiles.FirstOrDefault(file => file.FileName == selectedName && file.GistId == selectedGist)
                ?? CloudFiles.FirstOrDefault(file => file.IsPrimary && file.CanImport)
                ?? CloudFiles.FirstOrDefault(file => file.CanImport);
            if (announce)
                if (files.Count == 0) SetStatus("status.cloudFilesEmpty");
                else SetStatus(files.Count == 1 ? "status.cloudFilesFound.one" : "status.cloudFilesFound.other", CopyArgument.Number("count", files.Count));
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.RefreshCloudFiles");
            if (generation != _cloudRefreshGeneration) return false;
            CloudFiles.Clear();
            SelectedCloudFile = null;
            SetSharedStatus(OperationCopy.NetworkFailure());
            return false;
        }
        finally { if (generation == _cloudRefreshGeneration) { IsLoadingCloudFiles = false; Refresh(); } }
    }

    private async Task RestoreSelectedCloudFileAsync(CancellationToken cancellationToken)
    {
        if (SelectedCloudFile is not { CanImport: true } selected) return;
        IsBusy = true;
        try
        {
            var result = await _backup.DownloadCloudFileAsync(selected.FileName, cancellationToken, selected.GistId);
            if (!result.Success || result.BackupSet is null)
            {
                SetSharedStatus(OperationCopy.NetworkFailure());
                return;
            }
            int imported = _collections.ImportJsonBackup(AotJson.Serialize(result.BackupSet, WinProvisionJsonOptions.Profile), selected.FileName);
            SetStatus(imported == 1 ? "status.imported.one" : "status.imported.other", CopyArgument.Number("count", imported));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { SetStatus("status.importCanceled"); }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.RestoreSelectedCloudFile");
            SetStatus("status.importFailed");
        }
        finally { IsBusy = false; Refresh(); }
    }

    private async Task DeleteSelectedCloudFileAsync(CancellationToken cancellationToken)
    {
        if (SelectedCloudFile is not { } selected) return;
        bool confirmed = await _presentation.ConfirmAsync(Copy("confirm.deleteFile.title"),
            Copy("confirm.deleteFile.message", CopyArgument.Text("file", selected.FileName)), Copy("action.deleteSelected"));
        if (!confirmed) return;
        IsBusy = true;
        try
        {
            var result = await _backup.DeleteCloudFileAsync(selected.FileName, cancellationToken, selected.GistId);
            if (!result.Success)
            {
                SetSharedStatus(OperationCopy.NetworkFailure());
                return;
            }
            CloudFiles.Remove(selected);
            SelectedCloudFile = CloudFiles.FirstOrDefault(file => file.CanImport);
            SetStatus("status.fileDeleted", CopyArgument.Text("file", selected.FileName));
            Refresh();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { SetStatus("status.deleteCanceled"); }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.DeleteSelectedCloudFile");
            SetStatus("status.deleteFailed");
        }
        finally { IsBusy = false; Refresh(); }
    }

    private async Task DeleteAllAppGistsAsync(CancellationToken cancellationToken)
    {
        bool confirmed = await _presentation.ConfirmAsync(Copy("confirm.deleteAll.title"), Copy("confirm.deleteAll.message"), Copy("action.deleteAll"));
        if (!confirmed) return;
        IsBusy = true;
        try
        {
            var result = await _backup.DeleteAllAppGistsAsync(cancellationToken);
            if (result.Error is null)
                SetStatus(result.DeletedCount == 1 ? "status.deleted.one" : "status.deleted.other",
                    CopyArgument.Number("count", result.DeletedCount));
            else
                SetStatus("status.deleteFailed");
            if (await RefreshCloudFilesCoreAsync(cancellationToken, announce: false))
            {
                if (result.Error is null && CloudFiles.Count > 0)
                    SetStatus("status.filesRemain.other", CopyArgument.Number("count", CloudFiles.Count));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { SetStatus("status.deleteCanceled"); }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.DeleteAllAppGists");
            SetStatus("status.deleteAllFailed");
        }
        finally { IsBusy = false; }
    }

    private async Task ImportJsonAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        SetStatus("status.selectFile");
        try
        {
            string? path = await _presentation.PickOpenAsync();
            if (path is null)
                return;

            string json = await File.ReadAllTextAsync(path, cancellationToken);
            int imported = _collections.ImportJsonBackup(json, Path.GetFileNameWithoutExtension(path));
            SetStatus(imported == 1 ? "status.imported.one" : "status.imported.other", CopyArgument.Number("count", imported));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("status.importCanceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.ImportJson");
            SetStatus("status.importFailed");
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private async Task ExportJsonAsync(CancellationToken cancellationToken)
    {
        ProfileBackupSet snapshot = _collections.CreateBackupSnapshot();
        if (snapshot.Tabs.Count == 0 && snapshot.Provisioning is null)
        {
            SetStatus("status.exportEmpty");
            return;
        }

        IsBusy = true;
        try
        {
            string? path = await _presentation.PickSaveAsync("perfil-completo", ".json");
            if (path is null)
                return;

            string json = WinProvision.Core.Services.AotJson.Serialize(snapshot, WinProvisionJsonOptions.Profile);
            await AtomicFile.WriteAllTextAsync(path, json, cancellationToken);
            SetStatus("status.exported", CopyArgument.Text("file", Path.GetFileName(path)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("status.exportCanceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Error(exception, "AccountSyncViewModel.ExportJson");
            SetStatus("status.exportFailed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    internal sealed partial class DeviceCodeResponse
    {
        [JsonPropertyName("device_code")] public string? DeviceCode { get; set; }
        [JsonPropertyName("user_code")] public string? UserCode { get; set; }
        [JsonPropertyName("verification_uri")] public string? VerificationUri { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("interval")] public int Interval { get; set; }
    }

    internal sealed partial class TokenResponse
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ConnectCommand.Cancel();
    }
}
