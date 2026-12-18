// Porte adaptado de UniGetUI.Avalonia.ViewModels.DialogPages.InstallOptionsViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Storage;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared.Controls;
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
    private static string Latest => Localizer.T("Latest");
    private static string PreReleaseLabel => Localizer.T("Pre-release");
    private static string Default => Localizer.T("Default");
    private static string UserScope => Localizer.T("User");
    private static string MachineScope => Localizer.T("Machine");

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

        DialogTitle = string.Format(Localizer.T("Installation options for {0}"), package.Name);
        PlaceholderText = string.Format(Localizer.T("The installation options for {0} are locked because it follows the default options."), package.Name);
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
    public string UnlockLabel => Localizer.T("Change and unlock");
    public string ProfileLabel => Localizer.T("Operation profile:");
    public string FollowGlobalLabel => Localizer.T("Follow the default options when installing, updating or uninstalling this package");
    public string ChangeDefaultOptionsLabel => Localizer.T("Change default options");
    public string GeneralInfoLabel => Localizer.T("The settings below will be applied whenever this package is installed, updated or removed.");
    public string VersionLabel => Localizer.T("Version to install:");
    public string ArchLabel => Localizer.T("Architecture to install:");
    public string ScopeLabel => Localizer.T("Install scope:");
    public string LocationLabel => Localizer.T("Install location:");
    public string SelectDirLabel => Localizer.T("Select");
    public string ResetDirLabel => Localizer.T("Reset");
    public string ParamsInstallLabel => Localizer.T("Install arguments:");
    public string ParamsUpdateLabel => Localizer.T("Update arguments:");
    public string ParamsUninstallLabel => Localizer.T("Uninstall arguments:");
    public string CliArgsHintLabel => Localizer.T("These fields are independent: an install argument does not apply to update or uninstall, and vice versa.");
    public string LocationPlaceholderHintLabel => Localizer.T("%PACKAGE% is replaced by the package ID, and %NAME% by the name.");
    public string EnvVarSyntaxHintLabel => _percentSyntax
        ? Localizer.T("Environment variables use the %VARIABLE% syntax.")
        : Localizer.T("Environment variables use the <VARIABLE> syntax.");

    private bool _percentSyntax;
    public string CopyInstallArgsLabel => Localizer.T("Copy the install arguments to update and uninstall");
    public string PreInstallLabel => Localizer.T("Command before installing:");
    public string PostInstallLabel => Localizer.T("Command after installing:");
    public string AbortInstallLabel => Localizer.T("Cancel the installation if the previous command fails");
    public string PreUpdateLabel => Localizer.T("Command before updating:");
    public string PostUpdateLabel => Localizer.T("Command after updating:");
    public string AbortUpdateLabel => Localizer.T("Cancel the update if the previous command fails");
    public string PreUninstallLabel => Localizer.T("Command before uninstalling:");
    public string PostUninstallLabel => Localizer.T("Command after uninstalling:");
    public string AbortUninstallLabel => Localizer.T("Cancel the uninstall if the previous command fails");
    public string CommandPreviewLabel => Localizer.T("Command line to run:");
    public string TabGeneralLine1 => Localizer.T("General");
    public string TabGeneralLine2 => Localizer.T("Version");
    public string TabLocationLine1 => Localizer.T("Architecture");
    public string TabLocationLine2 => Localizer.T("Location and scope");
    public string TabCLILine1 => Localizer.T("Command line");
    public string TabCLILine2 => Localizer.T("Arguments");
    public string TabCloseAppsLine1 => Localizer.T("Close apps");
    public string TabCloseAppsLine2 => Localizer.T("before installing");
    public string TabPrePostLine1 => Localizer.T("Pre-install");
    public string TabPrePostLine2 => Localizer.T("Post-install");
    public string TabGeneralName => Localizer.T("General — Version");
    public string TabLocationName => Localizer.T("Architecture — Location and scope");
    public string TabCLIName => Localizer.T("Command line — Arguments");
    public string TabCloseAppsName => Localizer.T("Close apps — before installing");
    public string TabPrePostName => Localizer.T("Pre-install — Post-install");
    public string KillProcessesDescriptionLabel => Localizer.T("Select the processes that must be closed before installing, updating or uninstalling this package.");
    public string KillProcessesPlaceholderLabel => Localizer.T("Type the process names, separated by commas (,)");
    public string ForceKillLabelText => Localizer.T("Force-close processes that refuse to close");
    public string AdminCheckBox_Content => Localizer.T("Run as administrator");
    public string InteractiveCheckBox_Content => Localizer.T("Interactive installation");
    public string SkipHashCheckBox_Content => Localizer.T("Skip hash check");
    public string UninstallPrevCheckBox_Content => Localizer.T("Uninstall previous versions when updating");
    public string UninstallBeforeUpdateCheckBox_Content => Localizer.T("Uninstall and reinstall when updating");
    public string SkipMinorCheckBox_Content => Localizer.T("Skip minor updates for this package");
    public string SkipMinorLevelPrefix_Content => Localizer.T("Ignore changes after the first");
    public string SkipMinorLevelSuffix_Content => Localizer.T("version numbers");
    public string SkipMajorCheckBox_Content => Localizer.T("Skip major updates for this package");
    public string AutoUpdateCheckBox_Content => Localizer.T("Update this package automatically");
    public string IgnoreUpdatesCheckBox_Content => Localizer.T("Ignore future updates for this package");
    public string CliDisabledLabel => Localizer.T("For safety, custom arguments are disabled. Enable them in the WinProvision security settings.");
    public string PrePostDisabledLabel => Localizer.T("For safety, commands before and after operations are disabled. Enable them in the WinProvision security settings.");
    public string PrePostExplainerLabel => Localizer.T("You can set commands to run before or after installing, updating or uninstalling this package. They run in the command prompt.");
    public string GoToSecurityLabel => Localizer.T("Go to security settings");
    public string TypedVersionPlaceholder => Latest;

    public bool CanRunAsAdmin => _caps.Admin;
    public bool CanRunInteractively => _caps.Interactive;
    public bool CanUninstallPrev => _caps.UninstallPrevious;
    public bool CanUninstallBeforeUpdate => true;
    public bool HasCustomLocations => _caps.Location;
    public bool LocationEnabled => _caps.Location;
    public bool VersionIsTyped => false;
    public string TypedVersion => "";

    [ObservableProperty] private IImage? _packageIcon;
    [ObservableProperty] private bool _followGlobal;
    [ObservableProperty] private bool _isCustomMode;

    public ObservableCollection<string> ProfileOptions { get; } = [Localizer.T("Install"), Localizer.T("Update"), Localizer.T("Uninstall")];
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
        var version = SelectedVersion is null || SelectedVersion == Latest || SelectedVersion == PreReleaseLabel ? null : SelectedVersion;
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
            Architecture = SelectedArch is null || SelectedArch == Default ? null : SelectedArch,
            Scope = SelectedScope == UserScope ? PackageScope.User : SelectedScope == MachineScope ? PackageScope.Machine : PackageScope.Default,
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
            null or { Enabled: false } => Localizer.T("Turn on automatic update installation in the settings for this to take effect."),
            { OnlyMarked: false } => Localizer.T("All packages are already updated automatically; this only matters if the option to update only checked packages is on."),
            _ => Localizer.T("This package will be updated in the next automatic update."),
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

    private static IImage? LoadIcon(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                return new Bitmap(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
        }

        // Sem ícone próprio: caixa genérica (SVG de traços), na cor do texto do tema atual.
        var dark = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        return StrokeSvgImage.Load("avares://WinProvision.Gui/Assets/Acessorios/caixa-generica.svg",
            new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.Parse(dark ? "#E8E8E8" : "#1E1E1E")));
    }
}

/// <summary>Uma entrada da lista "fechar apps antes de instalar".</summary>
public sealed class KillProcessEntry(string name, Action<KillProcessEntry> remove)
{
    public string Name { get; } = name;

    public IRelayCommand RemoveCommand => new RelayCommand(() => remove(this));
}
