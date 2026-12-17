// Porte adaptado de UniGetUI.Avalonia.ViewModels.DialogPages.InstallOptionsViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Storage;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Dialogs;

/// <summary>O que cada gerenciador aceita; o que ele não aceita fica desativado ou escondido.</summary>
public sealed record InstallOptionsCapabilities(
    bool Admin, bool Interactive, bool SkipHash, bool Versions, bool PreRelease, string[] Architectures,
    bool Scope, bool ScopeAfterInstall, bool Location, bool UninstallPrevious)
{
    public static InstallOptionsCapabilities For(string providerId) => providerId switch
    {
        ProviderIds.WinGet => new(true, true, true, true, false, ["x86", "x64", "arm64"], true, true, true, true),
        ProviderIds.Chocolatey => new(true, true, true, true, true, ["x86"], false, false, false, false),
        ProviderIds.WindowsPowerShell or ProviderIds.PowerShell7 => new(true, false, false, true, false, [], true, false, false, false),
        _ => new(false, true, false, false, false, [], false, false, false, false),
    };
}

[SuppressMessage("Performance", "CA1822", Justification = "Propriedades de texto são o contrato de binding do XAML portado do UniGetUI.")]
public sealed partial class InstallOptionsViewModel : ObservableObject
{
    private const string Latest = "Mais recente";
    private const string PreReleaseLabel = "Pré-lançamento";
    private const string Default = "Padrão";
    private const string UserScope = "Usuário";
    private const string MachineScope = "Máquina";

    private readonly InstallOptions _original;
    private readonly InstallOptionsCapabilities _caps;
    private readonly bool _persist;
    private readonly bool _loaded;
    private bool _wasIgnored;
    private bool _forceKillLoaded;
    private int _generation;

    /// <param name="initial">Opções de um item de coleção; com elas nada é gravado por pacote.</param>
    public InstallOptionsViewModel(PackageRow package, ManualOperationKind operation, InstallOptions? initial = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        Package = package;
        _persist = initial is null;
        _caps = InstallOptionsCapabilities.For(package.Identity.ProviderId);

        var own = initial ?? InstallOptionsStore.LoadOwn(package);
        var options = own ?? InstallOptionsStore.Load(package);
        _original = options;

        DialogTitle = $"Opções de instalação de {package.Name}";
        PlaceholderText = $"As opções de instalação de {package.Name} estão bloqueadas porque ele segue as opções padrão.";
        _packageIcon = LoadIcon(package.IconPath);

        FollowGlobal = options.FollowDefaults ?? (initial is null ? own is null : initial == InstallOptions.Default);
        IsCustomMode = !FollowGlobal;

        AdminChecked = options.RunElevated;
        InteractiveChecked = !options.Silent;
        SkipHashChecked = options.SkipHashCheck;
        UninstallPrevChecked = options.UninstallPreviousVersions;
        UninstallBeforeUpdateChecked = options.UninstallBeforeUpdate;
        SkipMinorChecked = options.SkipMinorUpdates;
        SkipMinorLevelIndex = Math.Clamp(options.SkipMinorUpdatesLevel, 2, 4) - 2;
        SkipMajorChecked = options.SkipMajorUpdates;
        AutoUpdateChecked = options.AutoUpdate;

        VersionOptions.Add(Latest);
        if (_caps.PreRelease)
            VersionOptions.Add(PreReleaseLabel);
        if (options.Version is { Length: > 0 } pinned)
            VersionOptions.Add(pinned);
        SelectedVersion = options.PreRelease && _caps.PreRelease ? PreReleaseLabel : options.Version ?? Latest;

        ArchOptions.Add(Default);
        foreach (var arch in _caps.Architectures)
            ArchOptions.Add(arch);
        SelectedArch = options.Architecture is { } chosen && ArchOptions.Contains(chosen) ? chosen : Default;

        ScopeOptions.Add(Default);
        if (_caps.Scope)
        {
            ScopeOptions.Add(UserScope);
            ScopeOptions.Add(MachineScope);
        }

        SelectedScope = _caps.Scope
            ? options.Scope switch { PackageScope.User => UserScope, PackageScope.Machine => MachineScope, _ => Default }
            : Default;

        LocationText = options.InstallLocation ?? "";
        ParamsInstall = options.InstallParameters ?? "";
        ParamsUpdate = options.UpdateParameters ?? "";
        ParamsUninstall = options.UninstallParameters ?? "";
        PreInstallText = options.PreInstallCommand ?? "";
        PostInstallText = options.PostInstallCommand ?? "";
        AbortInstall = options.AbortOnPreInstallFail;
        PreUpdateText = options.PreUpdateCommand ?? "";
        PostUpdateText = options.PostUpdateCommand ?? "";
        AbortUpdate = options.AbortOnPreUpdateFail;
        PreUninstallText = options.PreUninstallCommand ?? "";
        PostUninstallText = options.PostUninstallCommand ?? "";
        AbortUninstall = options.AbortOnPreUninstallFail;
        foreach (var name in Names(options.KillBeforeOperation))
            KillProcessEntries.Add(new KillProcessEntry(name, Remove));

        IgnoreUpdatesChecked = _wasIgnored =
            InstallOptionsHost.Ignored?.Entries.Any(entry => entry.Key == package.RowKey && entry.Rule == IgnoredUpdatesStore.AllVersions) == true;

        SelectedProfile = ProfileOptions[(int)operation];
        ManualActionLabel = ManualOperations.Label(Operation);
        _loaded = true;
        ApplyProfileEnableState();
        Refresh();
        _ = LoadSettingsAsync();
        _ = LoadVersionsAsync();
    }

    public PackageRow Package { get; }

    /// <summary>Disparado quando o usuário sai para outra tela pelos links do painel.</summary>
    public event EventHandler? CloseRequested;

    public string DialogTitle { get; }
    public string PlaceholderText { get; }
    public string UnlockLabel => "Alterar e desbloquear";
    public string ProfileLabel => "Perfil da operação:";
    public string FollowGlobalLabel => "Seguir as opções padrão ao instalar, atualizar ou desinstalar este pacote";
    public string ChangeDefaultOptionsLabel => "Alterar opções padrão";
    public string GeneralInfoLabel => "As configurações abaixo serão aplicadas sempre que este pacote for instalado, atualizado ou removido.";
    public string VersionLabel => "Versão a instalar:";
    public string ArchLabel => "Arquitetura a instalar:";
    public string ScopeLabel => "Escopo da instalação:";
    public string LocationLabel => "Local de instalação:";
    public string SelectDirLabel => "Selecionar";
    public string ResetDirLabel => "Redefinir";
    public string ParamsInstallLabel => "Argumentos de instalação:";
    public string ParamsUpdateLabel => "Argumentos de atualização:";
    public string ParamsUninstallLabel => "Argumentos de desinstalação:";
    public string CliArgsHintLabel => "Estes campos são independentes: um argumento de instalação não vale para atualização nem desinstalação, e vice-versa.";
    public string LocationPlaceholderHintLabel => "%PACKAGE% é substituído pelo ID do pacote, e %NAME% pelo nome.";
    public string EnvVarSyntaxHintLabel => _percentSyntax
        ? "Variáveis de ambiente usam a sintaxe %VARIÁVEL%."
        : "Variáveis de ambiente usam a sintaxe <VARIÁVEL>.";

    private bool _percentSyntax;
    public string CopyInstallArgsLabel => "Copiar os argumentos de instalação para atualização e desinstalação";
    public string PreInstallLabel => "Comando antes de instalar:";
    public string PostInstallLabel => "Comando depois de instalar:";
    public string AbortInstallLabel => "Cancelar a instalação se o comando anterior falhar";
    public string PreUpdateLabel => "Comando antes de atualizar:";
    public string PostUpdateLabel => "Comando depois de atualizar:";
    public string AbortUpdateLabel => "Cancelar a atualização se o comando anterior falhar";
    public string PreUninstallLabel => "Comando antes de desinstalar:";
    public string PostUninstallLabel => "Comando depois de desinstalar:";
    public string AbortUninstallLabel => "Cancelar a desinstalação se o comando anterior falhar";
    public string CommandPreviewLabel => "Linha de comando a executar:";
    public string TabGeneralLine1 => "Geral";
    public string TabGeneralLine2 => "Versão";
    public string TabLocationLine1 => "Arquitetura";
    public string TabLocationLine2 => "Local e escopo";
    public string TabCLILine1 => "Linha de comando";
    public string TabCLILine2 => "Argumentos";
    public string TabCloseAppsLine1 => "Fechar apps";
    public string TabCloseAppsLine2 => "antes de instalar";
    public string TabPrePostLine1 => "Pré-instalação";
    public string TabPrePostLine2 => "Pós-instalação";
    public string TabGeneralName => "Geral — Versão";
    public string TabLocationName => "Arquitetura — Local e escopo";
    public string TabCLIName => "Linha de comando — Argumentos";
    public string TabCloseAppsName => "Fechar apps — antes de instalar";
    public string TabPrePostName => "Pré-instalação — Pós-instalação";
    public string KillProcessesDescriptionLabel => "Selecione os processos que devem ser fechados antes de instalar, atualizar ou desinstalar este pacote.";
    public string KillProcessesPlaceholderLabel => "Digite os nomes dos processos, separados por vírgulas (,)";
    public string ForceKillLabelText => "Encerrar à força os processos que se recusarem a fechar";
    public string AdminCheckBox_Content => "Executar como administrador";
    public string InteractiveCheckBox_Content => "Instalação interativa";
    public string SkipHashCheckBox_Content => "Ignorar verificação de hash";
    public string UninstallPrevCheckBox_Content => "Desinstalar versões anteriores ao atualizar";
    public string UninstallBeforeUpdateCheckBox_Content => "Desinstalar e reinstalar ao atualizar";
    public string SkipMinorCheckBox_Content => "Ignorar atualizações menores deste pacote";
    public string SkipMinorLevelPrefix_Content => "Ignorar mudanças depois dos primeiros";
    public string SkipMinorLevelSuffix_Content => "números da versão";
    public string SkipMajorCheckBox_Content => "Ignorar atualizações principais deste pacote";
    public string AutoUpdateCheckBox_Content => "Atualizar este pacote automaticamente";
    public string IgnoreUpdatesCheckBox_Content => "Ignorar futuras atualizações deste pacote";
    public string CliDisabledLabel => "Por segurança, os argumentos personalizados vêm desativados. Ative-os nas configurações de segurança do WinProvision.";
    public string PrePostDisabledLabel => "Por segurança, os comandos antes e depois das operações vêm desativados. Ative-os nas configurações de segurança do WinProvision.";
    public string PrePostExplainerLabel => "Você pode definir comandos executados antes ou depois de instalar, atualizar ou desinstalar este pacote. Eles rodam no prompt de comando.";
    public string GoToSecurityLabel => "Ir para as configurações de segurança";
    public string TypedVersionPlaceholder => Latest;

    public bool CanRunAsAdmin => _caps.Admin;
    public bool CanRunInteractively => _caps.Interactive;
    public bool CanUninstallPrev => _caps.UninstallPrevious;
    public bool CanUninstallBeforeUpdate => true;
    public bool HasCustomLocations => _caps.Location;
    public bool LocationEnabled => _caps.Location;
    public bool VersionIsTyped => false;
    public string TypedVersion => "";

    [ObservableProperty] private Bitmap? _packageIcon;
    [ObservableProperty] private bool _followGlobal;
    [ObservableProperty] private bool _isCustomMode;

    public ObservableCollection<string> ProfileOptions { get; } = ["Instalar", "Atualizar", "Desinstalar"];
    [ObservableProperty] private string? _selectedProfile;
    [ObservableProperty] private string _manualActionLabel = "";

    [ObservableProperty] private bool _adminChecked;
    [ObservableProperty] private bool _interactiveChecked;
    [ObservableProperty] private bool _skipHashChecked;
    [ObservableProperty] private bool _skipHashEnabled;
    [ObservableProperty] private bool _uninstallPrevChecked;
    [ObservableProperty] private bool _uninstallBeforeUpdateChecked;
    [ObservableProperty] private bool _versionEnabled;
    public ObservableCollection<string> VersionOptions { get; } = [];
    [ObservableProperty] private string? _selectedVersion;
    [ObservableProperty] private bool _skipMinorChecked;
    public ObservableCollection<string> SkipMinorLevelOptions { get; } = ["1", "2", "3"];
    [ObservableProperty] private int _skipMinorLevelIndex;
    [ObservableProperty] private bool _skipMajorChecked;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAutoUpdateHintVisible))] private bool _autoUpdateChecked;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAutoUpdateHintVisible))] private bool _ignoreUpdatesChecked;
    [ObservableProperty] private string _autoUpdateHint_Content = "";
    public bool IsAutoUpdateHintVisible => AutoUpdateChecked && !IgnoreUpdatesChecked;

    [ObservableProperty] private bool _archEnabled;
    public ObservableCollection<string> ArchOptions { get; } = [];
    [ObservableProperty] private string? _selectedArch;
    [ObservableProperty] private bool _scopeEnabled;
    public ObservableCollection<string> ScopeOptions { get; } = [];
    [ObservableProperty] private string? _selectedScope;
    [ObservableProperty] private string _locationText = "";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CliDisabledWarningVisible))] private bool _cliEnabled;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PrePostDisabledWarningVisible))] private bool _prePostEnabled;
    public bool CliDisabledWarningVisible => !CliEnabled;
    public bool PrePostDisabledWarningVisible => !PrePostEnabled;

    [ObservableProperty] private string _paramsInstall = "";
    [ObservableProperty] private string _paramsUpdate = "";
    [ObservableProperty] private string _paramsUninstall = "";
    [ObservableProperty] private string _preInstallText = "";
    [ObservableProperty] private string _postInstallText = "";
    [ObservableProperty] private bool _abortInstall;
    [ObservableProperty] private string _preUpdateText = "";
    [ObservableProperty] private string _postUpdateText = "";
    [ObservableProperty] private bool _abortUpdate;
    [ObservableProperty] private string _preUninstallText = "";
    [ObservableProperty] private string _postUninstallText = "";
    [ObservableProperty] private bool _abortUninstall;

    public ObservableCollection<KillProcessEntry> KillProcessEntries { get; } = [];
    [ObservableProperty] private string _killProcessNewEntry = "";
    [ObservableProperty] private bool _forceKillChecked;
    [ObservableProperty] private string _commandPreview = "";

    public ManualOperationKind Operation => (ManualOperationKind)Math.Max(0, ProfileOptions.IndexOf(SelectedProfile ?? ""));

    partial void OnFollowGlobalChanged(bool value)
    {
        IsCustomMode = !value;
        Refresh();
    }

    partial void OnSelectedProfileChanged(string? value)
    {
        ManualActionLabel = ManualOperations.Label(Operation);
        ApplyProfileEnableState();
        Refresh();
    }

    partial void OnAdminCheckedChanged(bool value) => Refresh();
    partial void OnInteractiveCheckedChanged(bool value) => Refresh();
    partial void OnSkipHashCheckedChanged(bool value) => Refresh();
    partial void OnUninstallPrevCheckedChanged(bool value) => Refresh();
    partial void OnSelectedVersionChanged(string? value) => Refresh();
    partial void OnSelectedArchChanged(string? value) => Refresh();
    partial void OnSelectedScopeChanged(string? value) => Refresh();
    partial void OnLocationTextChanged(string value) => Refresh();
    partial void OnParamsInstallChanged(string value) => Refresh();
    partial void OnParamsUpdateChanged(string value) => Refresh();
    partial void OnParamsUninstallChanged(string value) => Refresh();

    [RelayCommand]
    private void AddKillProcess()
    {
        foreach (var name in Names(KillProcessNewEntry))
        {
            if (!KillProcessEntries.Any(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                KillProcessEntries.Add(new KillProcessEntry(name, Remove));
        }

        KillProcessNewEntry = "";
    }

    private static string[] Names(string? list) =>
        (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void Remove(KillProcessEntry entry) => KillProcessEntries.Remove(entry);

    [RelayCommand]
    private void ResetLocation() => LocationText = "";

    [RelayCommand]
    private void CopyInstallArgsToOthers() => ParamsUpdate = ParamsUninstall = ParamsInstall;

    [RelayCommand]
    private void Unlock() => FollowGlobal = false;

    [RelayCommand]
    private void ChangeDefaultOptions()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        InstallOptionsHost.OpenManagerSettings?.Invoke(Package.Identity.ProviderId);
    }

    [RelayCommand]
    private void GoToSecuritySettings()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        InstallOptionsHost.OpenSecuritySettings?.Invoke();
    }

    /// <summary>As opções da tela, como seriam gravadas.</summary>
    public InstallOptions Snapshot()
    {
        static string? Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        var version = SelectedVersion is null or Latest or PreReleaseLabel ? null : SelectedVersion;
        return _original with
        {
            FollowDefaults = FollowGlobal,
            RunElevated = AdminChecked,
            Silent = !InteractiveChecked,
            SkipHashCheck = SkipHashChecked,
            UninstallPreviousVersions = UninstallPrevChecked,
            UninstallBeforeUpdate = UninstallBeforeUpdateChecked,
            SkipMinorUpdates = SkipMinorChecked,
            SkipMinorUpdatesLevel = SkipMinorLevelIndex + 2,
            SkipMajorUpdates = SkipMajorChecked,
            AutoUpdate = AutoUpdateChecked,
            Version = version,
            PreRelease = SelectedVersion == PreReleaseLabel,
            Architecture = SelectedArch is null or Default ? null : SelectedArch,
            Scope = SelectedScope switch { UserScope => PackageScope.User, MachineScope => PackageScope.Machine, _ => PackageScope.Default },
            InstallLocation = Text(LocationText),
            InstallParameters = Text(ParamsInstall),
            UpdateParameters = Text(ParamsUpdate),
            UninstallParameters = Text(ParamsUninstall),
            PreInstallCommand = Text(PreInstallText),
            PostInstallCommand = Text(PostInstallText),
            AbortOnPreInstallFail = AbortInstall,
            PreUpdateCommand = Text(PreUpdateText),
            PostUpdateCommand = Text(PostUpdateText),
            AbortOnPreUpdateFail = AbortUpdate,
            PreUninstallCommand = Text(PreUninstallText),
            PostUninstallCommand = Text(PostUninstallText),
            AbortOnPreUninstallFail = AbortUninstall,
            KillBeforeOperation = KillProcessEntries.Count == 0 ? null : string.Join(",", KillProcessEntries.Select(entry => entry.Name)),
        };
    }

    /// <summary>As opções que valem para uma operação agora: as do padrão quando o pacote o segue.</summary>
    public InstallOptions Effective() => FollowGlobal ? InstallOptionsStore.LoadDefaults(Package) : Snapshot();

    /// <summary>Grava as opções do pacote e o que vale fora delas (ignorar atualizações, encerrar à força).</summary>
    public async Task SaveAsync()
    {
        AddKillProcess();
        if (!_persist)
            return;

        InstallOptionsStore.Save(Package, Snapshot());

        if (InstallOptionsHost.Ignored is { } ignored && IgnoreUpdatesChecked != _wasIgnored)
        {
            if (IgnoreUpdatesChecked)
                ignored.Ignore([Package]);
            else
                ignored.Remove(Package.RowKey);
            _wasIgnored = IgnoreUpdatesChecked;
        }

        InstallOptionsHost.IgnoredChanged?.Invoke();

        if (_forceKillLoaded && InstallOptionsHost.Settings is { } store
            && (await store.LoadAsync()).Value is { } settings
            && settings.InstallOptions.ForceKillProcesses != ForceKillChecked)
        {
            await store.SaveAsync(settings with
            {
                InstallOptions = settings.InstallOptions with { ForceKillProcesses = ForceKillChecked },
            });
        }
    }

    private void ApplyProfileEnableState()
    {
        if (!_loaded)
            return;

        var operation = Operation;
        SkipHashEnabled = operation != ManualOperationKind.Uninstall && _caps.SkipHash;
        ArchEnabled = operation != ManualOperationKind.Uninstall && _caps.Architectures.Length > 0;
        VersionEnabled = operation == ManualOperationKind.Install && (_caps.Versions || _caps.PreRelease);
        ScopeEnabled = _caps.Scope && (operation == ManualOperationKind.Install || _caps.ScopeAfterInstall);
    }

    private void Refresh()
    {
        if (_loaded)
            _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var generation = ++_generation;
        var command = await ManualOperations.BuildCommandAsync(Package, Effective(), Operation);
        if (generation == _generation)
            CommandPreview = command.Value ?? command.Message ?? "";
    }

    private async Task LoadSettingsAsync()
    {
        var settings = InstallOptionsHost.Settings is { } store ? (await store.LoadAsync()).Value : null;
        CliEnabled = settings?.InstallOptions.AllowCustomArguments == true;
        PrePostEnabled = settings?.InstallOptions.AllowPrePostCommands == true;
        ForceKillChecked = settings?.InstallOptions.ForceKillProcesses == true;
        _forceKillLoaded = settings is not null;
        _percentSyntax = settings?.InstallOptions.ExpandEnvVarsWithPercentSyntax == true;
        OnPropertyChanged(nameof(EnvVarSyntaxHintLabel));
        AutoUpdateHint_Content = settings?.AutoUpdate switch
        {
            null or { Enabled: false } => "Ligue a instalação automática de atualizações nas configurações para isto ter efeito.",
            { OnlyMarked: false } => "Todos os pacotes já são atualizados automaticamente; isto só muda algo se a opção de atualizar só os marcados estiver ligada.",
            _ => "Este pacote será atualizado na próxima atualização automática.",
        };
    }

    private async Task LoadVersionsAsync()
    {
        if (!_caps.Versions || InstallOptionsHost.ListVersions is not { } list)
            return;

        try
        {
            foreach (var version in await list(Package.Identity))
            {
                if (!VersionOptions.Contains(version))
                    VersionOptions.Add(version);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException or OperationCanceledException)
        {
            // Sem a lista, continuam "Mais recente" e a versão já salva.
        }
    }

    private static Bitmap LoadIcon(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                return new Bitmap(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
        }

        using var fallback = AssetLoader.Open(new Uri("avares://WinProvision.Gui/Assets/package_color.png"));
        return new Bitmap(fallback);
    }
}

/// <summary>Uma entrada da lista "fechar apps antes de instalar".</summary>
public sealed class KillProcessEntry(string name, Action<KillProcessEntry> remove)
{
    public string Name { get; } = name;

    public IRelayCommand RemoveCommand => new RelayCommand(() => remove(this));
}
