using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Copy;
using WinProvision.Store.Services;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class LanInstallerOptionViewModel : ObservableObject
{
    private readonly ICopyProvider _copy;
    internal LanCachedInstaller? CachedInstaller { get; }
    private LanInstallerEntry Installer { get; }
    public string FileName => Installer.File;
    public string PackageId => Installer.PackageId;
    public string? Version => LanInstallerMetadataReader.NormalizeVersion(
        CachedInstaller?.Metadata?.Version ?? Installer.Version);
    public string DisplayName => CachedInstaller?.Metadata?.Name ?? LanInstallerMetadataReader.CleanFileName(Path.GetFileNameWithoutExtension(Installer.File));
    public string Sha256 => Installer.Sha256;
    public string DetectedType => CachedInstaller?.Detection.DisplayName ?? "Não detectado";
    public bool HashVerified => CachedInstaller?.HashVerified == true;
    public string TypeBadge => DetectedType switch
    {
        "MSI" => "MSI",
        "NSIS" => "NSIS",
        "Inno Setup" => "Inno",
        "WiX Burn" => "Burn",
        "InstallShield" => "InstallShield",
        _ => "EXE"
    };
    public string HashStatus => _copy.Get(new(CachedInstaller?.HashVerified == true ? "lan.details.hashVerified" : "lan.details.hashUnverified"));
    public string HashDetail => _copy.Get(new("lan.details.hashValue"), CopyArgument.Text("status", HashStatus), CopyArgument.Text("hash", Sha256));
    public bool HasValidSignature => Signature.StartsWith("Assinatura Authenticode válida", StringComparison.OrdinalIgnoreCase);
    public string SignatureStatus => _copy.Get(new(HasValidSignature ? "lan.details.signatureVerified" : "lan.details.signatureUnverified"));
    public string DetailsTitle => _copy.Get(new("lan.details.title"));
    public string FileLabel => _copy.Get(new("lan.details.file"));
    public string HashLabel => _copy.Get(new("lan.details.hash"));
    public string SignatureLabel => _copy.Get(new("lan.details.signature"));
    public string ZoneLabel => _copy.Get(new("lan.details.zone"));
    public string RemoveZoneLabel => _copy.Get(new("lan.details.removeZone"));
    public string ArgumentsLabel => _copy.Get(new("lan.details.arguments"));
    public string TimeoutLabel => _copy.Get(new("lan.details.timeout"));
    private string _statusKey = "lan.client.installReady";
    public string ArgumentsOrigin => _copy.Get(new(_argumentsEdited ? "lan.details.origin.manual" : _initialArguments.Source switch
    {
        LanInstallerArgumentSource.Server => "lan.details.origin.server",
        LanInstallerArgumentSource.Manifest => "lan.details.origin.manifest",
        LanInstallerArgumentSource.Zip => "lan.details.origin.archive",
        LanInstallerArgumentSource.Collection => "lan.details.origin.collection",
        LanInstallerArgumentSource.TypeDefault => "lan.details.origin.default",
        _ => "lan.details.origin.none"
    }));
    public string SupportStatus => !CanInstall
        ? _copy.Get(new("lan.client.installBlocked"))
        : _copy.Get(new("lan.client.installReady"));
    public bool CanEditArguments => _allowManualArguments;
    public bool CanInstall => CachedInstaller is not null && CachedInstaller.TypeMatches && CachedInstaller.HashVerified
        && LanInstallerValidation.IsSafeSilentArguments(SilentArguments);
    public bool IsVersionVisible => Version is not null;
    private LanInstallerArguments _initialArguments;
    private readonly LanInstallerKind _installerKind;
    private bool _allowManualArguments;
    private bool _argumentsEdited;
    private string _silentArguments = string.Empty;
    public string SilentArguments
    {
        get => _silentArguments;
        set
        {
            if (!SetProperty(ref _silentArguments, value))
                return;
            if (!_allowManualArguments)
            {
                _silentArguments = _initialArguments.Value ?? string.Empty;
                OnPropertyChanged(nameof(SilentArguments));
                OnPropertyChanged(nameof(ArgumentsOrigin));
                OnPropertyChanged(nameof(SupportStatus));
                OnPropertyChanged(nameof(CanInstall));
                return;
            }
            _argumentsEdited = true;
            OnPropertyChanged(nameof(ArgumentsOrigin));
            OnPropertyChanged(nameof(SupportStatus));
            OnPropertyChanged(nameof(CanInstall));
            _statusKey = CanInstall ? "lan.client.installReady" : "lan.client.installFailed";
            Status = _copy.Get(new(_statusKey));
        }
    }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial string Signature { get; set; } = "Assinatura ainda não verificada.";
    [ObservableProperty] public partial bool HasZoneIdentifier { get; set; }
    [ObservableProperty] public partial bool RemoveZoneIdentifier { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = string.Empty;
    [ObservableProperty] public partial int TimeoutSeconds { get; set; } = 7200;

    public LanInstallerOptionViewModel(
        LanCachedInstaller installer,
        LanInstallerSecurityInfo security,
        ICopyProvider copy,
        bool allowManualArguments = true,
        bool allowExternalArguments = true)
    {
        _copy = copy;
        CachedInstaller = installer;
        Installer = installer.Availability.Installer;
        _installerKind = installer.Detection.Kind;
        _allowManualArguments = allowManualArguments;
        _initialArguments = LanInstallerArgumentsPolicy.Resolve(
            installer.Detection.Kind,
            installer.Availability.Installer.SilentArgs,
            manualArguments: null,
            externalSource: installer.Availability.Installer.SilentSource,
            allowManualArguments: allowManualArguments,
            allowExternalArguments: allowExternalArguments);
        _silentArguments = _initialArguments.Value ?? string.Empty;
        IsSelected = LanInstallerSelectionPolicy.SelectByDefault(
            installer.HashVerified,
            installer.TypeMatches,
            installer.Availability.SilentSupported,
            LanInstallerValidation.IsSafeSilentArguments(_silentArguments));
        Signature = security.Signature;
        HasZoneIdentifier = security.HasZoneIdentifier;
        _statusKey = installer.Availability.UnsupportedReason is null && installer.TypeMatches
            ? "lan.client.installReady" : "lan.client.installBlocked";
        Status = _copy.Get(new(_statusKey));
    }

    public LanInstallerOptionViewModel(
        LanInstallerSyncItem item,
        ICopyProvider copy,
        bool allowManualArguments = true,
        bool allowExternalArguments = true)
    {
        _copy = copy;
        Installer = item.Installer;
        _installerKind = LanInstallerKind.Unknown;
        _allowManualArguments = allowManualArguments;
        _initialArguments = LanInstallerArgumentsPolicy.Resolve(LanInstallerKind.Unknown,
            item.Installer.SilentArgs,
            manualArguments: null,
            externalSource: item.Installer.SilentSource,
            allowManualArguments: allowManualArguments,
            allowExternalArguments: allowExternalArguments);
        _silentArguments = _initialArguments.Value ?? string.Empty;
        IsSelected = false;
        Signature = _copy.Get(new("lan.details.signatureUnverified"));
        _statusKey = "lan.client.installFailed";
        Status = _copy.Get(new(_statusKey));
    }

    public void RefreshCopy()
    {
        OnPropertyChanged(nameof(HashStatus));
        OnPropertyChanged(nameof(HashDetail));
        OnPropertyChanged(nameof(SignatureStatus));
        OnPropertyChanged(nameof(DetailsTitle));
        OnPropertyChanged(nameof(FileLabel));
        OnPropertyChanged(nameof(HashLabel));
        OnPropertyChanged(nameof(SignatureLabel));
        OnPropertyChanged(nameof(ZoneLabel));
        OnPropertyChanged(nameof(RemoveZoneLabel));
        OnPropertyChanged(nameof(ArgumentsLabel));
        OnPropertyChanged(nameof(TimeoutLabel));
        OnPropertyChanged(nameof(ArgumentsOrigin));
        OnPropertyChanged(nameof(SupportStatus));
        Status = _copy.Get(new(_statusKey));
    }

    public void UpdateArgumentPreferences(bool allowManualArguments, bool allowExternalArguments)
    {
        _allowManualArguments = allowManualArguments;
        _initialArguments = LanInstallerArgumentsPolicy.Resolve(
            _installerKind,
            Installer.SilentArgs,
            manualArguments: null,
            externalSource: Installer.SilentSource,
            allowManualArguments: allowManualArguments,
            allowExternalArguments: allowExternalArguments);
        if (!_argumentsEdited || !allowManualArguments)
        {
            _argumentsEdited = false;
            SilentArguments = _initialArguments.Value ?? string.Empty;
        }
        OnPropertyChanged(nameof(CanEditArguments));
    }
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class LanServedInstallerViewModel(LanServedInstaller installer) : ObservableObject
{
    public string Name { get; } = installer.Name;
    public string File { get; } = installer.File;
    public string? Version { get; } = installer.Version;
    public string Type { get; } = installer.InstallerType;
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class LanRequestLogViewModel(LanRequestLog entry) : ObservableObject
{
    public string Timestamp { get; } = entry.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
    public string IpAddress { get; } = entry.IpAddress;
    public string File { get; } = entry.File;
    public string StatusCode { get; } = entry.StatusCode.ToString(CultureInfo.InvariantCulture);
}

public sealed partial class SettingsViewModel
{
    private string LanText(string key, params CopyArgument[] arguments) => _copy.Get(new($"lan.{key}"), arguments);
    private string LanPlural(string key, decimal count, params CopyArgument[] arguments) => _copy.Plural(new($"lan.{key}"), count, arguments);

    private LanProvisioningService? _lanProvisioning;
    private IClipboardService? _lanClipboard;
    private IUiDispatcher? _lanDispatcher;
    private bool _lanSettingsInitialized;

    private void LanCopy_Changed(object? sender, EventArgs e)
    {
        if (!_lanSettingsInitialized)
        {
            NotifyLanSelection();
            OnPropertyChanged(nameof(LanClientTokenVisibilityLabel));
            OnPropertyChanged(nameof(LanServerTokenVisibilityLabel));
            return;
        }
        LanServerStatus = IsLanServerRunning
            ? LanText("server.running", CopyArgument.Number("port", _lanProvisioning?.ActivePort ?? 0))
            : LanText("server.stopped");
        LanConnectionStatus = IsLanConnected ? LanPlural("client.connected", LanClientInstallers.Count) : LanText("client.disconnected");
        LanClientStatus = LanText("client.connectionRequired");
        foreach (LanInstallerOptionViewModel item in LanClientInstallers)
            item.RefreshCopy();
        NotifyLanSelection();
    }

    [ObservableProperty] public partial string LanServerFolder { get; set; } = string.Empty;
    [ObservableProperty] public partial string LanServerPort { get; set; } = "8080";
    [ObservableProperty] public partial string LanServerToken { get; set; } = string.Empty;
    [ObservableProperty] public partial string LanServerStatus { get; set; } = "";
    [ObservableProperty] public partial string LanPrivateAddressesText { get; set; } = "";
    [ObservableProperty] public partial string LanPrimaryAddress { get; set; } = "";
    public string LanPrimaryAddressDisplay => LanPrimaryAddress.Replace("http://", "", StringComparison.OrdinalIgnoreCase);
    [ObservableProperty] public partial bool IsLanServerRunning { get; set; }
    [ObservableProperty] public partial string LanClientAddress { get; set; } = string.Empty;
    [ObservableProperty] public partial string LanClientToken { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsLanClientTokenVisible { get; set; }
    [ObservableProperty] public partial bool IsLanServerTokenVisible { get; set; }
    [ObservableProperty] public partial bool RememberLanServer { get; set; }
    [ObservableProperty] public partial bool IsLanConnected { get; set; }
    [ObservableProperty] public partial string LanConnectionStatus { get; set; } = "";
    public string LanClientTokenVisibilityLabel => _copy.Get(new(IsLanClientTokenVisible ? "lan.action.hideCode" : "lan.action.showCode"));
    public string LanServerTokenVisibilityLabel => _copy.Get(new(IsLanServerTokenVisible ? "lan.action.hideCode" : "lan.action.showCode"));
    public string LanEmptyTitle => _describe.EmptyState("lan.installers").Title;
    public string LanEmptySubtitle => _describe.EmptyState("lan.installers").Subtitle ?? string.Empty;
    public string LanServerSectionTitle => LanText("ui.serverSection");
    public string LanClientSectionTitle => LanText("ui.clientSection");
    public string LanFolderTitle => LanText("ui.folderTitle");
    public string LanServerAddressTitle => LanText("ui.serverAddressTitle");
    public string LanServerAddressHint => LanText("ui.serverAddressHint");
    public string LanOtherAddressesTitle => LanText("ui.otherAddresses");
    public string LanNetworkAdaptersTitle => LanText("ui.networkAdapters");
    public string LanConnectionCodeTitle => LanText("ui.connectionCode");
    public string LanAccessCodeTitle => LanText("ui.accessCode");
    public string LanAccessCodeHint => LanText("ui.accessCodeHint");
    public string LanStopServerToCreateCode => LanText("ui.stopServerToCreateCode");
    public string LanServedItemsTitle => LanText("ui.servedItems");
    public string LanIndexedItemsTitle => LanText("ui.indexedItems");
    public string LanActivityTitle => LanText("ui.activity");
    public string LanTechnicalDetailsTitle => LanText("ui.technicalDetails");
    public string LanRecentActivityTitle => LanText("ui.recentRequests");
    public string LanAdvancedTitle => LanText("ui.advanced");
    public string LanPortTitle => LanText("ui.port");
    public string LanRememberServerTitle => LanText("ui.rememberServer");
    public string LanEnabledText => LanText("ui.enabled");
    public string LanDisabledText => LanText("ui.disabled");
    public string LanClientAddressTitle => LanText("ui.clientAddress");
    public string LanClientAddressHint => LanText("ui.clientAddressHint");
    public string LanSyncTitle => LanText("ui.syncTitle");
    public string LanSyncProgressTitle => LanText("ui.syncProgress");
    public string LanInstallTitle => LanText("ui.installTitle");
    public string LanInstallProgressTitle => LanText("ui.installProgress");
    public string LanActionStart => LanText("action.start");
    public string LanActionStop => LanText("action.stop");
    public string LanActionChooseFolder => LanText("action.chooseFolder");
    public string LanActionCopy => LanText("action.copy");
    public string LanActionCopyCode => LanText("action.copyCode");
    public string LanActionPasteCode => LanText("action.pasteCode");
    public string LanActionConnect => LanText("action.connect");
    public string LanActionSync => LanText("action.sync");
    public string LanActionGenerateCode => LanText("action.generateCode");
    public string LanActionSelectAll => LanText("action.selectAll");
    public string LanActionOpenLogs => LanText("action.openLogs");
    public string LanAccessCodeHiddenName => LanText("ui.accessCodeHidden");
    public string InstallLanPackagesLabel => _copy.Plural(new("lan.action.installSelected"), SelectedLanInstallerCount);
    [ObservableProperty] public partial int LanSyncProgress { get; set; }
    [ObservableProperty] public partial string LanSyncFile { get; set; } = string.Empty;
    [ObservableProperty] public partial int LanInstallProgress { get; set; }
    [ObservableProperty] public partial string LanInstallCurrentItem { get; set; } = string.Empty;
    [ObservableProperty] public partial string LanClientStatus { get; set; } = "";
    [ObservableProperty] public partial bool IsLanBusy { get; private set; }
    [ObservableProperty] public partial bool HasLanInstallers { get; private set; }

    public ObservableCollection<LanRequestLogViewModel> LanRequestLog { get; } = new();
    public ObservableCollection<LanInstallerOptionViewModel> LanClientInstallers { get; } = new();
    public ObservableCollection<LanServedInstallerViewModel> LanServedInstallers { get; } = new();
    public ObservableCollection<string> LanOtherAddresses { get; } = new();
    public int SelectedLanInstallerCount => LanClientInstallers.Count(item => item.IsSelected && item.CanInstall);
    public int SelectedLanInstallerUnsignedCount => LanClientInstallers.Count(item =>
        item.IsSelected && !item.HasValidSignature);
    public bool CanStartLanServer => !IsLanBusy && !IsLanServerRunning;
    public bool CanStopLanServer => !IsLanBusy && IsLanServerRunning;
    public bool CanRunLanClient => !IsLanBusy;

    private AsyncRelayCommand? _pickLanFolderCommand;
    public IAsyncRelayCommand PickLanFolderCommand => _pickLanFolderCommand ??= new AsyncRelayCommand(PickLanFolderAsync, () => !IsLanBusy);
    private RelayCommand? _generateLanTokenCommand;
    public IRelayCommand GenerateLanTokenCommand => _generateLanTokenCommand ??= new RelayCommand(GenerateLanToken, () => !IsLanBusy && !IsLanServerRunning);
    private RelayCommand? _copyLanTokenCommand;
    public IRelayCommand CopyLanTokenCommand => _copyLanTokenCommand ??= new RelayCommand(CopyLanToken, () => !string.IsNullOrEmpty(LanServerToken));
    private AsyncRelayCommand? _startLanServerCommand;
    public IAsyncRelayCommand StartLanServerCommand => _startLanServerCommand ??= new AsyncRelayCommand(StartLanServerAsync, () => CanStartLanServer);
    private AsyncRelayCommand? _stopLanServerCommand;
    public IAsyncRelayCommand StopLanServerCommand => _stopLanServerCommand ??= new AsyncRelayCommand(StopLanServerAsync, () => CanStopLanServer);
    private AsyncRelayCommand? _testLanConnectionCommand;
    public IAsyncRelayCommand TestLanConnectionCommand => _testLanConnectionCommand ??= new AsyncRelayCommand(TestLanConnectionAsync, () => CanRunLanClient);
    private AsyncRelayCommand? _connectLanClientCommand;
    public IAsyncRelayCommand ConnectLanClientCommand => _connectLanClientCommand ??= new AsyncRelayCommand(ConnectLanClientAsync, () => CanRunLanClient);
    private RelayCommand? _copyLanServerAddressCommand;
    public IRelayCommand CopyLanServerAddressCommand => _copyLanServerAddressCommand ??= new RelayCommand(CopyLanServerAddress, () => !string.IsNullOrEmpty(LanPrimaryAddress) && !LanPrimaryAddress.StartsWith("Nenhum", StringComparison.Ordinal));
    private RelayCommand? _copyLanConnectionCodeCommand;
    public IRelayCommand CopyLanConnectionCodeCommand => _copyLanConnectionCodeCommand ??= new RelayCommand(CopyLanConnectionCode, () => !string.IsNullOrEmpty(LanServerToken) && !LanPrimaryAddress.StartsWith("Nenhum", StringComparison.Ordinal));
    private AsyncRelayCommand? _pasteLanConnectionCodeCommand;
    public IAsyncRelayCommand PasteLanConnectionCodeCommand => _pasteLanConnectionCodeCommand ??= new AsyncRelayCommand(PasteLanConnectionCodeAsync, () => !IsLanBusy);
    private RelayCommand? _toggleAllLanInstallersCommand;
    public IRelayCommand ToggleAllLanInstallersCommand => _toggleAllLanInstallersCommand ??= new RelayCommand(ToggleAllLanInstallers, () => LanClientInstallers.Any(item => item.CanInstall));
    private AsyncRelayCommand? _syncLanFolderCommand;
    public IAsyncRelayCommand SyncLanFolderCommand => _syncLanFolderCommand ??= new AsyncRelayCommand(SyncLanFolderAsync, () => CanRunLanClient);
    private AsyncRelayCommand? _installLanPackagesCommand;
    public IAsyncRelayCommand InstallLanPackagesCommand => _installLanPackagesCommand ??= new AsyncRelayCommand(InstallLanPackagesAsync, () => CanRunLanClient && LanClientInstallers.Any(item => item.CanInstall && item.IsSelected));
    private RelayCommand? _toggleLanClientTokenCommand;
    public IRelayCommand ToggleLanClientTokenCommand => _toggleLanClientTokenCommand ??= new RelayCommand(() => IsLanClientTokenVisible = !IsLanClientTokenVisible);
    private RelayCommand? _toggleLanServerTokenCommand;
    public IRelayCommand ToggleLanServerTokenCommand => _toggleLanServerTokenCommand ??= new RelayCommand(() => IsLanServerTokenVisible = !IsLanServerTokenVisible);

    internal void ConfigureLanProvisioning(LanProvisioningService? service, IClipboardService? clipboard, IUiDispatcher? dispatcher)
    {
        _copy.Changed -= LanCopy_Changed;
        _copy.Changed += LanCopy_Changed;
        _lanProvisioning = service;
        _lanClipboard = clipboard;
        _lanDispatcher = dispatcher;
        LanClientInstallers.CollectionChanged += OnLanInstallersChanged;
        if (service is not null)
            service.RequestCompleted += OnLanRequestCompleted;
    }

    public void InitializeLanSettings()
    {
        if (_lanSettingsInitialized || _lanProvisioning is null)
            return;
        _lanSettingsInitialized = true;
        LanServerToken = _lanProvisioning.ServerToken ?? string.Empty;
        LanClientConnection? savedConnection = LanTokenStorage.LoadClientConnection();
        if (savedConnection is not null)
        {
            LanClientAddress = savedConnection.Address;
            LanClientToken = savedConnection.Token;
            RememberLanServer = true;
        }
        else
            LanClientToken = _lanProvisioning.ClientToken ?? string.Empty;
        RefreshLanAddresses();
        IsLanServerRunning = _lanProvisioning.IsServerRunning;
        LanServerStatus = IsLanServerRunning
            ? LanText("server.running", CopyArgument.Number("port", _lanProvisioning.ActivePort ?? 0))
            : LanText("server.stopped");
        LanConnectionStatus = LanText("client.disconnected");
        LanClientStatus = LanText("client.connectionRequired");
        NotifyLanCommands();
    }

    partial void OnLanServerPortChanged(string value)
    {
        RefreshLanAddresses();
    }

    partial void OnLanServerTokenChanged(string value)
    {
        _copyLanTokenCommand?.NotifyCanExecuteChanged();
        _copyLanConnectionCodeCommand?.NotifyCanExecuteChanged();
    }
    partial void OnLanPrimaryAddressChanged(string value)
    {
        OnPropertyChanged(nameof(LanPrimaryAddressDisplay));
        _copyLanServerAddressCommand?.NotifyCanExecuteChanged();
        _copyLanConnectionCodeCommand?.NotifyCanExecuteChanged();
    }
    partial void OnIsLanClientTokenVisibleChanged(bool value) => OnPropertyChanged(nameof(LanClientTokenVisibilityLabel));
    partial void OnIsLanServerTokenVisibleChanged(bool value) => OnPropertyChanged(nameof(LanServerTokenVisibilityLabel));
    partial void OnIsLanServerRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStartLanServer));
        OnPropertyChanged(nameof(CanStopLanServer));
        NotifyLanCommands();
    }
    partial void OnIsLanBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanStartLanServer));
        OnPropertyChanged(nameof(CanStopLanServer));
        OnPropertyChanged(nameof(CanRunLanClient));
        NotifyLanCommands();
    }
    private void RefreshLanAddresses()
    {
        if (_lanProvisioning is null)
            return;
        LanNetworkAddress[] addresses = _lanProvisioning.NetworkAddresses.ToArray();
        LanNetworkAddress? primary = addresses.FirstOrDefault(item => !item.IsVirtual);
        LanPrimaryAddress = primary is null
            ? LanText("empty.serverAddress")
            : $"http://{FormatLanHost(primary.Address)}:{LanServerPort}";
        LanOtherAddresses.Clear();
        foreach (LanNetworkAddress item in addresses.Where(item => item.IsVirtual || item != primary))
            LanOtherAddresses.Add($"{item.InterfaceName}: {FormatLanHost(item.Address)}:{LanServerPort}");
        LanPrivateAddressesText = string.Join(Environment.NewLine,
            (primary is null ? [] : new[] { LanPrimaryAddress }).Concat(LanOtherAddresses));
    }

    private static string FormatLanHost(string address) =>
        IPAddress.TryParse(address, out IPAddress? parsed) && parsed.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            ? $"[{address}]"
            : address;
    private async Task PickLanFolderAsync()
    {
        try
        {
            if (await _presentation.PickFolderAsync() is { } folder)
                LanServerFolder = folder;
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.PickFolder");
            LanServerStatus = LanText("server.folderFailed");
        }
    }

    private void GenerateLanToken()
    {
        if (_lanProvisioning is null)
            return;
        try
        {
            LanServerToken = _lanProvisioning.GenerateServerToken();
            LanServerStatus = LanText("server.tokenCreated");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.GenerateToken");
            LanServerStatus = LanText("server.tokenFailed");
        }
    }

    private void CopyLanToken()
    {
        if (string.IsNullOrEmpty(LanServerToken))
            return;
        LanServerStatus = _lanClipboard?.TrySetText(LanServerToken) == true
            ? LanText("server.tokenCopied")
            : LanText("server.copyFailed");
    }

    private async Task StartLanServerAsync(CancellationToken token)
    {
        if (_lanProvisioning is null)
            return;
        if (!int.TryParse(LanServerPort, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < 1 or > 65535)
        {
            LanServerStatus = LanText("server.portInvalid");
            return;
        }
        if (string.IsNullOrWhiteSpace(LanServerFolder) || !Directory.Exists(LanServerFolder))
        {
            LanServerStatus = LanText("server.folderRequired");
            return;
        }

        SetLanBusy(true);
        try
        {
            await _lanProvisioning.StartServerAsync(LanServerFolder, port, token);
            IsLanServerRunning = true;
            LanServerToken = _lanProvisioning.ServerToken ?? LanServerToken;
            IReadOnlyList<LanServedInstaller> served = await _lanProvisioning.GetServedInstallersAsync(LanServerFolder, token);
            LanServedInstallers.Clear();
            foreach (LanServedInstaller installer in served)
                LanServedInstallers.Add(new LanServedInstallerViewModel(installer));
            LanServerStatus = LanPlural("server.started", served.Count, CopyArgument.Number("port", port));
        }
        catch (Exception exception) when (exception is HttpListenerException or Win32Exception or InvalidOperationException
            or IOException or UnauthorizedAccessException or ArgumentException)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.StartServer");
            LanServerStatus = exception is HttpListenerException
                ? LanText("server.invalidPort")
                : _copy.Get(OperationCopy.NetworkFailure());
        }
        finally { SetLanBusy(false); }
    }

    private async Task StopLanServerAsync(CancellationToken token)
    {
        if (_lanProvisioning is null)
            return;
        SetLanBusy(true);
        try
        {
            await _lanProvisioning.StopServerAsync(token);
            IsLanServerRunning = false;
            LanServerStatus = LanText("server.stopped");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.StopServer");
            IsLanServerRunning = _lanProvisioning.IsServerRunning;
            LanServerStatus = LanText("server.stopFailed");
        }
        finally { SetLanBusy(false); }
    }

    private async Task TestLanConnectionAsync(CancellationToken token)
    {
        if (_lanProvisioning is null)
            return;
        if (string.IsNullOrWhiteSpace(LanClientAddress) || string.IsNullOrWhiteSpace(LanClientToken))
        {
            LanClientStatus = LanText("client.connectionRequired");
            return;
        }
        SetLanBusy(true);
        try
        {
            await _lanProvisioning.TestConnectionAsync(LanClientAddress, LanClientToken, token);
            LanClientStatus = LanText("client.connectionVerified");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.TestConnection");
            LanClientStatus = _copy.Get(OperationCopy.NetworkFailure());
        }
        finally { SetLanBusy(false); }
    }

    private async Task ConnectLanClientAsync(CancellationToken token)
    {
        if (_lanProvisioning is null)
            return;
        if (string.IsNullOrWhiteSpace(LanClientAddress) || string.IsNullOrWhiteSpace(LanClientToken))
        {
            LanClientStatus = LanText("client.connectionRequired");
            return;
        }

        SetLanBusy(true);
        IsLanConnected = false;
        LanClientStatus = LanText("client.connecting");
        try
        {
            await _lanProvisioning.TestConnectionAsync(LanClientAddress, LanClientToken, token);
            if (RememberLanServer)
                _lanProvisioning.SaveClientConnection(LanClientAddress.TrimEnd('/'), LanClientToken);
            else
                _lanProvisioning.ForgetClientConnection();
            await SynchronizeLanFolderCoreAsync(token);
            IsLanConnected = true;
            LanConnectionStatus = LanPlural("client.connected", LanClientInstallers.Count);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
            or ArgumentException or InvalidOperationException)
        {
            IsLanConnected = false;
            LanConnectionStatus = LanText("client.disconnected");
            WinProvisionLog.Warning(exception, "Settings.Lan.Connect");
            LanClientStatus = _copy.Get(OperationCopy.NetworkFailure());
        }
        finally { SetLanBusy(false); }
    }

    private async Task SyncLanFolderAsync(CancellationToken token)
    {
        if (_lanProvisioning is null)
            return;
        SetLanBusy(true);
        try { await SynchronizeLanFolderCoreAsync(token); }
        finally { SetLanBusy(false); }
    }

    private async Task SynchronizeLanFolderCoreAsync(CancellationToken token)
    {
        if (_lanProvisioning is null || string.IsNullOrWhiteSpace(LanClientAddress) || string.IsNullOrWhiteSpace(LanClientToken))
            throw new InvalidOperationException(LanText("client.connectionRequired"));
        LanClientInstallers.Clear();
        LanSyncProgress = 0;
        LanSyncFile = LanText("client.syncing");
        try
        {
            var progress = new Progress<LanDownloadProgress>(item =>
            {
                LanSyncFile = LanText("client.syncProgress", CopyArgument.Number("percent", item.TotalBytes is > 0
                    ? (decimal)Math.Clamp(item.BytesReceived * 100d / item.TotalBytes.Value, 0, 100) : 0));
                LanSyncProgress = item.TotalBytes is > 0
                    ? (int)Math.Clamp(item.BytesReceived * 100d / item.TotalBytes.Value, 0, 100)
                    : 0;
            });
            LanSyncResult result = await _lanProvisioning.SyncAsync(LanClientAddress, LanClientToken, progress, token);
            (bool allowManualArguments, bool allowExternalArguments) = GetLanArgumentPreferences();
            IReadOnlyList<LanInstallerSyncItem> syncItems = result.Items
                ?? result.Installers.Select(installer => new LanInstallerSyncItem(installer.Availability.Installer,
                    installer, _copy.Get(new("lan.client.syncedItem")))).ToArray();
            foreach (LanInstallerSyncItem item in syncItems)
            {
                if (item.CachedInstaller is null)
                {
                    LanClientInstallers.Add(new LanInstallerOptionViewModel(item, _copy, allowManualArguments, allowExternalArguments));
                    continue;
                }
                LanInstallerSecurityInfo security = item.CachedInstaller.SecurityInfo
                    ?? new LanInstallerSecurityInfo(item.CachedInstaller.Availability.Installer.Sha256,
                        _copy.Get(new("lan.details.signatureUnverified")), false);
                LanClientInstallers.Add(new LanInstallerOptionViewModel(
                    item.CachedInstaller, security, _copy, allowManualArguments, allowExternalArguments));
            }

            int total = syncItems.Count;
            int synced = syncItems.Count(item => item.CachedInstaller is not null);
            LanSyncFile = string.Empty;
            LanClientStatus = total == 0
                ? _describe.EmptyState("lan.installers").Title
                : LanPlural("client.synced", synced, CopyArgument.Number("total", total));
            _installLanPackagesCommand?.NotifyCanExecuteChanged();
            NotifyLanSelection();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.Synchronize");
            LanSyncFile = string.Empty;
            LanClientStatus = _copy.Get(OperationCopy.NetworkFailure());
            throw;
        }
    }

    private (bool AllowManualArguments, bool AllowExternalArguments) GetLanArgumentPreferences() =>
        (_elevationPreferences.GetBoolean("allowManualSilentArguments", defaultValue: true),
            _elevationPreferences.GetBoolean("allowImportedSilentArguments", defaultValue: true));

    private void ApplyLanArgumentPreferences()
    {
        (bool allowManualArguments, bool allowExternalArguments) = GetLanArgumentPreferences();
        foreach (LanInstallerOptionViewModel option in LanClientInstallers)
            option.UpdateArgumentPreferences(allowManualArguments, allowExternalArguments);
    }

    private async Task PasteLanConnectionCodeAsync(CancellationToken token)
    {
        if (_lanClipboard is null)
            return;
        string? code = await _lanClipboard.TryGetTextAsync();
        if (!LanConnectionCode.TryDecode(code, out LanClientConnection? connection) || connection is null)
        {
            LanClientStatus = LanText("client.connectionInvalid");
            return;
        }
        LanClientAddress = connection.Address;
        LanClientToken = connection.Token;
        RememberLanServer = true;
        LanClientStatus = LanText("client.connectionFilled");
    }

    private void CopyLanConnectionCode()
    {
        if (string.IsNullOrEmpty(LanServerToken) || LanPrimaryAddress.StartsWith("Nenhum", StringComparison.Ordinal))
            return;
        try
        {
            string code = LanConnectionCode.Encode(LanPrimaryAddress, LanServerToken);
            LanServerStatus = _lanClipboard?.TrySetText(code) == true
            ? LanText("server.tokenCopied")
            : LanText("server.copyFailed");
        }
        catch (ArgumentException)
        {
            LanServerStatus = LanText("server.copyFailed");
        }
    }

    private void CopyLanServerAddress()
    {
        if (_lanClipboard?.TrySetText(LanPrimaryAddress) != true)
            LanServerStatus = LanText("server.addressCopyFailed");
    }

    private async Task InstallLanPackagesAsync(CancellationToken token)
    {
        if (_lanProvisioning is null)
            return;

        List<LanInstallerInstallRequest> selected = [];
        int unsignedCount = 0;
        int batchCompleted = 0;
        try
        {
            await InvokeLanUiAsync(() =>
            {
                selected = LanClientInstallers
                    .Where(item => item.IsSelected && item.CanInstall && item.CachedInstaller is not null)
                    .Select(item =>
                    {
                        LanCachedInstaller cached = item.CachedInstaller
                            ?? throw new InvalidOperationException("O instalador selecionado não está no cache local.");
                        LanInstallerEntry installer = cached.Availability.Installer;
                        return new LanInstallerInstallRequest(
                            cached.LocalPath,
                            installer.File,
                            installer.PackageId,
                            installer.Version,
                            installer.Sha256,
                            installer.InstallerType ?? string.Empty,
                            installer.Scope,
                            item.SilentArguments,
                            item.HasZoneIdentifier,
                            item.RemoveZoneIdentifier,
                            item.TimeoutSeconds);
                    })
                    .ToList();
                unsignedCount = LanClientInstallers.Count(item =>
                    selected.Any(request => request.File.Equals(item.FileName, StringComparison.OrdinalIgnoreCase))
                    && !item.HasValidSignature);
            });
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.Install.Selection");
            await InvokeLanUiAsync(() => LanClientStatus = LanText("client.installFailed"));
            return;
        }

        List<string> zoneIdentifierFiles = [];
        await InvokeLanUiAsync(() =>
        {
            zoneIdentifierFiles = LanClientInstallers
                .Where(item => selected.Any(request =>
                    request.File.Equals(item.FileName, StringComparison.OrdinalIgnoreCase))
                    && item.HasZoneIdentifier && !item.RemoveZoneIdentifier)
                .Select(item => item.FileName)
                .ToList();
        });
        if (zoneIdentifierFiles.Count > 0)
        {
            await InvokeLanUiAsync(() =>
            {
                foreach (string file in zoneIdentifierFiles)
                {
                    LanInstallerOptionViewModel? item = LanClientInstallers.FirstOrDefault(candidate =>
                        candidate.FileName.Equals(file, StringComparison.OrdinalIgnoreCase));
                    if (item is not null)
                        item.Status = LanText("client.installBlocked");
                }
                LanClientStatus = LanText("client.installBlocked");
            });
            return;
        }

        if (selected.Count == 0)
        {
            await InvokeLanUiAsync(() => LanClientStatus = LanText("client.selectItems"));
            return;
        }

        await InvokeLanUiAsync(() => SetLanBusy(true));
        try
        {
            await InvokeLanUiAsync(() => LanClientStatus = LanPlural("client.installing", selected.Count));
            bool confirmed = await ConfirmLanInstallAsync(selected.Count, unsignedCount);
            if (!confirmed)
            {
                await InvokeLanUiAsync(() => LanClientStatus = LanText("client.installCanceled"));
                return;
            }

            IProgress<LanInstallBatchProgress>? progress = null;
            await InvokeLanUiAsync(() =>
            {
                LanInstallProgress = 0;
                progress = new Progress<LanInstallBatchProgress>(item =>
                {
                    PostLanUi(() =>
                    {
                        if (Volatile.Read(ref batchCompleted) != 0)
                            return;
                        LanInstallCurrentItem = LanPlural("client.installing", item.ItemCount);
                        LanInstallProgress = item.ItemCount > 0
                            ? (int)Math.Clamp(item.ItemIndex * 100d / item.ItemCount, 0, 100)
                            : 0;
                        LanInstallerOptionViewModel? viewModel = LanClientInstallers.FirstOrDefault(candidate =>
                            candidate.FileName.Equals(item.File, StringComparison.OrdinalIgnoreCase));
                        if (viewModel is not null)
                            viewModel.Status = LanPlural("client.installing", item.ItemCount);
                        LanClientStatus = LanPlural("client.installing", item.ItemCount);
                    });
                });
            });

            LanInstallBatchResult batch = await _lanProvisioning.InstallAsync(selected, progress, token);
            IReadOnlyList<LanInstallItemResult> results = batch.Items;
            Interlocked.Exchange(ref batchCompleted, 1);
            int installed = 0;
            int failed = 0;
            int canceled = 0;
            await InvokeLanUiAsync(() =>
            {
                foreach (LanInstallItemResult result in results)
                {
                    LanInstallerOptionViewModel? item = LanClientInstallers.FirstOrDefault(candidate =>
                        candidate.FileName.Equals(result.File, StringComparison.OrdinalIgnoreCase));
                    string status = result.Outcome switch
                    {
                        LanInstallerOutcome.Installed => LanText("client.installReady"),
                        LanInstallerOutcome.RestartPending => _copy.Get(new("error.restart")),
                        LanInstallerOutcome.Canceled => LanText("client.installCanceled"),
                        _ => LanText("client.installFailed")
                    };
                    if (item is not null)
                        item.Status = status;
                    switch (result.Outcome)
                    {
                        case LanInstallerOutcome.Installed:
                        case LanInstallerOutcome.RestartPending:
                            installed++;
                            break;
                        case LanInstallerOutcome.Canceled:
                            canceled++;
                            break;
                        default:
                            failed++;
                            break;
                    }
                    if (batch.Message is null && !string.IsNullOrWhiteSpace(result.ExceptionDetails))
                        WinProvisionLog.Warning(new InvalidOperationException(result.ExceptionDetails), "Settings.Lan.Install");
                }
                LanInstallProgress = 100;
                LanClientStatus = batch.Message is null
                    ? failed > 0 ? LanPlural("client.failed", failed) : LanPlural("client.installed", installed)
                    : LanText("client.installFailed");
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await InvokeLanUiAsync(() => LanClientStatus = LanText("client.installCanceled"));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "Settings.Lan.Install");
            await InvokeLanUiAsync(() => LanClientStatus = LanText("client.installFailed"));
        }
        finally
        {
            Interlocked.Exchange(ref batchCompleted, 1);
            await InvokeLanUiAsync(() => SetLanBusy(false));
        }
    }

    private async Task<bool> ConfirmLanInstallAsync(int count, int unsignedCount)
    {
        Task<bool>? confirmation = null;
        await InvokeLanUiAsync(() => confirmation = _presentation.ConfirmAsync(
            LanText("confirm.title"),
            _copy.Plural(new("lan.confirm.message"), count, CopyArgument.Number("unsigned", unsignedCount)),
            _copy.Get(new("lan.action.continue")), _copy.Get(new("lan.action.cancel"))));
        return await confirmation!;
    }

    private Task InvokeLanUiAsync(Action action)
    {
        if (_lanDispatcher is null)
        {
            action();
            return Task.CompletedTask;
        }
        return _lanDispatcher.InvokeAsync(action);
    }

    private void PostLanUi(Action action)
    {
        if (_lanDispatcher is null || _lanDispatcher.CheckAccess())
            action();
        else
            _lanDispatcher.Post(action);
    }

    private void OnLanRequestCompleted(LanRequestLog entry)
    {
        void AddEntry()
        {
            LanRequestLog.Insert(0, new LanRequestLogViewModel(entry));
            while (LanRequestLog.Count > 20)
                LanRequestLog.RemoveAt(LanRequestLog.Count - 1);
        }

        if (_lanDispatcher is null || _lanDispatcher.CheckAccess()) AddEntry();
        else _lanDispatcher.Post(AddEntry);
    }

    private void OnLanInstallersChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (args.NewItems is not null)
            foreach (LanInstallerOptionViewModel item in args.NewItems)
                item.PropertyChanged += OnLanInstallerPropertyChanged;
        if (args.OldItems is not null)
            foreach (LanInstallerOptionViewModel item in args.OldItems)
                item.PropertyChanged -= OnLanInstallerPropertyChanged;
        HasLanInstallers = LanClientInstallers.Count > 0;
        NotifyLanSelection();
    }

    private void OnLanInstallerPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(LanInstallerOptionViewModel.IsSelected)
            or nameof(LanInstallerOptionViewModel.CanInstall)
            or nameof(LanInstallerOptionViewModel.SilentArguments))
            NotifyLanSelection();
    }

    private void ToggleAllLanInstallers()
    {
        bool select = SelectedLanInstallerCount < LanClientInstallers.Count(item => item.CanInstall);
        foreach (LanInstallerOptionViewModel item in LanClientInstallers.Where(item => item.CanInstall))
            item.IsSelected = select;
        NotifyLanSelection();
    }

    private void NotifyLanSelection()
    {
        OnPropertyChanged(nameof(SelectedLanInstallerCount));
        OnPropertyChanged(nameof(SelectedLanInstallerUnsignedCount));
        OnPropertyChanged(nameof(InstallLanPackagesLabel));
        OnPropertyChanged(nameof(LanEmptyTitle));
        OnPropertyChanged(nameof(LanEmptySubtitle));
        OnPropertyChanged(nameof(LanServerSectionTitle));
        OnPropertyChanged(nameof(LanClientSectionTitle));
        OnPropertyChanged(nameof(LanFolderTitle));
        OnPropertyChanged(nameof(LanServerAddressTitle));
        OnPropertyChanged(nameof(LanServerAddressHint));
        OnPropertyChanged(nameof(LanOtherAddressesTitle));
        OnPropertyChanged(nameof(LanNetworkAdaptersTitle));
        OnPropertyChanged(nameof(LanConnectionCodeTitle));
        OnPropertyChanged(nameof(LanAccessCodeTitle));
        OnPropertyChanged(nameof(LanAccessCodeHint));
        OnPropertyChanged(nameof(LanStopServerToCreateCode));
        OnPropertyChanged(nameof(LanServedItemsTitle));
        OnPropertyChanged(nameof(LanIndexedItemsTitle));
        OnPropertyChanged(nameof(LanActivityTitle));
        OnPropertyChanged(nameof(LanTechnicalDetailsTitle));
        OnPropertyChanged(nameof(LanRecentActivityTitle));
        OnPropertyChanged(nameof(LanAdvancedTitle));
        OnPropertyChanged(nameof(LanPortTitle));
        OnPropertyChanged(nameof(LanRememberServerTitle));
        OnPropertyChanged(nameof(LanEnabledText));
        OnPropertyChanged(nameof(LanDisabledText));
        OnPropertyChanged(nameof(LanClientAddressTitle));
        OnPropertyChanged(nameof(LanClientAddressHint));
        OnPropertyChanged(nameof(LanSyncTitle));
        OnPropertyChanged(nameof(LanSyncProgressTitle));
        OnPropertyChanged(nameof(LanInstallTitle));
        OnPropertyChanged(nameof(LanInstallProgressTitle));
        OnPropertyChanged(nameof(LanActionStart));
        OnPropertyChanged(nameof(LanActionStop));
        OnPropertyChanged(nameof(LanActionChooseFolder));
        OnPropertyChanged(nameof(LanActionCopy));
        OnPropertyChanged(nameof(LanActionCopyCode));
        OnPropertyChanged(nameof(LanActionPasteCode));
        OnPropertyChanged(nameof(LanActionConnect));
        OnPropertyChanged(nameof(LanActionSync));
        OnPropertyChanged(nameof(LanActionGenerateCode));
        OnPropertyChanged(nameof(LanActionSelectAll));
        OnPropertyChanged(nameof(LanActionOpenLogs));
        OnPropertyChanged(nameof(LanAccessCodeHiddenName));
        _installLanPackagesCommand?.NotifyCanExecuteChanged();
        _toggleAllLanInstallersCommand?.NotifyCanExecuteChanged();
    }

    private void SetLanBusy(bool value)
    {
        IsLanBusy = value;
        NotifyLanCommands();
    }

    private void NotifyLanCommands()
    {
        _pickLanFolderCommand?.NotifyCanExecuteChanged();
        _generateLanTokenCommand?.NotifyCanExecuteChanged();
        _copyLanTokenCommand?.NotifyCanExecuteChanged();
        _startLanServerCommand?.NotifyCanExecuteChanged();
        _stopLanServerCommand?.NotifyCanExecuteChanged();
        _testLanConnectionCommand?.NotifyCanExecuteChanged();
        _connectLanClientCommand?.NotifyCanExecuteChanged();
        _syncLanFolderCommand?.NotifyCanExecuteChanged();
        _installLanPackagesCommand?.NotifyCanExecuteChanged();
        _toggleLanClientTokenCommand?.NotifyCanExecuteChanged();
        _toggleLanServerTokenCommand?.NotifyCanExecuteChanged();
        _pasteLanConnectionCodeCommand?.NotifyCanExecuteChanged();
    }
}
