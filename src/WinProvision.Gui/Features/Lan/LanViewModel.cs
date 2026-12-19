using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Platform.LanDistribution;

namespace WinProvision.Gui.Features.Lan;

/// <summary>Peer da LAN exibido na tela (alias, endereço e porta). <see cref="Target"/> é o que o envio/recebimento aceita.</summary>
public sealed record LanPeerRow(string Alias, string Target, int Port, string Model, string DeviceType = "desktop")
{
    public string Address => $"{Target}:{Port}";

    public override string ToString() => Alias == Target ? Address : $"{Alias} ({Target})";
}

public enum LanItemKind
{
    Device,
    Transfer,
    File,
}

/// <summary>Cartão da página LAN.</summary>
public sealed class LanItemViewModel : ExtensionItemViewModel
{
    public required LanItemKind Kind { get; init; }

    public bool IsFavorite { get; init; }

    public string Star => IsFavorite ? "★" : "☆";

    /// <summary>Adicionado à mão, portanto pode ser removido.</summary>
    public bool IsManual { get; init; }
}

/// <summary>
/// Tela LAN (BLOCO-35): dispositivos (LocalSend v2), envio rápido, recebidos, transferências e preferências da LAN.
/// Toda a lógica de rede fica em <see cref="ILanDistributionService"/>; esta tela só valida a entrada.
/// </summary>
public sealed partial class LanViewModel : ExtensionPageViewModelBase, IDisposable
{
    private readonly ILanDistributionService _lan;
    private CancellationTokenSource? _serveCancellation;
    private readonly List<LanTransfer> _transfers = [];
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _fileAction;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _sendTo;
    private readonly ISettingsStore? _settings;
    private readonly ISecureSettingsStore? _secrets;
    private readonly string _defaultShareDirectory;
    private const string PinSecret = "lan-pin";
    private HashSet<string> _favorites = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _manual = [];
    private readonly RelayCommand<ExtensionItemViewModel> _cancel;

    /// <summary>Um envio ou recebimento desta sessão.</summary>
    private sealed class LanTransfer(string title, string target, bool sending, CancellationTokenSource cancellation)
    {
        public string Title { get; } = title;

        public string Target { get; } = target;

        public bool Sending { get; } = sending;

        public CancellationTokenSource? Cancellation { get; set; } = cancellation;

        public string Status { get; set; } = Localizer.T("Transferring");

        public StatusBadgeSeverity Tone { get; set; } = StatusBadgeSeverity.Info;

        public bool Active => Cancellation is not null;

        public double? Percentage { get; private set; }

        private double _bytesPerSecond;
        private long _firstBytes;
        private long _firstTick;

        /// <summary>A velocidade é a média desde o primeiro aviso.</summary>
        public void Update(OperationProgress progress)
        {
            Percentage = progress.Percentage;
            var bytes = progress.BytesProcessed ?? 0;
            var now = Environment.TickCount64;
            if (_firstTick == 0)
                (_firstTick, _firstBytes) = (now, bytes);
            else if (now > _firstTick)
                _bytesPerSecond = (bytes - _firstBytes) * 1000d / (now - _firstTick);
        }

        private string Measure => Percentage is not { } percentage ? ""
            : _bytesPerSecond > 0 ? $" • {percentage:0}% ({FormatSize((long)_bytesPerSecond)}/s)"
            : $" • {percentage:0}%";

        public string DeviceLine => $"{(Sending ? Localizer.T("Sending") : Localizer.T("Receiving"))}: {Title}{Measure}";

        public string HistoryLine => $"{(Sending ? Localizer.T("Sending to") : Localizer.T("Receiving from"))} {Target}{Measure}";
    }

    public LanViewModel(ILanDistributionService lan, string shareDirectory, string receiveDirectory,
        ISettingsStore? settings = null, ISecureSettingsStore? secrets = null)
    {
        _settings = settings;
        _secrets = secrets;
        _defaultShareDirectory = shareDirectory;
        _lan = lan ?? throw new ArgumentNullException(nameof(lan));
        ShareDirectory = shareDirectory;
        ReceiveDirectory = receiveDirectory;
        PullOutDirectory = receiveDirectory;

        DiscoverCommand = new AsyncRelayCommand(() => DiscoverAsync(), () => !IsBusy);
        StartServeCommand = new AsyncRelayCommand(() => StartServeAsync(), () => !IsServing && !IsBusy);
        StopServeCommand = new RelayCommand(StopServe, () => IsServing);
        SendCommand = new AsyncRelayCommand(() => SendAsync(), () => !IsBusy);
        PullCommand = new AsyncRelayCommand(() => PullAsync(), () => !IsBusy);

        _sendTo = new AsyncRelayCommand<ExtensionItemViewModel>(SendToAsync);
        ToggleFavoriteCommand = new AsyncRelayCommand<ExtensionItemViewModel>(ToggleFavoriteAsync);
        _cancel = new RelayCommand<ExtensionItemViewModel>(item => (item?.Source as LanTransfer)?.Cancellation?.Cancel());
        _fileAction = new AsyncRelayCommand<ExtensionItemViewModel>(OpenFileAsync);
        SendFileCommand = new AsyncRelayCommand(PickAndSendAsync, () => !IsBusy);

        Title = "LAN";
        SearchPlaceholder = Localizer.T("Search computers on the network");
        Actions.Add(new(Localizer.T("Send file"), SendFileCommand, icon: "icon:action.send"));
        Actions.Add(new(Localizer.T("Search devices"), DiscoverCommand, IsPrimary: true, icon: "icon:action.search"));
        AddFilters(
            new(Localizer.T("Devices"), item => item is LanItemViewModel { Kind: LanItemKind.Device }),
            new(Localizer.T("Received files"), item => item is LanItemViewModel { Kind: LanItemKind.File }),
            new(Localizer.T("Transfers"), item => item is LanItemViewModel { Kind: LanItemKind.Transfer }));
        // A busca mexe na lista sem passar por Rebuild.
        VisibleItems.CollectionChanged += (_, _) => UpdateEmpty();
        Rebuild();
    }

    /// <summary>Ligados pela composição da janela e pela view.</summary>
    public Func<Task<IReadOnlyList<string>>>? PickFiles { get; set; }

    public Func<string, Task>? ImportBundle { get; set; }

    public Action<string>? OpenFolder { get; set; }

    public IAsyncRelayCommand SendFileCommand { get; }

    /// <summary>Linha da barra de resumo.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private bool _isOnline;

    [ObservableProperty]
    private bool _showFavoritesOnly;

    [ObservableProperty]
    private bool _hasNoItems;

    [ObservableProperty]
    private string _emptyText = "";

    [ObservableProperty]
    private string _manualAddress = "";

    [ObservableProperty]
    private string _textToSend = "";

    [ObservableProperty]
    private LanPeerRow? _selectedPeer;

    [ObservableProperty]
    private bool _requirePin;

    [ObservableProperty]
    private bool _autoStart;

    public string DeviceAlias => _lan.Alias;

    public string LocalAddress { get; } = FindLocalAddress();

    public string VisibilityText => IsServing ? Localizer.T("Visible") : Localizer.T("Hidden");

    public StatusBadgeSeverity VisibilityTone => IsServing ? StatusBadgeSeverity.Success : StatusBadgeSeverity.Warning;

    /// <summary>Interruptor do servidor: liga sem esperar o fim do modo Serve.</summary>
    public bool ServerEnabled
    {
        get => IsServing;
        set
        {
            if (value && !IsServing)
                _ = StartServeAsync();
            else if (!value)
                StopServe();
            OnPropertyChanged();
        }
    }

    public IAsyncRelayCommand<ExtensionItemViewModel> ToggleFavoriteCommand { get; }

    private static string FindLocalAddress()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(nic => nic.GetIPProperties())
                .OrderByDescending(ip => ip.GatewayAddresses.Count > 0)
                .SelectMany(ip => ip.UnicastAddresses)
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "—";
        }
        catch (NetworkInformationException)
        {
            return "—";
        }
    }

    /// <summary>Carrega as preferências da LAN e, se pedido, liga o servidor.</summary>
    public async Task InitializeAsync(bool allowAutoStart)
    {
        if (_settings is null || (await _settings.LoadAsync()).Value is not { } loaded)
            return;

        var lan = loaded.Lan;
        _lan.Alias = lan.Alias;
        ServePort = lan.Port.ToString(CultureInfo.InvariantCulture);
        ShareDirectory = string.IsNullOrWhiteSpace(lan.ShareDirectory) ? _defaultShareDirectory : lan.ShareDirectory;
        _favorites = new HashSet<string>(lan.Favorites ?? [], StringComparer.OrdinalIgnoreCase);
        _manual = [.. lan.ManualPeers ?? []];
        AutoStart = lan.AutoStart;
        RequirePin = lan.RequirePin;
        AskBeforeReceiving = !lan.AcceptWithoutAsking;
        if (RequirePin && _secrets is not null)
            ServePin = (await _secrets.GetSecretAsync(PinSecret)).Value ?? "";

        AddManualPeers();
        OnPropertyChanged(nameof(DeviceAlias));
        Rebuild();
        if (allowAutoStart && AutoStart)
            _ = StartServeAsync();
    }

    /// <summary>Desligado, o PC recebe sozinho. Vale a partir do próximo envio, com o servidor ligado.</summary>
    public bool AskBeforeReceiving { get; private set; } = true;

    /// <summary>Pergunta ao usuário se aceita os arquivos que outro dispositivo quer enviar.</summary>
    public Func<LanIncomingRequest, CancellationToken, Task<bool>>? ConfirmIncoming { get; set; }

    /// <summary>Grava as preferências do diálogo. Devolve a mensagem de erro, ou <c>null</c> quando gravou.</summary>
    public async Task<string?> SaveOptionsAsync(string alias, string port, string folder, bool requirePin, string pin, bool autoStart, bool askBeforeReceiving = true)
    {
        if (!int.TryParse(port, out var number) || number is < 1 or > 65535)
            return Localizer.T("Invalid port. Use a number between 1 and 65535.");

        pin = pin.Trim();
        if (requirePin && pin.Length is < 4 or > 16)
            return Localizer.T("The PIN must have 4 to 16 characters.");

        folder = string.IsNullOrWhiteSpace(folder) ? _defaultShareDirectory : folder.Trim();
        _lan.Alias = alias;
        ServePort = number.ToString(CultureInfo.InvariantCulture);
        ShareDirectory = folder;
        RequirePin = requirePin;
        AskBeforeReceiving = askBeforeReceiving;
        ServePin = requirePin ? pin : "";
        AutoStart = autoStart;
        OnPropertyChanged(nameof(DeviceAlias));
        Rebuild();
        if (IsServing)
            StatusMessage = Localizer.T("Turn the server off and on to apply the changes.");

        if (_secrets is not null)
        {
            var secret = requirePin ? await _secrets.SetSecretAsync(PinSecret, pin) : await _secrets.RemoveSecretAsync(PinSecret);
            if (!secret.IsSuccess)
                return secret.Message ?? Localizer.T("Could not save the options: ");
        }

        return await PersistAsync(lan => lan with
        {
            Alias = alias.Trim(),
            Port = number,
            ShareDirectory = string.Equals(folder, _defaultShareDirectory, StringComparison.OrdinalIgnoreCase) ? "" : folder,
            RequirePin = requirePin,
            AcceptWithoutAsking = !askBeforeReceiving,
            AutoStart = autoStart,
        });
    }

    private async Task<string?> PersistAsync(Func<LanSettings, LanSettings> change)
    {
        if (_settings is null)
            return null;

        var loaded = await _settings.LoadAsync();
        if (loaded.Value is not { } current)
            return loaded.Message ?? Localizer.T("Could not save the options: ");

        var saved = await _settings.SaveAsync(current with { Lan = change(current.Lan) });
        return saved.IsSuccess ? null : saved.Message ?? Localizer.T("Could not save the options: ");
    }

    private async Task ToggleFavoriteAsync(ExtensionItemViewModel? item)
    {
        var peer = item?.Source as LanPeerRow ?? Peers.FirstOrDefault(p => item?.Title == p.Alias);
        if (peer is null)
            return;

        if (!_favorites.Remove(peer.Alias))
            _favorites.Add(peer.Alias);
        Rebuild();
        if (await PersistAsync(lan => lan with { Favorites = [.. _favorites] }) is { } error)
            StatusMessage = error;
    }

    /// <summary>Acrescenta um dispositivo por <c>ip</c> ou <c>ip:porta</c>, para redes sem multicast.</summary>
    public async Task<bool> AddManualAsync()
    {
        var text = ManualAddress.Trim();
        if (ParseManual(text) is not { } peer)
        {
            StatusMessage = Localizer.T("Invalid address. Use an IP or IP:port.");
            return false;
        }

        ManualAddress = "";
        if (!_manual.Contains(peer.Address))
            _manual.Add(peer.Address);
        AddManualPeers();
        Rebuild();
        StatusMessage = await PersistAsync(lan => lan with { ManualPeers = [.. _manual] }) ?? "";
        return true;
    }

    public async Task RemoveManualAsync(LanPeerRow peer)
    {
        if (!_manual.Remove(peer.Address))
            return;

        Peers.Remove(peer);
        Rebuild();
        StatusMessage = await PersistAsync(lan => lan with { ManualPeers = [.. _manual] }) ?? "";
    }

    private static LanPeerRow? ParseManual(string text)
    {
        var parts = text.Split(':');
        var port = LanProtocol.DefaultPort;
        if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out var address) || address.AddressFamily != AddressFamily.InterNetwork
            || (parts.Length == 2 && (!int.TryParse(parts[1], out port) || port is < 1 or > 65535)))
            return null;

        return new LanPeerRow(address.ToString(), address.ToString(), port, Localizer.T("Manual IP"));
    }

    private void AddManualPeers()
    {
        foreach (var peer in _manual.Select(ParseManual).OfType<LanPeerRow>())
        {
            if (!Peers.Any(p => p.Target == peer.Target && p.Port == peer.Port))
                Peers.Add(peer);
        }
    }

    private async Task SendToAsync(ExtensionItemViewModel? item)
    {
        if (item?.Source is not LanPeerRow peer)
            return;

        SelectedPeer = peer;
        await PickAndSendAsync();
    }

    /// <summary>Envia ao destino escolhido; pastas entram com todos os arquivos dentro delas.</summary>
    public async Task SendPathsAsync(IReadOnlyList<string> paths)
    {
        if (IsBusy || paths.Count == 0)
            return;

        if (SelectedPeer is null)
        {
            StatusMessage = Localizer.T("Choose the destination device first.");
            return;
        }

        List<string> files;
        try
        {
            files = [.. paths.SelectMany(path => Directory.Exists(path)
                ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                : [path])];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = ex.Message;
            return;
        }

        if (files.Count == 0 || files.Count > LanProtocol.MaxFilesPerSession)
        {
            StatusMessage = string.Format(Localizer.T("Choose between 1 and {0} files."), LanProtocol.MaxFilesPerSession);
            return;
        }

        SendTarget = SelectedPeer.Address;
        SendFiles = string.Join(';', files);
        await SendAsync();
    }

    /// <summary>Texto vira um arquivo .txt temporário, apagado depois do envio.</summary>
    public async Task SendTextAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        var folder = Directory.CreateTempSubdirectory("winprovision-lan-").FullName;
        try
        {
            var file = Path.Combine(folder, $"texto-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            await File.WriteAllTextAsync(file, text);
            await SendPathsAsync([file]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Baixa de um dispositivo o arquivo pedido por nome ou SHA-256.</summary>
    public async Task PullFromAsync(LanPeerRow peer, string file)
    {
        PullTarget = peer.Address;
        PullFile = file;
        await PullAsync();
    }

    private async Task PickAndSendAsync()
    {
        if (PickFiles is null)
            return;

        SelectedPeer ??= Peers.Count == 1 ? Peers[0] : null;
        if (SelectedPeer is null)
        {
            StatusMessage = Localizer.T("Choose the destination device first.");
            return;
        }

        await SendPathsAsync(await PickFiles() ?? []);
    }

    private async Task OpenFileAsync(ExtensionItemViewModel? item)
    {
        if (item?.Source is not FileInfo file)
            return;

        if (!CanImport(file))
            OpenFolder?.Invoke(file.DirectoryName!);
        else if (ImportBundle is not null)
            await ImportBundle(file.FullName);
    }

    private static bool CanImport(FileInfo file) =>
        file.Extension.ToLowerInvariant() is ".json" or ".ubundle" or ".yaml";

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        _ => $"{Math.Max(1, bytes / 1024)} KB",
    };

    /// <summary>Arquivos que chegaram por Receber e os da pasta compartilhada (onde caem os envios de outros).</summary>
    private IEnumerable<FileInfo> LocalFiles()
    {
        var folders = new[] { ReceiveDirectory, ShareDirectory }
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Select(folder => new DirectoryInfo(folder.Trim()))
            .DistinctBy(folder => folder.FullName, StringComparer.OrdinalIgnoreCase)
            .Where(folder => folder.Exists);

        return folders.SelectMany(folder => folder.EnumerateFiles())
            .Where(file => !file.Name.StartsWith(".part-", StringComparison.OrdinalIgnoreCase)
                && !file.Name.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Take(50);
    }

    private static bool SameHost(string target, LanPeerRow peer) =>
        string.Equals(target, peer.Target, StringComparison.OrdinalIgnoreCase)
        || string.Equals(target, $"{peer.Target}:{peer.Port}", StringComparison.OrdinalIgnoreCase)
        || string.Equals(target, peer.Alias, StringComparison.OrdinalIgnoreCase);

    /// <summary>Recria os cartões e o resumo a partir do estado atual.</summary>
    public void Rebuild()
    {
        var items = new List<ExtensionItemViewModel>();
        foreach (var peer in Peers)
        {
            var favorite = _favorites.Contains(peer.Alias);
            if (ShowFavoritesOnly && !favorite)
                continue;

            var transfer = _transfers.LastOrDefault(t => t.Active && SameHost(t.Target, peer));
            items.Add(new LanItemViewModel
            {
                Kind = LanItemKind.Device,
                IsFavorite = favorite,
                IsManual = _manual.Contains(peer.Address),
                Source = (object?)transfer ?? peer,
                Icon = peer.DeviceType == "desktop" ? "icon:profile.laptop" : "icon:nav.installed",
                Title = peer.Alias,
                Subtitle = transfer is null ? $"{peer.Model} • {peer.Address}" : transfer.DeviceLine,
                ShowProgress = transfer is not null,
                IsIndeterminate = transfer?.Percentage is null,
                ProgressValue = transfer?.Percentage ?? 0,
                ActionLabel = transfer is null ? Localizer.T("Send") : Localizer.T("Cancel"),
                ItemActionCommand = transfer is null ? _sendTo : _cancel,
            });
        }

        foreach (var transfer in Enumerable.Reverse(_transfers))
        {
            items.Add(new LanItemViewModel
            {
                Kind = LanItemKind.Transfer,
                Source = transfer,
                Icon = "icon:action.refresh",
                Title = transfer.Title,
                Subtitle = transfer.HistoryLine,
                StatusText = transfer.Status,
                StatusTone = transfer.Tone,
                ShowProgress = transfer.Active,
                IsIndeterminate = transfer.Percentage is null,
                ProgressValue = transfer.Percentage ?? 0,
                ActionLabel = transfer.Active ? Localizer.T("Cancel") : "",
                ItemActionCommand = _cancel,
            });
        }

        var receiveRoot = Path.GetFullPath(ReceiveDirectory);
        foreach (var file in LocalFiles())
        {
            var origin = string.Equals(file.DirectoryName, receiveRoot, StringComparison.OrdinalIgnoreCase)
                ? Localizer.T("Received item")
                : Localizer.T("Shared folder");
            var item = new LanItemViewModel
            {
                Kind = LanItemKind.File,
                Source = file,
                Icon = "icon:object.document",
                Title = file.Name,
                Subtitle = $"{origin} • {FormatSize(file.Length)}",
                StatusText = Localizer.T("Ready"),
                StatusTone = StatusBadgeSeverity.Success,
                ActionLabel = CanImport(file) ? Localizer.T("Import") : Localizer.T("Open folder"),
                ItemActionCommand = _fileAction,
            };
            items.Add(item);
        }

        SetItems(items);
        SelectedPeer = SelectedPeer is null ? null : Peers.FirstOrDefault(p => p.Address == SelectedPeer.Address);
        IsOnline = Peers.Count > 0 || IsServing;
        var count = Peers.Count == 1 ? Localizer.T("1 device") : string.Format(Localizer.T("{0} devices"), Peers.Count);
        Summary = string.Format(Localizer.T("{0} • Port {1} {2} (HTTP)"), count, ServePort, IsServing ? Localizer.T("active") : Localizer.T("inactive"));
        UpdateEmpty();
    }

    private void UpdateEmpty()
    {
        HasNoItems = VisibleItems.Count == 0;
        EmptyText = FilterIndex switch
        {
            1 => Localizer.T("No received files yet."),
            2 => Localizer.T("No transfers in this session."),
            _ => Localizer.T("No device found. Search the network or add an IP."),
        };
    }

    partial void OnShowFavoritesOnlyChanged(bool value) => Rebuild();

    protected override void OnFilterChanged()
    {
        OnPropertyChanged(nameof(IsDevicesTab));
        Rebuild();
    }

    public bool IsDevicesTab => FilterIndex == 0;

    partial void OnServePortChanged(string value) => Rebuild();

    public ObservableCollection<LanPeerRow> Peers { get; } = [];

    public IAsyncRelayCommand DiscoverCommand { get; }

    public IAsyncRelayCommand StartServeCommand { get; }

    public IRelayCommand StopServeCommand { get; }

    public IAsyncRelayCommand SendCommand { get; }

    public IAsyncRelayCommand PullCommand { get; }

    public string ReceiveDirectory { get; }

    [ObservableProperty]
    private string _shareDirectory = string.Empty;

    [ObservableProperty]
    private string _servePort = LanProtocol.DefaultPort.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    private string _servePin = string.Empty;

    [ObservableProperty]
    private bool _isServing;

    [ObservableProperty]
    private string _sendTarget = string.Empty;

    /// <summary>Caminhos separados por ';'.</summary>
    [ObservableProperty]
    private string _sendFiles = string.Empty;

    [ObservableProperty]
    private string _sendPin = string.Empty;

    [ObservableProperty]
    private string _pullTarget = string.Empty;

    [ObservableProperty]
    private string _pullFile = string.Empty;

    [ObservableProperty]
    private string _pullPin = string.Empty;

    [ObservableProperty]
    private string _pullOutDirectory;

    protected override void OnBusyChanged(bool value)
    {
        DiscoverCommand.NotifyCanExecuteChanged();
        StartServeCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
        PullCommand.NotifyCanExecuteChanged();
        SendFileCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsServingChanged(bool value)
    {
        StartServeCommand.NotifyCanExecuteChanged();
        StopServeCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ServerEnabled));
        OnPropertyChanged(nameof(VisibilityText));
        OnPropertyChanged(nameof(VisibilityTone));
        Rebuild();
    }

    /// <summary>Escuta anúncios por uma janela curta e atualiza a lista de peers.</summary>
    public async Task DiscoverAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var result = await _lan.DiscoverAsync(cancellationToken);
            Peers.Clear();
            if (!result.IsSuccess || result.Value is null)
            {
                AddManualPeers();
                Rebuild();
                StatusMessage = result.Message ?? Localizer.T("LAN discovery failed.");
                return;
            }

            foreach (var peer in result.Value)
                Peers.Add(new LanPeerRow(peer.Info.Alias, peer.Address.ToString(), peer.Info.Port, peer.Info.DeviceModel ?? Localizer.T("Device"), peer.Info.DeviceType ?? "desktop"));

            AddManualPeers();
            Rebuild();
            StatusMessage = Peers.Count == 0 ? Localizer.T("No device found on the local network.") : string.Empty;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Inicia o modo Serve e só retorna quando ele para (<see cref="StopServe"/>). Valida pasta e porta antes de abrir a escuta.
    /// </summary>
    public async Task StartServeAsync()
    {
        if (IsServing)
            return;

        if (string.IsNullOrWhiteSpace(ShareDirectory))
        {
            StatusMessage = Localizer.T("Enter the folder to share.");
            return;
        }

        if (!int.TryParse(ServePort, out var port) || port is < 1 or > 65535)
        {
            StatusMessage = Localizer.T("Invalid port. Use a number between 1 and 65535.");
            return;
        }

        // PIN pedido mas ilegível: não abre o servidor desprotegido.
        if (RequirePin && string.IsNullOrWhiteSpace(ServePin))
        {
            StatusMessage = Localizer.T("The PIN must have 4 to 16 characters.");
            return;
        }

        try
        {
            Directory.CreateDirectory(ShareDirectory.Trim());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            StatusMessage = ex.Message;
            return;
        }

        _serveCancellation = new CancellationTokenSource();
        IsServing = true;
        try
        {
            // Sem tela para perguntar, recusa: a interface nunca aceita arquivo sem o usuário ver.
            var request = new LanServeRequest(ShareDirectory.Trim(), port, NullIfBlank(ServePin),
                (incoming, token) => !AskBeforeReceiving
                    ? Task.FromResult(true)
                    : ConfirmIncoming?.Invoke(incoming, token) ?? Task.FromResult(false));
            var result = await _lan.ServeAsync(request, message => StatusMessage = message, _serveCancellation.Token);
            StatusMessage = result.IsSuccess ? Localizer.T("Sharing ended.") : result.Message ?? Localizer.T("Serve mode failed.");
        }
        finally
        {
            IsServing = false;
            _serveCancellation.Dispose();
            _serveCancellation = null;
        }
    }

    public void StopServe() => _serveCancellation?.Cancel();

    /// <summary>Para o modo Serve ao fechar a janela; o laço de escuta termina no próximo ciclo.</summary>
    public void Dispose()
    {
        StopServe();
    }

    /// <summary>Envia um ou mais arquivos (separados por ';') ao alvo informado.</summary>
    public async Task SendAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(SendTarget))
        {
            StatusMessage = Localizer.T("Enter the destination (alias, IP or URL).");
            return;
        }

        var files = SendFiles.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (files.Length == 0)
        {
            StatusMessage = Localizer.T("Enter at least one file to send.");
            return;
        }

        var target = SendTarget.Trim();
        var title = files.Length == 1 ? Path.GetFileName(files[0]) : $"{files.Length} arquivos";
        await RunTransferAsync(title, target, sending: true, async (progress, token) =>
        {
            var result = await _lan.SendAsync(target, files, NullIfBlank(SendPin), progress, token);
            return result.IsSuccess && result.Value is not null
                ? (true, string.Format(Localizer.T("Sent: {0} file(s)."), result.Value.FilesSent))
                : (false, result.Message ?? Localizer.T("Sending failed."));
        }, cancellationToken);
    }

    /// <summary>Baixa um arquivo semeado pelo peer (por nome ou SHA-256), verificado antes de publicar.</summary>
    public async Task PullAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(PullTarget) || string.IsNullOrWhiteSpace(PullFile))
        {
            StatusMessage = Localizer.T("Enter the destination and the file name (or SHA-256).");
            return;
        }

        var target = PullTarget.Trim();
        await RunTransferAsync(PullFile.Trim(), target, sending: false, async (progress, token) =>
        {
            var result = await _lan.PullAsync(target, PullFile.Trim(), NullIfBlank(PullOutDirectory), NullIfBlank(PullPin), progress, token);
            return result.IsSuccess && result.Value is not null
                ? (true, string.Format(Localizer.T("Received and verified: {0}"), result.Value))
                : (false, result.Message ?? Localizer.T("Failed to receive the file."));
        }, cancellationToken);
    }

    /// <summary>Atualiza os cartões no lugar; recriar a lista a cada aviso perderia a rolagem.</summary>
    private void Report(LanTransfer transfer, OperationProgress progress)
    {
        if (!transfer.Active)
            return;

        transfer.Update(progress);
        foreach (var item in VisibleItems.OfType<LanItemViewModel>().Where(item => item.Source == transfer))
        {
            item.Subtitle = item.Kind == LanItemKind.Device ? transfer.DeviceLine : transfer.HistoryLine;
            item.IsIndeterminate = transfer.Percentage is null;
            item.ProgressValue = transfer.Percentage ?? 0;
        }
    }

    private async Task RunTransferAsync(
        string title,
        string target,
        bool sending,
        Func<IProgress<OperationProgress>, CancellationToken, Task<(bool Ok, string Message)>> run,
        CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var transfer = new LanTransfer(title, target, sending, cancellation);
        _transfers.Add(transfer);
        IsBusy = true;
        Rebuild();
        var ok = false;
        try
        {
            (ok, var message) = await run(new Progress<OperationProgress>(value => Report(transfer, value)), cancellation.Token);
            StatusMessage = message;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Localizer.T("Transfer canceled.");
        }
        finally
        {
            (transfer.Status, transfer.Tone) = ok ? (Localizer.T("Completed"), StatusBadgeSeverity.Success)
                : cancellation.IsCancellationRequested ? (Localizer.T("Canceled (lan)"), StatusBadgeSeverity.Warning)
                : (Localizer.T("Failed"), StatusBadgeSeverity.Error);
            transfer.Cancellation = null;
            IsBusy = false;
            Rebuild();
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
