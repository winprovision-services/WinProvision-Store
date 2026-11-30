using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Store.Services;
using WinProvision.Copy;
using WinProvision.Copy.Composition;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class PackageManagersViewModel : ObservableObject
{
    private readonly PackageManagerSettingsAdapterRegistry _registry;
    private readonly IPresentationService? _presentation;
    private readonly ApplicationPreferencesService? _preferences;
    private readonly OfficeViewModel? _office;
    private readonly ICopyProvider _copy;
    private readonly Describe _describe;
    private bool _updatingOfficeModule;
    private bool _officeModuleFeedbackFailed;
    private readonly Dictionary<string, PackageManagerSettingsDescriptor> _descriptors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PackageManagerProbeState> _probes = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? _lastManagersCheckedAt;

    public ObservableCollection<PackageManagerRowViewModel> ManagerRows { get; } = [];
    public ObservableCollection<PackageManagerRowViewModel> VisibleManagerRows { get; } = [];
    public ObservableCollection<PackageManagerSettingsFieldViewModel> SelectedInstallFields { get; } = [];
    public ObservableCollection<PackageManagerSettingsFieldViewModel> SelectedInstallToggleFields { get; } = [];
    public ObservableCollection<PackageManagerSettingsFieldViewModel> SelectedInstallControlFields { get; } = [];
    public ObservableCollection<PackageManagerSettingsFieldViewModel> SelectedAdvancedFields { get; } = [];
    public ObservableCollection<PackageManagerSettingsFieldViewModel> SelectedStatusFields { get; } = [];
    public ObservableCollection<PackageManagerSettingsSourceViewModel> SelectedSourceRows { get; } = [];
    public ObservableCollection<PackageManagerSettingsActionViewModel> SelectedActions { get; } = [];
    public ObservableCollection<PackageManagerSettingsActionViewModel> SelectedStatusActions { get; } = [];
    public ObservableCollection<PackageManagerSettingsActionViewModel> SelectedSourceActions { get; } = [];
    public ObservableCollection<string> SelectedNotes { get; } = [];
    public event EventHandler<string>? ManagerDetailsRequested;
    public event EventHandler? OfficeSettingsRequested;
    public string PageTitle => Copy("managers.title");
    public string ModulesTitle => Copy("managers.section.modules");
    public string OfficeDescription => Copy("managers.office.description");
    public string OfficeEnableAutomationName => Copy("managers.office.enable");
    public string OfficeSettingsAutomationName => Copy("managers.office.settings");
    public string BackAutomationName => Copy("managers.back");
    public string ExecutableAutomationName => Copy("managers.executable");
    public string CopyExecutableAutomationName => Copy("managers.copyExecutable");
    public string ApplyDescription => Copy("managers.applyDescription");
    public string SourceNameHeader => Copy("managers.sourceName");
    public string SourceAddressHeader => Copy("managers.sourceAddress");
    public string RelatedTitle => Copy("managers.related");
    public string RemoveSourceToolTip => Copy("managers.remove");
    public string PreviewTitle => Copy("managers.preview");
    public string IntegrationTitle => Copy("managers.integration");
    public string ConnectionTitle => Copy("managers.connection");
    public string NotConfiguredText => Copy("managers.notConfigured");
    public string FeaturesTitle => Copy("managers.features");
    public string PackageSourcesTitle => Copy("managers.packageSources");
    public string NoConnectionText => Copy("managers.noConnection");
    public string NoSourcesText => Copy("managers.noSources");
    public string OperationsTitle => Copy("managers.operations");
    public string NoOperationsText => Copy("managers.noOperations");
    public string TechnicalDetailsTitle => Copy("managers.technicalDetails");
    public string EmptyTitle => _describe.EmptyState("managers").Title;
    public string EmptySubtitle => _describe.EmptyState("managers").Subtitle ?? string.Empty;
    public bool HasEmptySubtitle => !string.IsNullOrWhiteSpace(EmptySubtitle);
    public string SelectedPageTitle => SelectedManager?.DisplayName ?? Copy("managers.title");
    public string SelectedEnableLabel => Copy("managers.enable", CopyArgument.Text("name", SelectedManager?.DisplayName ?? Copy("managers.title")));
    public string SelectedEnabledLabel => SelectedManager?.IsEnabled == true ? Copy("managers.enabled") : Copy("managers.disabled");
    public string EnabledStateText => Copy("managers.enabled");
    public string DisabledStateText => Copy("managers.disabled");
    public string SelectedStatusSectionTitle => Copy("managers.status");
    public string SelectedInstallSectionTitle => Copy("managers.installOptions");
    public string SelectedSourceSectionTitle => Copy("managers.sources");
    public string ApplyText => Copy("managers.apply");
    public string ResetText => Copy("managers.reset");
    public string AddSourceText => Copy("managers.addSource");
    public string DefaultPathText => Copy("managers.defaultPath");
    public string SelectPathText => Copy("managers.selectPath");
    public string RefreshSourcesAutomationName => Copy("managers.refreshSources");
    public string VerifyAllText => Copy("managers.checkAll");
    public bool AreManagerChecksComplete => _probes.Count == _registry.Adapters.Count;
    public bool SupportsSources => SelectedSettingsDescriptor?.Sources.Supported == true;
    public bool CanAddSource => SelectedSettingsDescriptor?.Sources.CanAdd == true;
    public bool CanRemoveSource => SelectedSettingsDescriptor?.Sources.CanRemove == true;
    public bool CanRefreshSources => SelectedSettingsDescriptor?.Sources.CanRefresh == true;
    public bool CanResetSources => SelectedSettingsDescriptor?.Sources.CanReset == true;
    public bool SupportsActions => SelectedSettingsDescriptor?.Actions.Supported == true;
    public bool HasSelectedStatusFields => SelectedStatusFields.Count > 0;
    public bool HasSelectedStatusActions => SelectedStatusActions.Count > 0;
    [ObservableProperty] public partial bool HasPendingSettingsChanges { get; private set; }
    public bool CanResetSelectedSettings => SelectedManager?.IsEnabled == true
        && SelectedInstallFields.Concat(SelectedAdvancedFields).Concat(SelectedStatusFields).Any(setting => !setting.IsDefault);

    [ObservableProperty] public partial PackageManagerRowViewModel? SelectedManager { get; private set; }
    [ObservableProperty] public partial PackageManagerSettingsDescriptor? SelectedSettingsDescriptor { get; private set; }
    [ObservableProperty] public partial string SelectedManagerStatus { get; private set; } = string.Empty;
    [ObservableProperty] public partial string SelectedManagerVersionLabel { get; private set; } = string.Empty;
    [ObservableProperty] public partial string SelectedManagerExecutable { get; private set; } = string.Empty;
    [ObservableProperty] public partial string SelectedManagerCheckedAt { get; private set; } = string.Empty;
    [ObservableProperty] public partial bool HasAdvancedFields { get; private set; }
    [ObservableProperty] public partial string NewSelectedSourceName { get; set; } = string.Empty;
    [ObservableProperty] public partial string NewSelectedSourceUrl { get; set; } = string.Empty;
    [ObservableProperty] public partial PackageManagerSettingsSourceViewModel? SelectedSourceRow { get; set; }
    [ObservableProperty] public partial string SelectedSourcesStatus { get; private set; } = string.Empty;
    [ObservableProperty] public partial bool HasSelectedNotes { get; private set; }
    [ObservableProperty] public partial string SelectedLogsText { get; private set; } = string.Empty;
    [ObservableProperty] public partial bool IsCheckingAllManagers { get; private set; }
    [ObservableProperty] public partial string LastAllManagersChecked { get; private set; } = string.Empty;
    [ObservableProperty] public partial string ManagerSearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsOfficeModuleEnabled { get; set; }
    [ObservableProperty] public partial string OfficeModuleFeedbackText { get; private set; } = string.Empty;
    public bool HasOfficeModuleFeedback => !string.IsNullOrWhiteSpace(OfficeModuleFeedbackText);
    public bool IsOfficeModuleVisible => string.IsNullOrWhiteSpace(ManagerSearchText)
        || "Office".Contains(ManagerSearchText.Trim(), StringComparison.OrdinalIgnoreCase)
        || OfficeDescription.Contains(ManagerSearchText.Trim(), StringComparison.OrdinalIgnoreCase);

    public IAsyncRelayCommand CheckAllManagersCommand { get; }
    public IAsyncRelayCommand CheckSelectedManagerCommand { get; }
    public IAsyncRelayCommand ApplySelectedSettingsCommand { get; }
    public IAsyncRelayCommand ResetSelectedSettingsCommand { get; }
    public IAsyncRelayCommand AddSelectedSourceCommand { get; }
    public IAsyncRelayCommand RefreshSelectedSourcesCommand { get; }
    public IAsyncRelayCommand ExecuteSelectedActionCommand { get; }

    public PackageManagersViewModel(PackageManagerSettingsAdapterRegistry registry, IPresentationService? presentation = null,
        ApplicationPreferencesService? preferences = null, OfficeViewModel? office = null, ICopyProvider? copy = null,
        Describe? describe = null)
    {
        _registry = registry;
        _presentation = presentation;
        _preferences = preferences;
        _office = office;
        _copy = copy ?? new CopyProvider();
        _describe = describe ?? new Describe(_copy);
        _copy.Changed += CopyChanged;
        IsOfficeModuleEnabled = preferences?.OfficeModuleEnabled ?? true;
        foreach (IPackageManagerSettingsAdapter adapter in registry.Adapters)
        {
            PackageManagerDescriptor definition = adapter.Definition;
            ManagerRows.Add(new PackageManagerRowViewModel(definition, PackageManagerCatalog.Default, _copy,
                adapter.Enabled, SetManagerEnabledAsync,
                id => ManagerDetailsRequested?.Invoke(this, id)));
        }
        PackageManagerCatalog catalog = PackageManagerCatalog.Default;
        foreach (PackageManagerDescriptor definition in catalog.SettingsManagers
                     .Where(definition => registry.Adapters.All(adapter => !adapter.Definition.Id.Equals(definition.Id, StringComparison.OrdinalIgnoreCase))))
        {
            ManagerRows.Add(new PackageManagerRowViewModel(definition, catalog, _copy, enabled: false,
                static (_, _) => Task.CompletedTask, static _ => { }));
        }
        RefreshVisibleManagerRows();
        CheckAllManagersCommand = new AsyncRelayCommand(CheckAllManagersAsync);
        CheckSelectedManagerCommand = new AsyncRelayCommand(CheckSelectedManagerAsync);
        ApplySelectedSettingsCommand = new AsyncRelayCommand(ApplySelectedSettingsAsync,
            () => HasPendingSettingsChanges && SelectedManager?.IsEnabled == true);
        ResetSelectedSettingsCommand = new AsyncRelayCommand(ResetSelectedSettingsAsync,
            () => CanResetSelectedSettings);
        AddSelectedSourceCommand = new AsyncRelayCommand(AddSelectedSourceAsync);
        RefreshSelectedSourcesCommand = new AsyncRelayCommand(RefreshSelectedSourcesAsync);
        ExecuteSelectedActionCommand = new AsyncRelayCommand<string?>(ExecuteSelectedActionAsync);
    }

    private void CopyChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(string.Empty);
        foreach (PackageManagerRowViewModel row in ManagerRows) row.RefreshCopy();
        if (_lastManagersCheckedAt is { } checkedAt)
            LastAllManagersChecked = Copy("managers.checkedAt", CopyArgument.Date("date", checkedAt));
        if (!string.IsNullOrWhiteSpace(OfficeModuleFeedbackText))
            OfficeModuleFeedbackText = _officeModuleFeedbackFailed
                ? _copy.Get(OperationCopy.Failure(WingetFailureReason.Unknown)) : Copy("managers.office.busy");
        if (SelectedSettingsDescriptor is { } descriptor)
        {
            SelectedManagerStatus = SelectedManager?.IsEnabled == true
                ? Copy($"managers.status.{SelectedManager.StatusKey}") : Copy("managers.disabled");
            SelectedManagerVersionLabel = string.IsNullOrWhiteSpace(descriptor.Status.Version) ? string.Empty
                : Copy("managers.field.version", CopyArgument.Text("version", descriptor.Status.Version));
            SelectedManagerCheckedAt = descriptor.Status.CheckedAt is { } date
                ? Copy("managers.field.checkedAt", CopyArgument.Date("date", date)) : string.Empty;
            SelectedSourcesStatus = descriptor.Sources.Supported
                ? FormatSourceCount(descriptor.Sources.Items.Count) : Copy("managers.source.unsupported");
            SelectedNotes.Clear();
            for (int index = 0; index < descriptor.Notes.Count; index++)
                SelectedNotes.Add(Copy($"managers.note.{descriptor.Id}.{index}"));
        }
        foreach (PackageManagerSettingsFieldViewModel field in SelectedInstallFields.Concat(SelectedAdvancedFields).Concat(SelectedStatusFields)) field.RefreshCopy();
        foreach (PackageManagerSettingsActionViewModel action in SelectedActions.Concat(SelectedStatusActions).Concat(SelectedSourceActions)) action.RefreshCopy();
        foreach (PackageManagerSettingsSourceViewModel source in SelectedSourceRows) source.RefreshCopy();
    }

    partial void OnManagerSearchTextChanged(string value)
    {
        RefreshVisibleManagerRows();
        OnPropertyChanged(nameof(IsOfficeModuleVisible));
    }

    partial void OnIsOfficeModuleEnabledChanged(bool value)
    {
        if (_updatingOfficeModule || _preferences is null) return;
        OfficeModuleFeedbackText = string.Empty;
        _officeModuleFeedbackFailed = false;
        OnPropertyChanged(nameof(HasOfficeModuleFeedback));
        if (!value && _office?.HasActiveOfficeOperation == true)
        {
            _updatingOfficeModule = true;
            IsOfficeModuleEnabled = true;
            _updatingOfficeModule = false;
            OfficeModuleFeedbackText = Copy("managers.office.busy");
            _officeModuleFeedbackFailed = false;
            OnPropertyChanged(nameof(HasOfficeModuleFeedback));
            return;
        }
        try { _preferences.SetOfficeModuleEnabled(value); }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "PackageManagersViewModel.SetOfficeModuleEnabled");
            _updatingOfficeModule = true;
            IsOfficeModuleEnabled = !value;
            _updatingOfficeModule = false;
            OfficeModuleFeedbackText = _copy.Get(OperationCopy.Failure(WingetFailureReason.Unknown));
            _officeModuleFeedbackFailed = true;
            OnPropertyChanged(nameof(HasOfficeModuleFeedback));
        }
    }

    public void OpenOfficeSettings() => OfficeSettingsRequested?.Invoke(this, EventArgs.Empty);

    private void RefreshVisibleManagerRows()
    {
        string query = ManagerSearchText.Trim();
        IEnumerable<PackageManagerRowViewModel> filtered = string.IsNullOrEmpty(query)
            ? ManagerRows
            : ManagerRows.Where(row =>
                row.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || row.Description.Contains(query, StringComparison.OrdinalIgnoreCase));
        VisibleManagerRows.Clear();
        foreach (PackageManagerRowViewModel row in filtered)
            VisibleManagerRows.Add(row);
        OnPropertyChanged(nameof(HasNoVisibleManagers));
    }

    public bool HasNoVisibleManagers => VisibleManagerRows.Count == 0;

    public async Task CheckAllManagersAsync(CancellationToken cancellationToken = default)
    {
        IsCheckingAllManagers = true;
        try
        {
            foreach (IPackageManagerSettingsAdapter adapter in _registry.Adapters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PackageManagerRowViewModel? row = ManagerRows.FirstOrDefault(item => item.Id.Equals(adapter.Definition.Id, StringComparison.OrdinalIgnoreCase));
                try
                {
                    if (!adapter.Enabled)
                    {
                        await ReloadDescriptorAsync(adapter, cancellationToken);
                        continue;
                    }
                    row?.SetBusy(true);
                    row?.SetProgress(Copy("managers.progress.checking", CopyArgument.Text("name", row.DisplayName)));
                    var progress = row is null ? null : new Progress<string>(_ => row.SetProgress(Copy("managers.progress.checking", CopyArgument.Text("name", row.DisplayName))));
                    await adapter.CheckAsync(progress, cancellationToken);
                    await ReloadDescriptorAsync(adapter, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    CoreLog.Warning(exception, "PackageManagersViewModel.CheckAllManagers");
                    row?.SetFeedback(_copy.Get(OperationCopy.Failure(WingetFailureReason.Unknown)));
                }
                finally { row?.SetBusy(false); }
            }
            _lastManagersCheckedAt = DateTimeOffset.Now;
            LastAllManagersChecked = Copy("managers.checkedAt", CopyArgument.Date("date", _lastManagersCheckedAt.Value));
        }
        finally { IsCheckingAllManagers = false; OnPropertyChanged(nameof(AreManagerChecksComplete)); }
    }

    public async Task OpenManagerDetails(string id)
    {
        if (!_registry.TryGet(id, out IPackageManagerSettingsAdapter? adapter))
        {
            SelectedManager = ManagerRows.FirstOrDefault(row => row.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            SelectedSettingsDescriptor = null;
            return;
        }
        if (adapter.Definition.ParentId is { Length: > 0 } parentId && _registry.TryGet(parentId, out IPackageManagerSettingsAdapter? parent))
            adapter = parent;
        SelectedManager = ManagerRows.FirstOrDefault(row => row.Id.Equals(adapter.Definition.Id, StringComparison.OrdinalIgnoreCase));
        if (SelectedManager is null) return;
        await ReloadDescriptorAsync(adapter);
        await RefreshSelectedSourcesAsync();
    }

    public void UpdateField(string managerId, string fieldId, string value) => _registry.Get(managerId).SetField(fieldId, value);

    public async Task<string?> SelectPathAsync(string managerId, string fieldId, string pathKind, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_presentation is null) return null;
        string? path = pathKind switch
        {
            "folder" => await _presentation.PickFolderAsync(),
            "file" => await _presentation.PickExecutableAsync(),
            _ => throw new InvalidOperationException($"Tipo de caminho não reconhecido: '{pathKind}'.")
        };
        cancellationToken.ThrowIfCancellationRequested();
        return path;
    }

    public void NotifySettingsChanged()
    {
        HasPendingSettingsChanges = SelectedInstallFields.Concat(SelectedAdvancedFields).Concat(SelectedStatusFields)
            .Any(field => field.IsChanged);
        OnPropertyChanged(nameof(CanResetSelectedSettings));
        ApplySelectedSettingsCommand?.NotifyCanExecuteChanged();
        ResetSelectedSettingsCommand?.NotifyCanExecuteChanged();
    }

    private async Task SetManagerEnabledAsync(PackageManagerRowViewModel row, bool enabled)
    {
        IPackageManagerSettingsAdapter adapter = _registry.Get(row.Id);
        var progress = new Progress<string>(_ => row.SetProgress(Copy(enabled ? "managers.progress.enabling" : "managers.progress.disabling")));
        try
        {
            await adapter.SetEnabledAsync(enabled, progress);
            await ReloadDescriptorAsync(adapter);
        }
        finally
        {
            RefreshParentStates();
        }
        if (_descriptors.TryGetValue(row.Id, out PackageManagerSettingsDescriptor? current))
            _descriptors[row.Id] = current with { Enabled = enabled };
        if (SelectedManager?.Id.Equals(row.Id, StringComparison.OrdinalIgnoreCase) == true && SelectedSettingsDescriptor is not null)
        {
            SelectedSettingsDescriptor = SelectedSettingsDescriptor with { Enabled = enabled };
            OnPropertyChanged(nameof(SelectedEnabledLabel));
            SelectedManagerStatus = enabled ? Copy($"managers.status.{SelectedManager.StatusKey}") : Copy("managers.disabled");
            NotifySettingsChanged();
        }
    }

    private async Task ReloadDescriptorAsync(IPackageManagerSettingsAdapter adapter, CancellationToken cancellationToken = default)
    {
        PackageManagerSettingsDescriptor descriptor = await adapter.GetDescriptorAsync(cancellationToken);
        _descriptors[adapter.Definition.Id] = descriptor;
        _probes[adapter.Definition.Id] = new PackageManagerProbeState(false, true,
            descriptor.Status.State is "ready" or "available", descriptor.Status.State is "ready" or "available",
            descriptor.Status.State is "error", descriptor.Status.Version);
        PackageManagerRowViewModel? row = ManagerRows.FirstOrDefault(item => item.Id.Equals(adapter.Definition.Id, StringComparison.OrdinalIgnoreCase));
        row?.SetProbe(_probes[adapter.Definition.Id]);
        RefreshParentStates();
        if (SelectedManager?.Id.Equals(adapter.Definition.Id, StringComparison.OrdinalIgnoreCase) != true) return;

        SelectedSettingsDescriptor = descriptor;
        NotifyCapabilities();
        SelectedManagerStatus = descriptor.Enabled ? Copy($"managers.status.{SelectedManager.StatusKey}") : Copy("managers.disabled");
        SelectedManagerVersionLabel = string.IsNullOrWhiteSpace(descriptor.Status.Version) ? string.Empty : Copy("managers.field.version", CopyArgument.Text("version", descriptor.Status.Version));
        SelectedManagerExecutable = descriptor.Status.Executable ?? string.Empty;
        SelectedManagerCheckedAt = descriptor.Status.CheckedAt is { } checkedAt ? Copy("managers.field.checkedAt", CopyArgument.Date("date", checkedAt)) : string.Empty;
        SelectedInstallFields.Clear(); SelectedInstallToggleFields.Clear(); SelectedInstallControlFields.Clear(); SelectedAdvancedFields.Clear(); SelectedStatusFields.Clear();
        foreach (PackageManagerSettingsField field in descriptor.Fields)
        {
            var item = new PackageManagerSettingsFieldViewModel(this, descriptor.Id, field);
            if (field.Section == "status") SelectedStatusFields.Add(item);
            else if (field.Section == "advanced") SelectedAdvancedFields.Add(item);
            else
            {
                SelectedInstallFields.Add(item);
                if (field.Type == "toggle") SelectedInstallToggleFields.Add(item);
                else SelectedInstallControlFields.Add(item);
            }
        }
        HasAdvancedFields = SelectedAdvancedFields.Count > 0;
        SelectedActions.Clear(); SelectedStatusActions.Clear(); SelectedSourceActions.Clear();
        foreach (PackageManagerSettingsAction action in descriptor.Actions.Items)
        {
            var item = new PackageManagerSettingsActionViewModel(action, this);
            if (string.Equals(action.Section, "status", StringComparison.OrdinalIgnoreCase)) SelectedStatusActions.Add(item);
            else if (string.Equals(action.Section, "sources", StringComparison.OrdinalIgnoreCase)) SelectedSourceActions.Add(item);
            else SelectedActions.Add(item);
        }
        OnPropertyChanged(nameof(HasSelectedStatusFields));
        OnPropertyChanged(nameof(HasSelectedStatusActions));
        SelectedNotes.Clear();
        for (int index = 0; index < descriptor.Notes.Count; index++)
            SelectedNotes.Add(Copy($"managers.note.{descriptor.Id}.{index}"));
        HasSelectedNotes = SelectedNotes.Count > 0;
        SelectedSourceRows.Clear(); foreach (PackageManagerSettingsSource source in descriptor.Sources.Items) SelectedSourceRows.Add(new(source, this));
        SelectedSourcesStatus = descriptor.Sources.Supported
            ? FormatSourceCount(descriptor.Sources.Items.Count)
            : Copy("managers.source.unsupported");
        NotifySettingsChanged();
        OnPropertyChanged(nameof(AreManagerChecksComplete)); OnPropertyChanged(nameof(SelectedPageTitle)); OnPropertyChanged(nameof(SelectedEnableLabel));
        OnPropertyChanged(nameof(SelectedEnabledLabel)); OnPropertyChanged(nameof(SelectedStatusSectionTitle)); OnPropertyChanged(nameof(SelectedInstallSectionTitle));
        OnPropertyChanged(nameof(SelectedSourceSectionTitle));
    }

    private async Task CheckSelectedManagerAsync(CancellationToken cancellationToken)
    {
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        PackageManagerRowViewModel? row = SelectedManager;
        try
        {
            row?.SetBusy(true);
            row?.SetProgress(Copy("managers.progress.preparing"));
            await adapter.CheckAsync(row is null ? null : new Progress<string>(_ => row.SetProgress(Copy("managers.progress.preparing"))), cancellationToken);
            await ReloadDescriptorAsync(adapter, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            row?.SetFeedback(_copy.Get(OperationCopy.Failure(WingetFailureReason.Unknown)));
            throw;
        }
        finally { row?.SetBusy(false); }
    }

    private async Task ApplySelectedSettingsAsync(CancellationToken cancellationToken)
    {
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        await adapter.ApplyAsync(cancellationToken);
        await ReloadDescriptorAsync(adapter, cancellationToken);
    }

    private async Task ResetSelectedSettingsAsync(CancellationToken cancellationToken)
    {
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        await adapter.ResetAsync(cancellationToken);
        await ReloadDescriptorAsync(adapter, cancellationToken);
    }

    private async Task RefreshSelectedSourcesAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedManager is null || SelectedSettingsDescriptor is null) return;
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        PackageManagerSettingsDescriptor descriptor = SelectedSettingsDescriptor;
        if (!descriptor.Sources.Supported) { SelectedSourcesStatus = Copy("managers.source.unsupported"); return; }
        IReadOnlyList<PackageManagerSettingsSource> sources = await adapter.ListSourcesAsync(cancellationToken);
        SelectedSettingsDescriptor = descriptor with { Sources = descriptor.Sources with { Items = sources } };
        SelectedSourceRows.Clear(); foreach (PackageManagerSettingsSource source in sources) SelectedSourceRows.Add(new(source, this));
        SelectedSourcesStatus = sources.Count == 0
            ? FormatSourceCount(0) : FormatSourceCount(sources.Count);
    }

    private async Task AddSelectedSourceAsync(CancellationToken cancellationToken)
    {
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        await adapter.AddSourceAsync(NewSelectedSourceName, NewSelectedSourceUrl, cancellationToken);
        NewSelectedSourceName = NewSelectedSourceUrl = string.Empty;
        await RefreshSelectedSourcesAsync(cancellationToken);
    }

    public async Task RemoveSourceAsync(string sourceId, CancellationToken cancellationToken = default)
    {
        if (SelectedManager is null || string.IsNullOrWhiteSpace(sourceId)) return;
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        if (!adapter.Definition.Id.Equals(SelectedManager.Id, StringComparison.OrdinalIgnoreCase)) return;
        if (SelectedSettingsDescriptor?.Sources.CanRemove != true) return;
        if (SelectedSourceRows.FirstOrDefault(source => source.Id.Equals(sourceId, StringComparison.OrdinalIgnoreCase)) is not { Removable: true } source) return;
        await adapter.RemoveSourceAsync(source.Id, cancellationToken);
        if (SelectedSourceRow?.Id.Equals(source.Id, StringComparison.OrdinalIgnoreCase) == true) SelectedSourceRow = null;
        await RefreshSelectedSourcesAsync(cancellationToken);
    }

    public async Task ResetSourcesAsync(CancellationToken cancellationToken = default)
    {
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        await adapter.ResetSourcesAsync(cancellationToken);
        await RefreshSelectedSourcesAsync(cancellationToken);
    }

    private async Task ExecuteSelectedActionAsync(string? actionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(actionId)) return;
        string? result = await GetSelectedAdapter().ExecuteActionAsync(actionId, cancellationToken);
        if (result is not null) SelectedLogsText = result;
        IPackageManagerSettingsAdapter adapter = GetSelectedAdapter();
        await ReloadDescriptorAsync(adapter, cancellationToken);
        if (SelectedSettingsDescriptor?.Sources.Supported == true) await RefreshSelectedSourcesAsync(cancellationToken);
    }

    public Task RunActionAsync(string actionId, CancellationToken cancellationToken = default) => ExecuteSelectedActionAsync(actionId, cancellationToken);
    private void NotifyCapabilities()
    {
        OnPropertyChanged(nameof(SupportsSources)); OnPropertyChanged(nameof(CanAddSource)); OnPropertyChanged(nameof(CanRemoveSource));
        OnPropertyChanged(nameof(CanRefreshSources)); OnPropertyChanged(nameof(CanResetSources)); OnPropertyChanged(nameof(SupportsActions));
    }
    private void RefreshParentStates()
    {
        foreach (PackageManagerRowViewModel child in ManagerRows.Where(item => item.Definition.ParentId is not null))
        {
            string parentId = child.Definition.ParentId!;
            child.SetParentState(_registry.TryGet(parentId, out IPackageManagerSettingsAdapter? parent) && parent.Enabled,
                _probes.GetValueOrDefault(parentId));
        }
    }
    private IPackageManagerSettingsAdapter GetSelectedAdapter() => SelectedManager is null
        ? throw new InvalidOperationException("Selecione um gerenciador de pacotes.") : _registry.Get(SelectedManager.Id);

    private string Copy(string key, params CopyArgument[] arguments) => _copy.Get(new(key), arguments);
    private string FormatSourceCount(int count) => count == 0 ? Copy("managers.source.none") : _copy.Plural(new("managers.source.count"), count);
    internal string GetTerm(string key) => Copy(key);
    internal string GetFieldText(string managerId, string id, string part) => Copy($"managers.field.{managerId}.{id}.{part}");
    internal string GetChoiceText(string id) => Copy($"managers.choice.{id}");
    internal string GetActionText(string id) => Copy($"managers.action.{id}");
    internal ICopyProvider CopyProvider => _copy;
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class PackageManagerSettingsSourceViewModel : ObservableObject
{
    private readonly PackageManagersViewModel _owner;
    public string Id { get; }
    public string Name { get; }
    public string? Url { get; }
    public bool Removable { get; }
    public string RemoveAutomationName => _owner.GetTerm("managers.removeSource") + " " + Name;
    public IAsyncRelayCommand RemoveCommand { get; }

    public PackageManagerSettingsSourceViewModel(PackageManagerSettingsSource source, PackageManagersViewModel owner)
    {
        _owner = owner; Id = source.Id; Name = source.Name; Url = source.Url; Removable = source.Removable;
        RemoveCommand = new AsyncRelayCommand(RemoveAsync, () => Removable && _owner.CanRemoveSource && _owner.SelectedManager?.IsEnabled == true);
    }

    internal void RefreshCopy() => OnPropertyChanged(nameof(RemoveAutomationName));

    private Task RemoveAsync(CancellationToken cancellationToken) => _owner.RemoveSourceAsync(Id, cancellationToken);
}
