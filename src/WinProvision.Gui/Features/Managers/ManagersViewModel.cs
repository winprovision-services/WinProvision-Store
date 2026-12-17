using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;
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

    public ManagerExecutableInfo Info { get; set; } = new(null, string.Empty);

    public bool IsChecked { get; set; }

    public bool IsEnabled => !ManagerPreferencesStore.Get(ProviderId).Disabled;

    public (string Text, StatusBadgeSeverity Severity) Badge =>
        !IsEnabled ? ("Desativado", StatusBadgeSeverity.Warning)
        : !IsChecked ? ("Verificando...", StatusBadgeSeverity.Info)
        : IsHealthy ? ("Pronto", StatusBadgeSeverity.Success)
        : Info.ExecutablePath is not null ? ("Falhou", StatusBadgeSeverity.Error)
        : ("Não encontrado", StatusBadgeSeverity.Error);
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

    private readonly MultiProviderOrchestrator? _operations;

    private readonly ISettingsStore? _settings;

    public ManagersViewModel(IEngineManagement engines, MultiProviderOrchestrator? operations = null, ISettingsStore? settings = null)
    {
        _settings = settings;
        _operations = operations;
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));

        Managers = [];
        foreach (var id in _engines.KnownProviders)
            Managers.Add(new ManagerHealthRow(id, ProviderDisplayNames.For(id), row => RepairRowAsync(row)));

        Sources = [];
        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(), () => !IsBusy);
        LoadSourcesCommand = new AsyncRelayCommand(() => LoadSourcesAsync(), () => !IsBusy);
    }

    /// <summary>Estado do caminho personalizado de um gerenciador: se a permissão está ligada e o caminho salvo.</summary>
    public async Task<(bool Allowed, string Path)> GetCustomPathAsync(string providerId, CancellationToken cancellationToken = default)
    {
        if (_settings is null || (await _settings.LoadAsync(cancellationToken)).Value is not { } settings)
            return (false, string.Empty);

        return (settings.Managers.AllowCustomPaths, settings.Managers.Paths.GetValueOrDefault(providerId) ?? string.Empty);
    }

    /// <summary>Grava (ou, com texto vazio, remove) o caminho do gerenciador. Devolve a mensagem de erro, se houver.</summary>
    public async Task<string?> SetCustomPathAsync(string providerId, string? path, CancellationToken cancellationToken = default)
    {
        if (_settings is null || (await _settings.LoadAsync(cancellationToken)).Value is not { } settings)
            return "As configurações não estão disponíveis.";

        if (!settings.Managers.AllowCustomPaths)
            return "Ative a permissão em Configurações → Direitos de administrador.";

        path = path?.Trim().Trim('"');
        var paths = new Dictionary<string, string>(settings.Managers.Paths, StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(path))
            paths.Remove(providerId);
        else if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            return "Informe o caminho completo de um arquivo que exista.";
        else
            paths[providerId] = path;

        var saved = await _settings.SaveAsync(settings with { Managers = settings.Managers with { Paths = paths } }, cancellationToken);
        if (!saved.IsSuccess)
            return saved.Message ?? "Não foi possível salvar o caminho.";

        await RefreshAsync(cancellationToken);
        NotifyManagersChanged();
        return null;
    }

    /// <summary>Opções da idade mínima de um gerenciador; o valor vazio herda a idade mínima global.</summary>
    public static IReadOnlyList<WinProvision.Gui.Features.Settings.SettingsChoice> MinimumAgeChoices { get; } =
    [
        new WinProvision.Gui.Features.Settings.SettingsChoice("", "Usar o padrão global"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("none", "Sem mínimo"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("1", "1 dia"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("3", "3 dias"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("7", "7 dias"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("14", "14 dias"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("30", "30 dias"),
        new WinProvision.Gui.Features.Settings.SettingsChoice("custom", "Personalizado..."),
    ];

    /// <summary>Se o gerenciador informa a data de lançamento dos pacotes (base da idade mínima).</summary>
    public WinProvision.Contracts.Providers.ReleaseDateSupport GetReleaseDateSupport(string providerId) =>
        _engines.GetReleaseDateSupport(providerId);

    /// <summary>Idade mínima própria do gerenciador (vazio = herda a global) e os dias do modo personalizado.</summary>
    public async Task<(string Age, string CustomDays)> GetMinimumUpdateAgeAsync(string providerId, CancellationToken cancellationToken = default)
    {
        if (_settings is null || (await _settings.LoadAsync(cancellationToken)).Value is not { } settings)
            return (string.Empty, string.Empty);

        return (settings.Packages.ManagerMinimumUpdateAge.GetValueOrDefault(providerId) ?? string.Empty,
            settings.Packages.ManagerMinimumUpdateAgeCustomDays.GetValueOrDefault(providerId) ?? string.Empty);
    }

    /// <summary>
    /// Grava a idade mínima do gerenciador. <paramref name="age"/> vazio volta a herdar a global; <c>custom</c> exige
    /// dias de 0 a 365. Devolve a mensagem de erro, se houver.
    /// </summary>
    public async Task<string?> SetMinimumUpdateAgeAsync(string providerId, string age, string? customDays, CancellationToken cancellationToken = default)
    {
        if (_settings is null || (await _settings.LoadAsync(cancellationToken)).Value is not { } settings)
            return "As configurações não estão disponíveis.";

        var ages = new Dictionary<string, string>(settings.Packages.ManagerMinimumUpdateAge, StringComparer.OrdinalIgnoreCase);
        var days = new Dictionary<string, string>(settings.Packages.ManagerMinimumUpdateAgeCustomDays, StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(age))
        {
            ages.Remove(providerId);
            days.Remove(providerId);
        }
        else if (MinimumAgeChoices.All(choice => choice.Value != age))
        {
            return "Idade mínima desconhecida.";
        }
        else
        {
            ages[providerId] = age;
            if (age != "custom")
            {
                days.Remove(providerId);
            }
            else if (int.TryParse(customDays?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) && value <= 365)
            {
                days[providerId] = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                return "Informe os dias com um número de 0 a 365.";
            }
        }

        var saved = await _settings.SaveAsync(settings with
        {
            Packages = settings.Packages with { ManagerMinimumUpdateAge = ages, ManagerMinimumUpdateAgeCustomDays = days },
        }, cancellationToken);
        return saved.IsSuccess ? null : saved.Message ?? "Não foi possível salvar a idade mínima.";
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

    /// <summary>Consulta a saúde de todos os gerenciadores. Uma falha num motor não interrompe os demais.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            foreach (var row in Managers)
            {
                var result = await _engines.CheckHealthAsync(row.ProviderId, cancellationToken);
                row.Info = await _engines.GetInfoAsync(row.ProviderId, cancellationToken);
                row.IsChecked = true;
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

    /// <summary>Um gerenciador foi ativado, desativado ou mudou de ferramenta: as listas precisam recarregar.</summary>
    public event Action? ManagersChanged;

    /// <summary>Pedido para abrir a página de registros.</summary>
    public event Action? LogsRequested;

    public void OpenLogs() => LogsRequested?.Invoke();

    public void SetEnabled(ManagerHealthRow row, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(row);
        ManagerPreferencesStore.Update(row.ProviderId, p => p with { Disabled = !enabled });
        ManagersChanged?.Invoke();
    }

    public void NotifyManagersChanged() => ManagersChanged?.Invoke();

    public async Task AddSourceAsync(string name, string url)
    {
        if (SelectedManager is not { } row)
            return;

        var result = _operations is null
            ? await _engines.AddSourceAsync(row.ProviderId, name, url)
            : await _operations.AddSourceAsync(row.ProviderId, name, url);
        await LoadSourcesAsync();
        if (!result.IsSuccess)
            StatusMessage = result.Message ?? "Não foi possível adicionar a fonte.";
    }

    public async Task RemoveSourceAsync(SourceRow source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (SelectedManager is not { } row)
            return;

        var result = _operations is null
            ? await _engines.RemoveSourceAsync(row.ProviderId, source.Name)
            : await _operations.RemoveSourceAsync(row.ProviderId, source.Name);
        await LoadSourcesAsync();
        if (!result.IsSuccess)
            StatusMessage = result.Message ?? "Não foi possível remover a fonte.";
    }

    private Task RepairRowAsync(ManagerHealthRow row) => RepairAsync(row, CancellationToken.None);
}
