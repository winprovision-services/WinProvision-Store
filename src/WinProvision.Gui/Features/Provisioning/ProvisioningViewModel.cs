using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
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
/// Tela Provisionamento (BLOCO-35, BLOCO-100): biblioteca de perfis com as abas Perfis, Pacotes e Histórico.
/// Os ajustes, a limpeza Appx e o Office são editados no JSON, e a aba Pacotes mostra o resumo de cada seção.
/// </summary>
public sealed partial class ProvisioningViewModel : ExtensionPageViewModelBase
{
    /// <summary>Limite de leitura de um perfil (1 MB): perfis reais são pequenos; evita carregar arquivos grandes na RAM.</summary>
    public const long MaxProfileBytes = 1024 * 1024;

    // Vocabulário do perfil (mesmo de ProvisioningRouting, que é interno ao domínio de provisionamento).
    private static readonly string[] KnownProfileProviders = ["winget", "msstore", "choco", "winps", "pwsh"];

    private const string Symbols = IconRoot + "Icons/Symbols/";
    private const int MaxHistory = 50;

    private readonly ProfileRunner _runner;
    private readonly string? _directory;
    private readonly List<ProfileEntry> _profiles = [];
    private readonly Dictionary<ProfileEntry, ExtensionItemViewModel> _cards = [];
    private readonly List<ProfileRun> _history = [];
    private readonly RelayCommand<ExtensionItemViewModel> _removeItem;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _cardAction;
    private ProvisioningProfile? _current;
    private ProfileEntry? _selected;

    public ProvisioningViewModel(ProfileRunner runner, string? profilesDirectory = null, ProfileOffice? office = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _directory = profilesDirectory;
        Packages = [];
        LoadCommand = new AsyncRelayCommand(() => LoadAsync(FilePath));
        SaveCommand = new AsyncRelayCommand(() => SaveAsync(FilePath), () => _current is not null);
        ValidateCommand = new RelayCommand(() => { ParseText(); });
        AddPackageCommand = new RelayCommand(AddPackage);
        RunCommand = new AsyncRelayCommand(() => RunAsync(), () => !IsBusy);
        ImportCommand = new AsyncRelayCommand(ImportAsync);
        _removeItem = new RelayCommand<ExtensionItemViewModel>(item => RemovePackage(item?.Source as ProfilePackageRow));
        _cardAction = new AsyncRelayCommand<ExtensionItemViewModel>(CardActionAsync);

        Title = "Provisionamento";
        SearchPlaceholder = Localizer.T("Search profiles and packages");
        Actions.Add(new("Importar JSON", ImportCommand, icon: IconRoot + "Icons/fluent/mcp/arrow_import_20_regular.svg"));
        Actions.Add(new(Localizer.T("Apply profile"), new AsyncRelayCommand(ConfirmAndRunAsync), IsPrimary: true,
            icon: IconRoot + "Icons/fluent/mcp/play_20_regular.svg"));
        MenuActions.Add(new(Localizer.T("Open profiles folder"), new RelayCommand(OpenProfilesFolder)));
        AddFilters(
            new("Perfis", item => item.Source is ProfileEntry),
            new("Pacotes", item => item.Source is ProfilePackageRow),
            new(Localizer.T("History"), item => item.Source is ProfileRun));

        LoadLibrary(office);
        LoadHistory();
        Select(_profiles[0]);
    }

    /// <summary>A execução altera o sistema: a view confirma antes.</summary>
    public Func<Task<bool>>? ConfirmRun { get; set; }

    /// <summary>Seletor de arquivo da view; devolve <c>null</c> se o usuário cancelar.</summary>
    public Func<Task<string?>>? PickFile { get; set; }

    public IAsyncRelayCommand ImportCommand { get; }

    public IReadOnlyList<ProfileEntry> Profiles => _profiles;

    public ProfileEntry? SelectedProfile => _selected;

    public bool IsPackagesTab => FilterIndex == 1;

    public bool IsHistoryEmpty => FilterIndex == 2 && _history.Count == 0;

    public string Header =>
        string.Format(Localizer.T("{0} • Mode: WinGet + GSudo"), _profiles.Count == 1 ? Localizer.T("1 profile available") : string.Format(Localizer.T("{0} profiles available"), _profiles.Count));

    protected override void OnFilterChanged()
    {
        OnPropertyChanged(nameof(IsPackagesTab));
        OnPropertyChanged(nameof(IsHistoryEmpty));
    }

    protected override void OnCurrentSelected(ExtensionItemViewModel item)
    {
        if (item.Source is ProfileEntry entry && entry != _selected && !IsBusy)
            Select(entry);
    }

    /// <summary>Torna o perfil o atual: os pacotes, o JSON e o "Aplicar perfil" passam a valer para ele.</summary>
    public void Select(ProfileEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _selected = entry;
        FilePath = entry.Path;
        SetProfile(entry.Profile);
    }

    private async Task CardActionAsync(ExtensionItemViewModel? item)
    {
        if (item?.Source is not ProfileEntry entry || IsBusy)
            return;

        Select(entry);
        if (IsEditable(entry))
            SelectFilter(Filters[1]);
        else
            await ConfirmAndRunAsync();
    }

    private async Task ConfirmAndRunAsync()
    {
        if (!IsBusy && ConfirmRun is not null && await ConfirmRun())
            await RunCommand.ExecuteAsync(null);
    }

    private async Task ImportAsync()
    {
        if (IsBusy || PickFile is null || await PickFile() is not { Length: > 0 } source)
            return;

        await LoadAsync(source);
        if (_directory is null || _selected is null || _selected.Path != source)
            return;

        // Copia para a biblioteca, para o perfil continuar na lista na próxima abertura.
        var target = Path.Combine(_directory, _selected.Key + ".json");
        try
        {
            Directory.CreateDirectory(_directory);
            await File.WriteAllTextAsync(target, ProvisioningProfileCodec.Serialize(_selected.Profile));
            _selected.Path = FilePath = target;
            StatusMessage = $"Perfil {_selected.Name} importado.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = string.Format(Localizer.T("Profile loaded, but not copied to the library: {0}"), ex.Message);
        }
    }

    private void OpenProfilesFolder()
    {
        if (_directory is null)
            return;

        try
        {
            Directory.CreateDirectory(_directory);
            Process.Start(new ProcessStartInfo(_directory) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            StatusMessage = ex.Message;
        }
    }

    private void LoadLibrary(ProfileOffice? office)
    {
        foreach (var (key, profile) in BuiltInProfiles.Create(office))
            Upsert(key, profile, _directory is null ? "" : Path.Combine(_directory, key + ".json"));

        if (_directory is null || !Directory.Exists(_directory))
            return;

        foreach (var path in Directory.EnumerateFiles(_directory, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (new FileInfo(path).Length <= MaxProfileBytes
                    && ProvisioningProfileCodec.Parse(File.ReadAllText(path)).Value is { } profile)
                    Upsert(Path.GetFileNameWithoutExtension(path), profile, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Um arquivo ilegível não esconde os demais.
            }
        }
    }

    private ProfileEntry Upsert(string key, ProvisioningProfile profile, string path)
    {
        var entry = _profiles.Find(item => item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            _profiles.Add(entry = new ProfileEntry(key, profile, path));
        }
        else
        {
            entry.Profile = profile;
            entry.Path = path;
        }

        return entry;
    }

    private static bool IsEditable(ProfileEntry entry) =>
        entry.Key == BuiltInProfiles.Office || entry.Profile.Office is not null;

    private ExtensionItemViewModel Card(ProfileEntry entry)
    {
        if (!_cards.TryGetValue(entry, out var card))
        {
            var icon = IsEditable(entry) ? "profile_office_24.svg"
                : entry.Profile.Tweaks is { Count: > 0 } ? "profile_laptop_24.svg"
                : "profile_checklist_24.svg";
            _cards[entry] = card = new ExtensionItemViewModel
            {
                Source = entry,
                Icon = Symbols + icon,
                ItemActionCommand = _cardAction,
                ActionLabel = IsEditable(entry) ? "Editar" : "Aplicar",
                ActionIcon = Symbols + (IsEditable(entry) ? "edit_20_regular.svg" : "open_24_regular.svg"),
            };
        }

        card.Title = entry.Name;
        card.Subtitle = Describe(entry);
        (card.StatusText, card.StatusTone) = Badge(entry);
        return card;
    }

    private (string Text, StatusBadgeSeverity Tone) Badge(ProfileEntry entry) => entry switch
    {
        _ when entry == _selected => ("Selecionado", StatusBadgeSeverity.Info),
        _ when entry.Profile.Office is not null => ("Pronto", StatusBadgeSeverity.Success),
        { Key: BuiltInProfiles.Office } => ("Pendente", StatusBadgeSeverity.Warning),
        { Key: BuiltInProfiles.Essentials } => (Localizer.T("Default"), StatusBadgeSeverity.Info),
        _ => ("", StatusBadgeSeverity.Info),
    };

    private static string Describe(ProfileEntry entry)
    {
        var profile = entry.Profile;
        var packages = profile.Packages ?? [];
        var modules = packages.Count(package => package.Provider is "pwsh" or "winps");
        var apps = packages.Count - modules;
        var first = apps == 1 ? "1 pacote" : $"{apps} pacotes";
        if (profile.Tweaks is { Count: > 0 })
            first += $" ({string.Join(", ", packages.Take(4).Select(package => package.Id == "7zip.7zip" ? "7-Zip" : package.Id.Split('.')[^1]))})";

        var parts = new List<string> { first };
        if (modules > 0)
            parts.Add(modules == 1 ? Localizer.T("1 PowerShell module") : string.Format(Localizer.T("{0} PowerShell modules"), modules));
        if (profile.Tweaks is { Count: > 0 } tweaks)
            parts.Add(tweaks.Count == 1 ? Localizer.T("1 Windows tweak") : string.Format(Localizer.T("{0} Windows tweaks"), tweaks.Count));

        if (profile.Office is not null)
            parts.Add(Localizer.T("Office linked"));
        else if (entry.Key == BuiltInProfiles.Office)
            parts.Add(Localizer.T("Office not linked yet"));
        else if (profile.Tweaks is not { Count: > 0 })
            parts.Add(profile.IsEmpty ? Localizer.T("Empty") : Localizer.T("Ready to apply"));

        return string.Join(" • ", parts);
    }

    private void Publish()
    {
        SetItems(
        [
            .. _profiles.Select(Card),
            .. Packages.Select(row => new ExtensionItemViewModel
            {
                Source = row,
                Icon = Symbols + "box_24_regular.svg",
                Title = row.Id,
                Subtitle = string.Format(Localizer.T("Version: {0} · Scope: {1}"), row.Version, row.Scope),
                StatusText = row.Provider,
                ActionLabel = "Remover",
                ItemActionCommand = _removeItem,
            }),
            .. _history.Select(run => new ExtensionItemViewModel
            {
                Source = run,
                Icon = Symbols + "history_24_regular.svg",
                Title = run.Profile,
                Subtitle = $"{run.When} • {run.Result}",
            }),
        ]);
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(IsHistoryEmpty));
    }

    private string? HistoryPath => _directory is null ? null : Path.Combine(_directory, "history.log");

    private void LoadHistory()
    {
        if (HistoryPath is not { } path || !File.Exists(path))
            return;

        try
        {
            foreach (var line in File.ReadLines(path).Take(MaxHistory))
            {
                if (line.Split('\t') is [var when, var profile, var result])
                    _history.Add(new ProfileRun(when, profile, result));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = ex.Message;
        }
    }

    private void Record(string result)
    {
        static string Clean(string text) => text.ReplaceLineEndings(" ").Replace('\t', ' ');

        _history.Insert(0, new ProfileRun(
            DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
            Clean(_selected?.Name ?? "Perfil"),
            Clean(result)));
        if (_history.Count > MaxHistory)
            _history.RemoveAt(MaxHistory);
        Publish();

        if (HistoryPath is not { } path)
            return;

        try
        {
            Directory.CreateDirectory(_directory!);
            File.WriteAllLines(path, _history.Select(run => $"{run.When}\t{run.Profile}\t{run.Result}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = string.Format(Localizer.T("{0} The history was not saved: {1}"), result, ex.Message);
        }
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
            StatusMessage = Localizer.T("Profile file not found.");
            return;
        }

        if (new FileInfo(path).Length > MaxProfileBytes)
        {
            StatusMessage = Localizer.T("Profile larger than 1 MB; it will not be loaded.");
            return;
        }

        var text = await File.ReadAllTextAsync(path, cancellationToken);
        var parsed = ProvisioningProfileCodec.Parse(text);
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            ProfileText = text;
            StatusMessage = parsed.Message ?? Localizer.T("Invalid profile.");
            return;
        }

        Select(Upsert(Path.GetFileNameWithoutExtension(path), parsed.Value, path));
        StatusMessage = string.Format(Localizer.T("Profile loaded from {0}."), path);
    }

    /// <summary>Grava o perfil validado. Se o texto editado for inválido, nada é gravado.</summary>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!ParseText() || _current is null)
            return;

        if (string.IsNullOrWhiteSpace(path))
        {
            StatusMessage = Localizer.T("Enter the path to save the profile.");
            return;
        }

        if (_directory is not null && Path.GetDirectoryName(path.Trim()) == _directory)
            Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(path.Trim(), ProvisioningProfileCodec.Serialize(_current), cancellationToken);
        FilePath = path.Trim();
        StatusMessage = string.Format(Localizer.T("Profile saved to {0}."), FilePath);
    }

    /// <summary>Valida o JSON digitado e atualiza a lista e o resumo. Devolve <c>false</c> com a mensagem de erro.</summary>
    public bool ParseText()
    {
        var parsed = ProvisioningProfileCodec.Parse(ProfileText);
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            StatusMessage = parsed.Message ?? Localizer.T("Invalid profile.");
            return false;
        }

        SetProfile(parsed.Value);
        StatusMessage = Localizer.T("Valid profile.");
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
            StatusMessage = Localizer.T("Invalid provider. Use winget, choco or msstore.");
            return;
        }

        if (string.IsNullOrWhiteSpace(NewId))
        {
            StatusMessage = Localizer.T("Enter the package identifier.");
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
            StatusMessage = Localizer.T("The profile is empty: nothing to run.");
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = Localizer.T("Running the profile...");
            var result = await _runner(_current, ExecutionPhase.Interactive, cancellationToken);
            var message = result.IsSuccess
                ? Localizer.T("Profile ran successfully.")
                : result.Message ?? Localizer.T("Failed to run the profile.");
            StatusMessage = message;
            Record(message);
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
            StatusMessage = validation.Message ?? Localizer.T("Invalid change.");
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
                package.Version ?? Localizer.T("latest"),
                package.Scope ?? "Default",
                RemovePackage));
        }

        var tweaks = profile.Tweaks?.Count ?? 0;
        var appx = profile.AppxCleanup?.Packages.Count ?? 0;
        var office = profile.Office is null ? Localizer.T("no") : Localizer.T("yes");
        Summary = string.Format(Localizer.T("{0} package(s) · {1} tweak(s) · Appx removal: {2} · Office: {3}"), Packages.Count, tweaks, appx, office);
        if (_selected is not null)
            _selected.Profile = profile;
        Publish();
    }
}
