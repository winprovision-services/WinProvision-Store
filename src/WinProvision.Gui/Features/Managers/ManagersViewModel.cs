using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.Managers;

/// <summary>Linha de um gerenciador (WinGet, Microsoft Store, Chocolatey) com estado de saúde e botão de reparo.</summary>
public sealed partial class ManagerHealthRow : ObservableObject
{
    private readonly Func<ManagerHealthRow, Task> _repair;

    public ManagerHealthRow(string providerId, string displayName, Func<ManagerHealthRow, Task> repair)
    {
        ProviderId = providerId;
        DisplayName = displayName;
        _repair = repair;
        StatusText = "Verificando...";
        RepairCommand = new AsyncRelayCommand(() => _repair(this), () => !IsBusy);
    }

    public string ProviderId { get; }

    public string DisplayName { get; }

    public IAsyncRelayCommand RepairCommand { get; }

    [ObservableProperty]
    private string _statusText;

    [ObservableProperty]
    private bool _isHealthy;

    [ObservableProperty]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value) => RepairCommand.NotifyCanExecuteChanged();
}

/// <summary>Fonte de pacotes exibida na lista de fontes do gerenciador selecionado.</summary>
public sealed record SourceRow(string Name, string Url);

/// <summary>
/// Tela Gerenciadores (BLOCO-35): saúde de cada motor (<see cref="IEngineManagement.CheckHealthAsync"/>), reparo
/// (<see cref="IEngineManagement.RepairAsync"/>) e fontes do gerenciador escolhido (<see cref="IPackageSourceProvider"/>).
/// </summary>
public sealed partial class ManagersViewModel : ObservableObject
{
    private readonly IEngineManagement _engines;

    public ManagersViewModel(IEngineManagement engines)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));

        Managers = [];
        foreach (var id in _engines.KnownProviders)
            Managers.Add(new ManagerHealthRow(id, DisplayNameFor(id), row => RepairRowAsync(row)));

        Sources = [];
        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(), () => !IsBusy);
        LoadSourcesCommand = new AsyncRelayCommand(() => LoadSourcesAsync(), () => !IsBusy);
    }

    public ObservableCollection<ManagerHealthRow> Managers { get; }

    public ObservableCollection<SourceRow> Sources { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand LoadSourcesCommand { get; }

    [ObservableProperty]
    private ManagerHealthRow? _selectedManager;

    [ObservableProperty]
    private string _statusMessage = "Atualize para verificar os gerenciadores.";

    [ObservableProperty]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value)
    {
        RefreshCommand.NotifyCanExecuteChanged();
        LoadSourcesCommand.NotifyCanExecuteChanged();
        foreach (var row in Managers)
            row.IsBusy = value;
    }

    /// <summary>Mostra o nome amigável do gerenciador pelo id canônico.</summary>
    public static string DisplayNameFor(string providerId) => providerId switch
    {
        "winget" => "WinGet",
        "msstore" => "Microsoft Store",
        "choco" => "Chocolatey",
        _ => providerId,
    };

    /// <summary>Consulta a saúde de todos os gerenciadores. Uma falha num motor não interrompe os demais.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            foreach (var row in Managers)
            {
                var result = await _engines.CheckHealthAsync(row.ProviderId, cancellationToken);
                row.IsHealthy = result.IsSuccess && result.Value;
                row.StatusText = row.IsHealthy
                    ? "Pronto"
                    : result.Message ?? "Indisponível. Use Reparar para provisionar.";
            }

            StatusMessage = $"{Managers.Count(r => r.IsHealthy)} de {Managers.Count} gerenciador(es) pronto(s).";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Reparo (bootstrap) de um gerenciador, seguido de nova verificação de saúde.</summary>
    public async Task RepairAsync(ManagerHealthRow row, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(row);
        string repairMessage;
        IsBusy = true;
        try
        {
            row.StatusText = "Reparando...";
            var result = await _engines.RepairAsync(row.ProviderId, null, cancellationToken);
            repairMessage = result.IsSuccess
                ? $"{row.DisplayName}: reparo concluído."
                : $"{row.DisplayName}: {result.Message ?? "falha no reparo."}";
        }
        finally
        {
            IsBusy = false;
        }

        // A nova verificação sobrescreve a mensagem de status; a do reparo é preservada na frente.
        await RefreshAsync(cancellationToken);
        StatusMessage = $"{repairMessage} {StatusMessage}";
    }

    /// <summary>Carrega as fontes do gerenciador selecionado. Gerenciador sem fontes mostra a mensagem, sem lista.</summary>
    public async Task LoadSourcesAsync(CancellationToken cancellationToken = default)
    {
        Sources.Clear();
        if (SelectedManager is null)
        {
            StatusMessage = "Selecione um gerenciador para ver as fontes.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _engines.GetSourcesAsync(SelectedManager.ProviderId, cancellationToken);
            if (!result.IsSuccess || result.Value is null)
            {
                StatusMessage = result.Message ?? "Não foi possível listar as fontes.";
                return;
            }

            foreach (var source in result.Value)
                Sources.Add(new SourceRow(source.Name, source.Url ?? string.Empty));

            StatusMessage = Sources.Count == 0
                ? "Nenhuma fonte configurada."
                : $"{Sources.Count} fonte(s) em {SelectedManager.DisplayName}.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private Task RepairRowAsync(ManagerHealthRow row) => RepairAsync(row, CancellationToken.None);
}
