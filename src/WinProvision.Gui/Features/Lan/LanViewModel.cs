using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Platform.LanDistribution;

namespace WinProvision.Gui.Features.Lan;

/// <summary>Peer da LAN exibido na tela (alias, endereço e porta). <see cref="Target"/> é o que o envio/recebimento aceita.</summary>
public sealed record LanPeerRow(string Alias, string Target, int Port, string Model);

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
}

/// <summary>
/// Tela LAN (BLOCO-35): descoberta de peers (LocalSend v2), modo <i>Serve</i> (pasta + PIN opcional) e envio/recebimento
/// de instaladores. Toda a lógica de rede fica em <see cref="ILanDistributionService"/>; esta tela só valida a entrada.
/// </summary>
public sealed partial class LanViewModel : ExtensionPageViewModelBase, IDisposable
{
    private readonly ILanDistributionService _lan;
    private CancellationTokenSource? _serveCancellation;
    private readonly List<LanTransfer> _transfers = [];
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _fileAction;
    private readonly RelayCommand<ExtensionItemViewModel> _connect;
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

    public LanViewModel(ILanDistributionService lan, string shareDirectory, string receiveDirectory)
    {
        _lan = lan ?? throw new ArgumentNullException(nameof(lan));
        ShareDirectory = shareDirectory;
        ReceiveDirectory = receiveDirectory;
        PullOutDirectory = receiveDirectory;

        DiscoverCommand = new AsyncRelayCommand(() => DiscoverAsync(), () => !IsBusy);
        StartServeCommand = new AsyncRelayCommand(() => StartServeAsync(), () => !IsServing && !IsBusy);
        StopServeCommand = new RelayCommand(StopServe, () => IsServing);
        SendCommand = new AsyncRelayCommand(() => SendAsync(), () => !IsBusy);
        PullCommand = new AsyncRelayCommand(() => PullAsync(), () => !IsBusy);

        _connect = new RelayCommand<ExtensionItemViewModel>(Connect);
        _cancel = new RelayCommand<ExtensionItemViewModel>(item => (item?.Source as LanTransfer)?.Cancellation?.Cancel());
        _fileAction = new AsyncRelayCommand<ExtensionItemViewModel>(OpenFileAsync);
        SendFileCommand = new AsyncRelayCommand(PickAndSendAsync, () => !IsBusy);

        Title = "LAN";
        SearchPlaceholder = Localizer.T("Search computers on the network");
        Actions.Add(new("Enviar arquivo", SendFileCommand, icon: IconRoot + "Icons/Symbols/arrow_circle_up_24_regular.svg"));
        Actions.Add(new("Buscar dispositivos", DiscoverCommand, IsPrimary: true, icon: IconRoot + "Icons/Symbols/globe_search_24_regular.svg"));
        MenuActions.Add(new(Localizer.T("Share folder"), StartServeCommand));
        MenuActions.Add(new(Localizer.T("Stop sharing"), StopServeCommand));
        MenuActions.Add(new(Localizer.T("Send and receive options"), new RelayCommand(() => ShowOptions = !ShowOptions)));
        AddFilters(
            new(Localizer.T("Devices"), item => item is LanItemViewModel { Kind: LanItemKind.Device } || _recent.Contains(item)),
            new(Localizer.T("Received files"), item => item is LanItemViewModel { Kind: LanItemKind.File }),
            new(Localizer.T("Transfers"), item => item is LanItemViewModel { Kind: LanItemKind.Transfer }));
        Rebuild();
    }

    /// <summary>Arquivos mais novos, que também aparecem na aba Dispositivos.</summary>
    private readonly HashSet<ExtensionItemViewModel> _recent = [];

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
    private bool _showOptions;

    private void Connect(ExtensionItemViewModel? item)
    {
        if (item?.Source is not LanPeerRow peer)
            return;

        SendTarget = PullTarget = $"{peer.Target}:{peer.Port}";
        ShowOptions = true;
        StatusMessage = string.Format(Localizer.T("{0} selected: send or receive files below."), peer.Alias);
    }

    private async Task PickAndSendAsync()
    {
        if (PickFiles is null || await PickFiles() is not { Count: > 0 } files)
            return;

        SendFiles = string.Join(';', files);
        if (string.IsNullOrWhiteSpace(SendTarget) && Peers.Count == 1)
            SendTarget = $"{Peers[0].Target}:{Peers[0].Port}";

        if (string.IsNullOrWhiteSpace(SendTarget))
        {
            ShowOptions = true;
            StatusMessage = Localizer.T("Choose the destination: click Connect on a device and then Send.");
            return;
        }

        await SendAsync();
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
            var transfer = _transfers.LastOrDefault(t => t.Active && SameHost(t.Target, peer));
            items.Add(new LanItemViewModel
            {
                Kind = LanItemKind.Device,
                Source = (object?)transfer ?? peer,
                Icon = IconRoot + "Icons/Symbols/phone_desktop_24_regular.svg",
                Title = $"{peer.Alias} ({peer.Target})",
                Subtitle = transfer is null ? string.Format(Localizer.T("{0} • port {1}"), peer.Model, peer.Port) : transfer.DeviceLine,
                StatusText = transfer?.Status ?? "Online",
                StatusTone = transfer?.Tone ?? StatusBadgeSeverity.Success,
                ShowProgress = transfer is not null,
                IsIndeterminate = transfer?.Percentage is null,
                ProgressValue = transfer?.Percentage ?? 0,
                ActionLabel = transfer is null ? Localizer.T("Connect") : Localizer.T("Cancel"),
                ItemActionCommand = transfer is null ? _connect : _cancel,
            });
        }

        foreach (var transfer in Enumerable.Reverse(_transfers))
        {
            items.Add(new LanItemViewModel
            {
                Kind = LanItemKind.Transfer,
                Source = transfer,
                Icon = IconRoot + "Icons/Symbols/arrow_sync_24_regular.svg",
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

        _recent.Clear();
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
                Icon = IconRoot + "Icons/Symbols/document_24_regular.svg",
                Title = file.Name,
                Subtitle = $"{origin} • {FormatSize(file.Length)}",
                StatusText = Localizer.T("Ready"),
                StatusTone = StatusBadgeSeverity.Success,
                ActionLabel = CanImport(file) ? Localizer.T("Import") : Localizer.T("Open folder"),
                ItemActionCommand = _fileAction,
            };
            if (_recent.Count < 3)
                _recent.Add(item);
            items.Add(item);
        }

        SetItems(items);
        IsOnline = Peers.Count > 0 || IsServing;
        Summary = string.Format(Localizer.T("{0} online • Port {1} {2}"), Peers.Count == 1 ? Localizer.T("1 device") : string.Format(Localizer.T("{0} devices"), Peers.Count), ServePort, IsServing ? Localizer.T("active") : Localizer.T("inactive"));
    }

    protected override void OnFilterChanged() => Rebuild();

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
                Rebuild();
                StatusMessage = result.Message ?? Localizer.T("LAN discovery failed.");
                return;
            }

            foreach (var peer in result.Value)
                Peers.Add(new LanPeerRow(peer.Info.Alias, peer.Address.ToString(), peer.Info.Port, peer.Info.DeviceModel ?? Localizer.T("Device")));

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

        Directory.CreateDirectory(ShareDirectory.Trim());
        _serveCancellation = new CancellationTokenSource();
        IsServing = true;
        try
        {
            var request = new LanServeRequest(ShareDirectory.Trim(), port, NullIfBlank(ServePin));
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
