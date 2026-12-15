using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Platform.LanDistribution;

namespace WinProvision.Gui.Features.Lan;

/// <summary>Peer da LAN exibido na tela (alias, endereço e porta). <see cref="Target"/> é o que o envio/recebimento aceita.</summary>
public sealed record LanPeerRow(string Alias, string Target, int Port)
{
    public string Summary => $"{Alias} — {Target}:{Port}";
}

/// <summary>
/// Tela LAN (BLOCO-35): descoberta de peers (LocalSend v2), modo <i>Serve</i> (pasta + PIN opcional) e envio/recebimento
/// de instaladores. Toda a lógica de rede fica em <see cref="ILanDistributionService"/>; esta tela só valida a entrada.
/// </summary>
public sealed partial class LanViewModel : ObservableObject, IDisposable
{
    private readonly ILanDistributionService _lan;
    private CancellationTokenSource? _serveCancellation;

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
    }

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

    [ObservableProperty]
    private string _statusMessage = "Pronto. Procure peers, compartilhe uma pasta ou envie arquivos.";

    [ObservableProperty]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value)
    {
        DiscoverCommand.NotifyCanExecuteChanged();
        StartServeCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
        PullCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsServingChanged(bool value)
    {
        StartServeCommand.NotifyCanExecuteChanged();
        StopServeCommand.NotifyCanExecuteChanged();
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
                StatusMessage = result.Message ?? "Falha na descoberta LAN.";
                return;
            }

            foreach (var peer in result.Value)
                Peers.Add(new LanPeerRow(peer.Info.Alias, peer.Address.ToString(), peer.Info.Port));

            StatusMessage = Peers.Count == 0
                ? "Nenhum peer encontrado na rede local."
                : $"{Peers.Count} peer(s) encontrado(s).";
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
            StatusMessage = "Informe a pasta a compartilhar.";
            return;
        }

        if (!int.TryParse(ServePort, out var port) || port is < 1 or > 65535)
        {
            StatusMessage = "Porta inválida. Use um número entre 1 e 65535.";
            return;
        }

        Directory.CreateDirectory(ShareDirectory.Trim());
        _serveCancellation = new CancellationTokenSource();
        IsServing = true;
        try
        {
            var request = new LanServeRequest(ShareDirectory.Trim(), port, NullIfBlank(ServePin));
            var result = await _lan.ServeAsync(request, message => StatusMessage = message, _serveCancellation.Token);
            StatusMessage = result.IsSuccess ? "Compartilhamento encerrado." : result.Message ?? "Falha no modo Serve.";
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
            StatusMessage = "Informe o destino (alias, IP ou URL).";
            return;
        }

        var files = SendFiles.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (files.Length == 0)
        {
            StatusMessage = "Informe ao menos um arquivo para enviar.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _lan.SendAsync(SendTarget.Trim(), files, NullIfBlank(SendPin), cancellationToken);
            StatusMessage = result.IsSuccess && result.Value is not null
                ? $"Enviado: {result.Value.FilesSent} arquivo(s)."
                : result.Message ?? "Falha no envio.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Baixa um arquivo semeado pelo peer (por nome ou SHA-256), verificado antes de publicar.</summary>
    public async Task PullAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(PullTarget) || string.IsNullOrWhiteSpace(PullFile))
        {
            StatusMessage = "Informe o destino e o nome (ou SHA-256) do arquivo.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _lan.PullAsync(
                PullTarget.Trim(),
                PullFile.Trim(),
                NullIfBlank(PullOutDirectory),
                NullIfBlank(PullPin),
                cancellationToken);
            StatusMessage = result.IsSuccess && result.Value is not null
                ? $"Recebido e verificado: {result.Value}"
                : result.Message ?? "Falha ao receber o arquivo.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
