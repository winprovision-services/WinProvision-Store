using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Providers.Provisioning.Orchestrator;

namespace WinProvision.Gui.Features.Provisioning;

/// <summary>Linha de pacote do perfil, com comando de remoção que devolve a própria linha à tela.</summary>
public sealed class ProfilePackageRow
{
    public ProfilePackageRow(int index, string provider, string id, string version, string scope, Action<ProfilePackageRow> remove)
    {
        Index = index;
        Provider = provider;
        Id = id;
        Version = version;
        Scope = scope;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public int Index { get; }

    public string Provider { get; }

    public string Id { get; }

    public string Version { get; }

    public string Scope { get; }

    public IRelayCommand RemoveCommand { get; }
}

/// <summary>
/// Executa o perfil numa fase. A GUI passa <see cref="ExecutionPhase.Interactive"/>: a execução imediata. As fases
/// <c>SetupComplete</c>/<c>FirstLogon</c> exigem o caminho do executável da CLI e ficam com <c>winprovision apply</c>.
/// </summary>
public delegate Task<OperationResult> ProfileRunner(ProvisioningProfile profile, ExecutionPhase phase, CancellationToken cancellationToken);

/// <summary>
/// Tela Provisionamento (BLOCO-35): abre, valida, edita pacotes, salva e executa um <see cref="ProvisioningProfile"/>.
/// Os ajustes, a limpeza Appx e o Office são editados no JSON, e a tela mostra o resumo de cada seção.
/// </summary>
public sealed partial class ProvisioningViewModel : ExtensionPageViewModelBase
{
    /// <summary>Limite de leitura de um perfil (1 MB): perfis reais são pequenos; evita carregar arquivos grandes na RAM.</summary>
    public const long MaxProfileBytes = 1024 * 1024;

    // Vocabulário do perfil (mesmo de ProvisioningRouting, que é interno ao domínio de provisionamento).
    private static readonly string[] KnownProfileProviders = ["winget", "msstore", "choco", "winps", "pwsh"];

    private readonly ProfileRunner _runner;
    private ProvisioningProfile? _current;

    public ProvisioningViewModel(ProfileRunner runner)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        Packages = [];
        LoadCommand = new AsyncRelayCommand(() => LoadAsync(FilePath));
        SaveCommand = new AsyncRelayCommand(() => SaveAsync(FilePath), () => _current is not null);
        ValidateCommand = new RelayCommand(() => { ParseText(); });
        AddPackageCommand = new RelayCommand(AddPackage);
        RunCommand = new AsyncRelayCommand(() => RunAsync(), () => !IsBusy);
        Title = "Provisionamento";
        SearchPlaceholder = "Pesquisar pacotes do perfil";
        StatusMessage = "Abra um perfil .json ou adicione pacotes.";
        Actions.Add(new("Abrir", LoadCommand));
        Actions.Add(new("Salvar", SaveCommand));
        Actions.Add(new("Executar perfil", new AsyncRelayCommand(ConfirmAndRunAsync), IsPrimary: true));
        _removeItem = new RelayCommand<ExtensionItemViewModel>(item => RemovePackage(item?.Source as ProfilePackageRow));
        SetProfile(new ProvisioningProfile(ProvisioningProfile.CurrentSchemaVersion));
    }

    private readonly RelayCommand<ExtensionItemViewModel> _removeItem;

    /// <summary>A execução altera o sistema: a view confirma antes.</summary>
    public Func<Task<bool>>? ConfirmRun { get; set; }

    private async Task ConfirmAndRunAsync()
    {
        if (ConfirmRun is not null && await ConfirmRun())
            await RunCommand.ExecuteAsync(null);
    }

    public ObservableCollection<ProfilePackageRow> Packages { get; }

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand SaveCommand { get; }

    public IRelayCommand ValidateCommand { get; }

    public IRelayCommand AddPackageCommand { get; }

    public IAsyncRelayCommand RunCommand { get; }

    [ObservableProperty]
    private string _filePath = string.Empty;

    /// <summary>JSON do perfil. Editar o texto não muda o perfil até "Validar", "Salvar" ou "Executar".</summary>
    [ObservableProperty]
    private string _profileText = string.Empty;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private string _newProvider = "winget";

    [ObservableProperty]
    private string _newId = string.Empty;

    [ObservableProperty]
    private string _newVersion = string.Empty;

    [ObservableProperty]
    private string _newScope = "Default";

    protected override void OnBusyChanged(bool value)
    {
        RunCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Perfil atual, já validado. <c>null</c> só antes da primeira carga.</summary>
    public ProvisioningProfile? CurrentProfile => _current;

    /// <summary>Lê um perfil do disco (até <see cref="MaxProfileBytes"/>) e o carrega na tela.</summary>
    public async Task LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusMessage = "Arquivo de perfil não encontrado.";
            return;
        }

        if (new FileInfo(path).Length > MaxProfileBytes)
        {
            StatusMessage = "Perfil maior que 1 MB; não será carregado.";
            return;
        }

        var text = await File.ReadAllTextAsync(path, cancellationToken);
        var parsed = ProvisioningProfileCodec.Parse(text);
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            ProfileText = text;
            StatusMessage = parsed.Message ?? "Perfil inválido.";
            return;
        }

        FilePath = path;
        SetProfile(parsed.Value);
        StatusMessage = $"Perfil carregado de {path}.";
    }

    /// <summary>Grava o perfil validado. Se o texto editado for inválido, nada é gravado.</summary>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!ParseText() || _current is null)
            return;

        if (string.IsNullOrWhiteSpace(path))
        {
            StatusMessage = "Informe o caminho para salvar o perfil.";
            return;
        }

        await File.WriteAllTextAsync(path.Trim(), ProvisioningProfileCodec.Serialize(_current), cancellationToken);
        FilePath = path.Trim();
        StatusMessage = $"Perfil salvo em {FilePath}.";
    }

    /// <summary>Valida o JSON digitado e atualiza a lista e o resumo. Devolve <c>false</c> com a mensagem de erro.</summary>
    public bool ParseText()
    {
        var parsed = ProvisioningProfileCodec.Parse(ProfileText);
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            StatusMessage = parsed.Message ?? "Perfil inválido.";
            return false;
        }

        SetProfile(parsed.Value);
        StatusMessage = "Perfil válido.";
        return true;
    }

    /// <summary>Adiciona um pacote (provedor winget, choco ou msstore) ao perfil atual.</summary>
    public void AddPackage()
    {
        if (_current is null || !ParseText() || _current is null)
            return;

        var provider = NewProvider.Trim().ToLowerInvariant();
        if (!KnownProfileProviders.Contains(provider))
        {
            StatusMessage = "Provedor inválido. Use winget, choco ou msstore.";
            return;
        }

        if (string.IsNullOrWhiteSpace(NewId))
        {
            StatusMessage = "Informe o identificador do pacote.";
            return;
        }

        var package = new ProfilePackage(
            provider,
            NewId.Trim(),
            string.IsNullOrWhiteSpace(NewVersion) ? null : NewVersion.Trim(),
            string.IsNullOrWhiteSpace(NewScope) ? null : NewScope.Trim());

        var list = new List<ProfilePackage>(_current.Packages ?? []) { package };
        ApplyChange(_current with { Packages = list }, $"Pacote {package.Id} adicionado.");
        NewId = string.Empty;
        NewVersion = string.Empty;
    }

    /// <summary>Remove o pacote da linha pelo índice atual da lista.</summary>
    public void RemovePackage(ProfilePackageRow? row)
    {
        if (_current is null || row is null || _current.Packages is null || row.Index < 0 || row.Index >= _current.Packages.Count)
            return;

        var list = new List<ProfilePackage>(_current.Packages);
        var removed = list[row.Index];
        list.RemoveAt(row.Index);
        ApplyChange(_current with { Packages = list }, $"Pacote {removed.Id} removido.");
    }

    /// <summary>Executa o perfil validado na fase interativa. Não executa perfil vazio.</summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (!ParseText() || _current is null)
            return;

        if (_current.IsEmpty)
        {
            StatusMessage = "O perfil está vazio: nada a executar.";
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = "Executando o perfil...";
            var result = await _runner(_current, ExecutionPhase.Interactive, cancellationToken);
            StatusMessage = result.IsSuccess
                ? "Perfil executado com sucesso."
                : result.Message ?? "Falha ao executar o perfil.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyChange(ProvisioningProfile profile, string message)
    {
        var validation = ProvisioningProfileCodec.Validate(profile);
        if (!validation.IsSuccess)
        {
            StatusMessage = validation.Message ?? "Alteração inválida.";
            return;
        }

        SetProfile(profile);
        StatusMessage = message;
    }

    private void SetProfile(ProvisioningProfile profile)
    {
        _current = profile;
        ProfileText = ProvisioningProfileCodec.Serialize(profile);
        SaveCommand.NotifyCanExecuteChanged();

        Packages.Clear();
        var index = 0;
        foreach (var package in profile.Packages ?? [])
        {
            Packages.Add(new ProfilePackageRow(
                index++,
                package.Provider,
                package.Id,
                package.Version ?? "última",
                package.Scope ?? "Default",
                RemovePackage));
        }

        var tweaks = profile.Tweaks?.Count ?? 0;
        var appx = profile.AppxCleanup?.Packages.Count ?? 0;
        var office = profile.Office is null ? "não" : "sim";
        SetItems(Packages.Select(row => new ExtensionItemViewModel
        {
            Source = row,
            Icon = IconRoot + "Symbols/box_24_regular.svg",
            Title = row.Id,
            Subtitle = $"Versão: {row.Version} · Escopo: {row.Scope}",
            StatusText = row.Provider,
            ActionLabel = "Remover",
            ItemActionCommand = _removeItem,
        }));
        Summary = $"{Packages.Count} pacote(s) · {tweaks} ajuste(s) · remoção Appx: {appx} · Office: {office}";
        Detail = Summary;
    }
}
