using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Store.Services;
using WinProvision.Copy;
using Microsoft.Extensions.DependencyInjection;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class InstalledPackagesViewModel : ObservableObject
{
    private readonly IInstalledPackagesService _installedPackages;
    private readonly IPackageBackend _backend;
    private readonly IPresentationService _presentation;
    private readonly IClipboardService _clipboard;
    private readonly CollectionsViewModel _collections;
    private readonly IUpdatesIgnoreStore _ignoredUpdates;
    private readonly ApplicationPreferencesService _preferences;
    private readonly OperationPreferencesService _operationPreferences;
    private readonly ICopyProvider _copy;
    private string? _statusKey;
    private CopyArgument[] _statusArguments = [];
    private decimal? _statusPluralCount;

    public ObservableCollection<InstalledPackageRow> Packages { get; } = new();
    public ObservableCollection<InstalledPackageRow> VisiblePackages { get; } = new();
    public ObservableCollection<IgnoredUpdateEntry> IgnoredUpdates { get; } = new();

    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial string SearchMode { get; set; } = "Ambos";
    [ObservableProperty] public partial bool IsExactSearch { get; set; }
    [ObservableProperty] public partial bool FilterWinget { get; set; } = true;
    [ObservableProperty] public partial bool FilterStore { get; set; } = true;
    [ObservableProperty] public partial bool FilterChocolatey { get; set; } = true;
    [ObservableProperty] public partial bool FilterLocal { get; set; }
    [ObservableProperty] public partial bool OnlyRemovable { get; set; }
    [ObservableProperty] public partial bool HideSystemComponents { get; set; } = true;
    [ObservableProperty] public partial bool OnlySelected { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; private set; }
    [ObservableProperty] public partial bool IsInitialLoading { get; private set; }
    [ObservableProperty] public partial bool HasError { get; private set; }
    [ObservableProperty] public partial string ErrorMessage { get; private set; } = string.Empty;
    [ObservableProperty] public partial string Status { get; set; } = string.Empty;
    [ObservableProperty] public partial string ViewMode { get; private set; } = "list";
    [ObservableProperty] public partial bool IsFiltersVisible { get; private set; } = true;
    [ObservableProperty] public partial string SortColumn { get; private set; } = "Name";
    [ObservableProperty] public partial bool SortAscending { get; private set; } = true;

    private DateTime _lastChecked;
    private int _loadVersion;

    public InstalledPackagesViewModel(
        IInstalledPackagesService installedPackages,
        IPackageBackend backend,
        IPresentationService presentation,
        IClipboardService clipboard,
        CollectionsViewModel collections,
        IUpdatesIgnoreStore ignoredUpdates,
        ApplicationPreferencesService preferences,
        OperationPreferencesService? operationPreferences = null,
        ICopyProvider? copyProvider = null)
    {
        _installedPackages = installedPackages;
        _backend = backend;
        _presentation = presentation;
        _clipboard = clipboard;
        _collections = collections;
        _ignoredUpdates = ignoredUpdates;
        _preferences = preferences;
        _copy = copyProvider ?? App.CurrentApp.Services.GetRequiredService<ICopyProvider>();
        _copy.Changed += Copy_Changed;
        _preferences.WingetEnabledChanged += OnWingetEnabledChanged;
        _preferences.ChocolateyEnabledChanged += OnChocolateyEnabledChanged;
        _operationPreferences = operationPreferences ?? new OperationPreferencesService();
        SetStatus("installed.status.initial");

        RefreshCommand = new AsyncRelayCommand(
            (CancellationToken cancellationToken) => LoadAsync(cancellationToken));
        RemoveSelectedCommand = new AsyncRelayCommand(
            (CancellationToken cancellationToken) => RemoveSelectedAsync(cancellationToken: cancellationToken),
            () => CanRemove,
            AsyncRelayCommandOptions.None);
        DownloadSelectedCommand = new AsyncRelayCommand(
            (CancellationToken cancellationToken) => DownloadSelectedAsync(cancellationToken),
            () => !IsBusy && SelectedPackages.Any(),
            AsyncRelayCommandOptions.None);
        CancelBatchCommand = new RelayCommand(CancelBatch, () => IsBusy);
        ToggleSelectAllCommand = new RelayCommand(ToggleSelectAll);
        ExportCsvCommand = new AsyncRelayCommand(ExportCsvAsync, () => !IsBusy);
        RefreshIgnoredUpdates();
    }

    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand RemoveSelectedCommand { get; }
    public IAsyncRelayCommand DownloadSelectedCommand { get; }
    public IRelayCommand CancelBatchCommand { get; }
    public IRelayCommand ToggleSelectAllCommand { get; }
    public IAsyncRelayCommand ExportCsvCommand { get; }

    public int TotalCount => Packages.Count;
    public int VisibleCount => Packages.Count(package => package.IsSearchMatch);
    public int SelectedCount => Packages.Count(package => package.IsSearchMatch && package.IsSelected);
    public bool HasPackages => VisibleCount > 0;
    public bool IsEmpty => !IsInitialLoading && !HasError && !HasPackages;
    public bool CanRemove => !IsBusy && SelectedPackages.Any(package => package.CanRemove);
    public bool CanAddToCollection => !IsBusy && SelectedPackages.Any(package => package.CanAddToCollection);
    public bool? MasterSelection
    {
        get
        {
            var selectable = Packages.Where(package => package.IsSearchMatch && package.CanSelect).ToArray();
            if (selectable.Length == 0)
                return false;
            int selected = selectable.Count(package => package.IsSelected);
            return selected == 0 ? false : selected == selectable.Length ? true : null;
        }
    }

    public string Subtitle
    {
        get
        {
            string counts = string.Join(" · ",
                _copy.Plural(new("installed.subtitle.total"), TotalCount),
                _copy.Plural(new("installed.subtitle.visible"), VisibleCount),
                _copy.Plural(new("installed.subtitle.selected"), SelectedCount));
            return _lastChecked == default ? counts : $"{counts} · {_copy.Get(new("installed.subtitle.checkedAt"), CopyArgument.Date("date", new DateTimeOffset(_lastChecked)))}";
        }
    }

    private void SetStatus(string key, params CopyArgument[] arguments)
    {
        _statusKey = key;
        _statusArguments = arguments;
        _statusPluralCount = null;
        Status = _copy.Get(new(key), arguments);
    }

    private void SetPluralStatus(string key, decimal count, params CopyArgument[] arguments)
    {
        _statusKey = key;
        _statusArguments = arguments;
        _statusPluralCount = count;
        Status = _copy.Plural(new(key), count, arguments);
    }

    private void Copy_Changed(object? sender, EventArgs e)
    {
        if (_statusKey is { } key)
            Status = _statusPluralCount is { } count
                ? _copy.Plural(new(key), count, _statusArguments)
                : _copy.Get(new(key), _statusArguments);
        OnPropertyChanged(nameof(Subtitle));
        foreach (InstalledPackageRow package in Packages)
            package.RefreshLocalizedProperties();
    }

    private CopyArgument Package(string name) => CopyArgument.Text("package", name);
    private CopyArgument Count(int count) => CopyArgument.Number("count", count);
    internal string Text(string key) => _copy.Get(new(key));
    public ICopyProvider CopyProvider => _copy;

    private IEnumerable<InstalledPackageRow> SelectedPackages =>
        Packages.Where(package => package.IsSearchMatch && package.IsSelected);

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        int version = Interlocked.Increment(ref _loadVersion);
        IsInitialLoading = Packages.Count == 0;
        IsBusy = true;
        HasError = false;
        ErrorMessage = string.Empty;
        SetStatus("installed.status.loading");
        try
        {
            var packages = await _installedPackages.ListAsync(cancellationToken);
            if (version != _loadVersion)
                return;

            var selectedKeys = Packages.Where(package => package.IsSelected)
                .Select(package => package.SelectionKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            Packages.Clear();
            foreach (var package in packages)
            {
                var row = new InstalledPackageRow(package, this);
                row.IsSelected = selectedKeys.Contains(row.SelectionKey);
                Packages.Add(row);
            }

            _lastChecked = DateTime.Now;
            ApplyFilters();
            SetPluralStatus("installed.count", VisibleCount);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("operation.canceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "InstalledPackagesViewModel.LoadAsync");
            HasError = true;
            ErrorMessage = _copy.Get(new("error.catalog"));
            SetStatus("error.catalog");
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsBusy = false;
                IsInitialLoading = false;
            }
        }
    }

    public void ApplyFilters()
    {
        string query = SearchText.Trim();
        foreach (var package in Packages)
        {
            bool sourceMatch = package.SourceCategory switch
            {
                "WinGet" => FilterWinget,
                "Microsoft Store" => FilterStore && _preferences.WingetEnabled,
                "Chocolatey" => FilterChocolatey && _preferences.ChocolateyEnabled,
                _ => FilterLocal
            };
            bool nameMatch = IsExactSearch
                ? string.Equals(package.Name, query, StringComparison.OrdinalIgnoreCase)
                : package.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
            bool idMatch = IsExactSearch
                ? string.Equals(package.Id, query, StringComparison.OrdinalIgnoreCase)
                : package.Id.Contains(query, StringComparison.OrdinalIgnoreCase);
            bool queryMatch = query.Length == 0 || SearchMode switch
            {
                "Nome" => nameMatch,
                "ID" => idMatch,
                _ => nameMatch || idMatch
            };

            package.IsSearchMatch = sourceMatch
                && queryMatch
                && (!OnlyRemovable || package.CanRemove)
                && (!HideSystemComponents || !package.IsSystemComponent)
                && (!OnlySelected || package.IsSelected);
        }

        SyncVisiblePackages();
        UpdateCounts();
    }

    private void OnWingetEnabledChanged(bool enabled)
    {
        if (enabled) _ = RefreshCommand.ExecuteAsync(null);
        else ApplyFilters();
    }

    private void OnChocolateyEnabledChanged(bool enabled)
    {
        if (enabled) _ = RefreshCommand.ExecuteAsync(null);
        else ApplyFilters();
    }

    public void SetSort(string column, bool? ascending = null)
    {
        SortAscending = ascending ?? (string.Equals(SortColumn, column, StringComparison.OrdinalIgnoreCase)
            ? !SortAscending
            : true);
        SortColumn = column;
        var ordered = column switch
        {
            "Id" => SortAscending
                ? Packages.OrderBy(package => package.Id, StringComparer.OrdinalIgnoreCase).ToArray()
                : Packages.OrderByDescending(package => package.Id, StringComparer.OrdinalIgnoreCase).ToArray(),
            "Version" => SortAscending
                ? Packages.OrderBy(package => package.Version, StringComparer.OrdinalIgnoreCase).ToArray()
                : Packages.OrderByDescending(package => package.Version, StringComparer.OrdinalIgnoreCase).ToArray(),
            "Source" => SortAscending
                ? Packages.OrderBy(package => package.SourceLabel, StringComparer.OrdinalIgnoreCase).ToArray()
                : Packages.OrderByDescending(package => package.SourceLabel, StringComparer.OrdinalIgnoreCase).ToArray(),
            _ => SortAscending
                ? Packages.OrderBy(package => package.Name, StringComparer.OrdinalIgnoreCase).ToArray()
                : Packages.OrderByDescending(package => package.Name, StringComparer.OrdinalIgnoreCase).ToArray()
        };

        for (int index = 0; index < ordered.Length; index++)
        {
            int currentIndex = Packages.IndexOf(ordered[index]);
            if (currentIndex != index)
                Packages.Move(currentIndex, index);
        }
        SyncVisiblePackages();
    }

    private void SyncVisiblePackages()
    {
        var visible = Packages.Where(package => package.IsSearchMatch).ToArray();
        var visibleSet = visible.ToHashSet();
        for (int index = VisiblePackages.Count - 1; index >= 0; index--)
        {
            if (!visibleSet.Contains(VisiblePackages[index]))
                VisiblePackages.RemoveAt(index);
        }

        for (int index = 0; index < visible.Length; index++)
        {
            if (index == VisiblePackages.Count)
                VisiblePackages.Add(visible[index]);
            else if (!ReferenceEquals(VisiblePackages[index], visible[index]))
            {
                int currentIndex = VisiblePackages.IndexOf(visible[index]);
                if (currentIndex >= 0)
                    VisiblePackages.Move(currentIndex, index);
                else
                    VisiblePackages.Insert(index, visible[index]);
            }
        }
    }

    public void SetViewMode(string mode) => ViewMode = mode == "icons" ? "details" : mode;

    public void SetFiltersVisible(bool visible) => IsFiltersVisible = visible;

    public void SetAllSelected(bool selected)
    {
        foreach (var package in Packages.Where(package => package.IsSearchMatch && package.CanSelect))
            package.IsSelected = selected;
        UpdateCounts();
    }

    public async Task RemoveSelectedAsync(
        bool interactive = false,
        CancellationToken cancellationToken = default,
        bool requiresElevation = false,
        bool alreadyConfirmed = false)
    {
        var selected = SelectedPackages.Where(package => package.CanRemove).ToArray();
        if (selected.Length == 0)
        {
            SetStatus("installed.status.selectRemovable");
            return;
        }

        if (!alreadyConfirmed && !await _presentation.ConfirmAsync(
                _copy.Get(new("installed.confirm.uninstallSelected.title")),
                _copy.Get(new(selected.Any(package => package.IsOffice) ? "installed.confirm.uninstallSelected.office" : "installed.confirm.uninstallSelected.message"), Count(selected.Length)),
                _copy.Get(new("installed.confirm.uninstall"))))
            return;

        IsBusy = true;
        using var operationBatch = _backend.BeginBatch();
        int removed = 0;
        var failures = new List<string>();
        var incompatibleScopes = new List<string>();
        try
        {
            var office = selected.Where(package => package.IsOffice).ToArray();
            if (office.Length > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SetStatus("installed.status.removingOffice");
                var result = await _backend.UninstallAsync(office[0].ToAppEntry(), interactive, requiresElevation);
                if (result.Success) removed += office.Length;
                else failures.Add("Microsoft Office");
            }
            selected = selected.Where(package => !package.IsOffice).ToArray();
            using var batchGate = new SemaphoreSlim(_operationPreferences.Load().ParallelOperations);
            await Task.WhenAll(selected.Select(async (package, index) =>
            {
                await batchGate.WaitAsync(cancellationToken);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    SetStatus("installed.status.removing", Count(index + 1), Count(selected.Length), Package(package.Name));
                    var result = await _backend.UninstallAsync(package.ToAppEntry(), interactive, requiresElevation);
                    lock (failures)
                    {
                        if (result.Success)
                            removed++;
                        else if (result.FailureReason == WingetFailureReason.IncompatibleScope)
                            incompatibleScopes.Add(package.Name);
                        else
                            failures.Add(package.Name);
                    }
                }
                finally { batchGate.Release(); }
            }));

            await LoadAsync(cancellationToken);
            if (failures.Count == 0 && incompatibleScopes.Count == 0)
                SetPluralStatus("installed.status.removed", removed);
            else
                SetStatus("installed.status.removalPartial", Count(removed), Count(failures.Count + incompatibleScopes.Count));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("installed.status.removalCanceled", Count(removed));
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "InstalledPackagesViewModel.RemoveSelectedAsync");
            SetStatus("operation.failed");
        }
        finally
        {
            IsBusy = false;
            UpdateCounts();
        }
    }

    public async Task RemoveSingleAsync(
        InstalledPackageRow package,
        bool interactive = false,
        bool requiresElevation = false,
        bool alreadyConfirmed = false)
    {
        if (!package.CanRemove)
        {
            SetStatus("installed.status.uninstallUnavailable", Package(package.Name));
            return;
        }
        if (!alreadyConfirmed && !await _presentation.ConfirmAsync(
                _copy.Get(new("installed.confirm.uninstallOne.title")),
                _copy.Get(new(package.IsOffice ? "installed.confirm.uninstallOne.office" : "installed.confirm.uninstallOne.message"), Package(package.Name)),
                _copy.Get(new("installed.confirm.uninstall"))))
            return;

        IsBusy = true;
        try
        {
            var result = await _backend.UninstallAsync(package.ToAppEntry(), interactive, requiresElevation);
            if (result.Success)
            {
                await LoadAsync();
                SetStatus("installed.status.uninstalled", Package(package.Name));
            }
            else
            {
                SetStatus(OperationCopy.Failure(result.FailureReason).Value, Package(package.Name));
            }
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "InstalledPackagesViewModel.RemoveSingle");
            SetStatus("operation.failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ShowDetailsAsync(InstalledPackageRow package)
    {
        try
        {
            await _presentation.ShowDetailsAsync(package.ToAppEntry());
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "InstalledPackagesViewModel.ShowDetails");
            SetStatus("installed.status.detailsFailed", Package(package.Name));
        }
    }

    public void AddToCollection(InstalledPackageRow package)
    {
        if (!package.CanAddToCollection)
        {
            SetStatus("installed.status.collectionUnavailable");
            return;
        }

        _collections.Add(package.ToAppEntry());
        SetStatus("installed.status.addedCollection", Package(package.Name));
    }

    public void AddSelectedToCollection()
    {
        var selected = SelectedPackages.Where(package => package.CanAddToCollection).ToArray();
        if (selected.Length == 0)
        {
            SetStatus("installed.status.selectCollectionPackages");
            return;
        }
        foreach (var package in selected)
            _collections.Add(package.ToAppEntry());
        SetPluralStatus("installed.status.addedSelected", selected.Length);
    }

    public void IgnoreSelectedUpdates()
    {
        var selected = SelectedPackages.ToArray();
        if (selected.Length == 0)
        {
            SetStatus("installed.status.selectToIgnore");
            return;
        }
        foreach (var package in selected)
            _ignoredUpdates.Ignore(package.Id, "*");
        RefreshIgnoredUpdates();
        SetPluralStatus("installed.status.ignoredSelected", selected.Length);
    }

    public void Ignore(InstalledPackageRow package)
    {
        _ignoredUpdates.Ignore(package.Id, "*");
        RefreshIgnoredUpdates();
        SetStatus("installed.status.ignored", Package(package.Name));
    }

    public void RestoreIgnored(string id)
    {
        _ignoredUpdates.Unignore(id);
        RefreshIgnoredUpdates();
        SetStatus("installed.status.restored", Package(id));
    }

    public void RestoreIgnored(IgnoredUpdateEntry entry)
    {
        _ignoredUpdates.Unignore(entry);
        RefreshIgnoredUpdates();
        SetStatus("installed.status.restored", Package(entry.AppId));
    }

    public void RestoreAllIgnored()
    {
        foreach (var entry in IgnoredUpdates.ToArray())
            _ignoredUpdates.Unignore(entry);
        RefreshIgnoredUpdates();
        SetStatus("installed.status.restoredAll");
    }

    public bool IsAutoUpdateSelected(InstalledPackageRow package) =>
        _preferences.IsAutoUpdatePackageSelected(package.Id, package.Source);

    public void ToggleAutoUpdate(InstalledPackageRow package)
    {
        if (package.SourceCategory is not ("WinGet" or "Microsoft Store" or "Chocolatey"))
        {
            SetStatus("installed.status.automationUnavailable");
            return;
        }

        bool included = _preferences.ToggleAutoUpdatePackage(package.Id, package.Source);
        SetStatus(included ? "installed.status.autoIncluded" : "installed.status.autoRemoved", Package(package.Name));
    }

    public void OpenLocation(InstalledPackageRow package)
    {
        if (string.IsNullOrWhiteSpace(package.InstallLocation) || !Directory.Exists(package.InstallLocation))
        {
            SetStatus("installed.status.locationMissing", Package(package.Name));
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(package.InstallLocation)
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "InstalledPackagesViewModel.OpenLocation");
            SetStatus("installed.status.locationFailed", Package(package.Name));
        }
    }

    public void CopyId(InstalledPackageRow package) =>
        SetStatus(_clipboard.TrySetText(package.Id) ? "installed.status.copiedId" : "installed.status.copyIdFailed", Package(package.Id));

    public void CopyName(InstalledPackageRow package) =>
        SetStatus(_clipboard.TrySetText(package.Name) ? "installed.status.copiedName" : "installed.status.copyNameFailed", Package(package.Name));

    public void CopyManualUninstallCommand(InstalledPackageRow package)
    {
        string command = !string.IsNullOrWhiteSpace(package.UninstallString)
            ? package.UninstallString
            : package.SourceCategory == "Chocolatey"
                ? $"choco uninstall {package.Id} -y"
                : $"winget uninstall --id \"{package.Id}\"";
        SetStatus(_clipboard.TrySetText(command) ? "installed.status.copiedContent" : "installed.status.copyFailed");
    }

    public async Task DownloadSelectedAsync(CancellationToken cancellationToken = default)
    {
        var selected = SelectedPackages
            .Where(package => package.SourceCategory is "WinGet" or "Microsoft Store")
            .ToArray();
        if (selected.Length == 0)
        {
            SetStatus("installed.status.selectDownloadPackages");
            return;
        }

        string? folder = _operationPreferences.Load().DownloadDirectory ?? await _presentation.PickFolderAsync();
        if (string.IsNullOrWhiteSpace(folder))
            return;

        IsBusy = true;
        int downloaded = 0;
        var failures = new List<string>();
        try
        {
            using var batchGate = new SemaphoreSlim(_operationPreferences.Load().ParallelDownloads);
            await Task.WhenAll(selected.Select(async (package, index) =>
            {
                await batchGate.WaitAsync(cancellationToken);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    SetStatus("installed.status.downloading", Count(index + 1), Count(selected.Length), Package(package.Name));
                    var result = await _backend.DownloadAsync(
                        package.Id,
                        package.SourceCategory == "Microsoft Store" ? "msstore" : package.SourceCategory == "Chocolatey" ? "chocolatey" : "winget",
                        folder,
                        cancellationToken,
                        package.Version);
                    if (result.Success)
                        downloaded++;
                    else
                        failures.Add(package.Name);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex) { WinProvisionLog.Warning(ex, "Installed.Download"); failures.Add(package.Name); }
                finally { batchGate.Release(); }
            }));
            if (failures.Count == 0)
                SetPluralStatus("installed.status.downloaded", downloaded);
            else
                SetStatus("installed.status.downloadPartial", Count(downloaded), Count(failures.Count));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("installed.status.downloadCanceled", Count(downloaded));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExportCsvAsync(CancellationToken cancellationToken)
    {
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture);
        string suggestedName = $"{_copy.Get(new("installed.export.fileName"))}_{timestamp}.csv";
        string? path = await _presentation.PickSaveAsync(suggestedName);
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            var csv = new StringBuilder(_copy.Get(new("installed.export.header")) + "\n");
            foreach (var package in Packages.Where(package => package.IsSearchMatch))
            {
                cancellationToken.ThrowIfCancellationRequested();
                csv.AppendLine($"\"{EscapeCsv(package.Name)}\",\"{EscapeCsv(package.Id)}\",\"{EscapeCsv(package.Version)}\",\"{EscapeCsv(package.SourceLabel)}\"");
            }
            AtomicFile.WriteAllText(path, csv.ToString(), Encoding.UTF8);
            SetStatus("installed.status.exported");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetStatus("installed.status.exportCanceled");
        }
        catch (Exception exception)
        {
            WinProvisionLog.Warning(exception, "InstalledPackagesViewModel.ExportCsv");
            SetStatus("installed.status.exportFailed");
        }
    }

    public void RefreshIgnoredUpdates()
    {
        IgnoredUpdates.Clear();
        foreach (var entry in _ignoredUpdates.GetIgnoredUpdates())
            IgnoredUpdates.Add(entry);
    }

    internal void SelectionChanged()
    {
        if (OnlySelected)
            ApplyFilters();
        else
            UpdateCounts();
    }

    private void ToggleSelectAll() => SetAllSelected(MasterSelection != true);

    private void CancelBatch()
    {
        RemoveSelectedCommand.Cancel();
        DownloadSelectedCommand.Cancel();
        _backend.CancelAll();
    }

    private void UpdateCounts()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasPackages));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(CanAddToCollection));
        OnPropertyChanged(nameof(MasterSelection));
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        DownloadSelectedCommand.NotifyCanExecuteChanged();
        ToggleSelectAllCommand.NotifyCanExecuteChanged();
    }

    private static string EscapeCsv(string value) => value.Replace("\"", "\"\"", StringComparison.Ordinal);

    partial void OnSearchTextChanged(string value) => ApplyFilters();
    partial void OnSearchModeChanged(string value) => ApplyFilters();
    partial void OnIsExactSearchChanged(bool value) => ApplyFilters();
    partial void OnFilterWingetChanged(bool value) => ApplyFilters();
    partial void OnFilterStoreChanged(bool value) => ApplyFilters();
    partial void OnFilterChocolateyChanged(bool value) => ApplyFilters();
    partial void OnFilterLocalChanged(bool value) => ApplyFilters();
    partial void OnOnlyRemovableChanged(bool value) => ApplyFilters();
    partial void OnHideSystemComponentsChanged(bool value) => ApplyFilters();
    partial void OnOnlySelectedChanged(bool value) => ApplyFilters();

    partial void OnIsBusyChanged(bool value)
    {
        RefreshCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        DownloadSelectedCommand.NotifyCanExecuteChanged();
        CancelBatchCommand.NotifyCanExecuteChanged();
    }
}

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class InstalledPackageRow : ObservableObject
{
    private readonly InstalledPackagesViewModel _owner;
    public InstalledPackageInfo Package { get; }

    public InstalledPackageRow(InstalledPackageInfo package, InstalledPackagesViewModel owner)
    {
        Package = package;
        _owner = owner;
    }

    public string Name => Package.Name;
    public string Id => Package.Id;
    public string Version => Package.Version;
    public string VersionLabel => string.IsNullOrWhiteSpace(Version)
        || Version.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
        || Version.Equals("(Unknown)", StringComparison.OrdinalIgnoreCase)
            ? _owner.Text("installed.status.unknownVersion")
            : Version.Trim().TrimStart('v', 'V');
    public string Source => Package.Source;
    public string SourceCategory => InstalledPackagesService.SourceCategory(Source);
    public string SourceLabel => SourceCategory;
    internal void RefreshLocalizedProperties() => OnPropertyChanged(nameof(VersionLabel));
    public string SourceIconKey => SourceCategory switch
    {
        "WinGet" => "\uE896",
        "Microsoft Store" => "\uE719",
        "Chocolatey" => "\uE8F1",
        _ => "\uE7F4"
    };
    public string IconUrl => Package.IconUrl;
    public string InstallLocation => Package.InstallLocation;
    public string UninstallString => Package.UninstallString;
    public bool IsSystemComponent => Package.IsSystemComponent;
    public bool IsOffice => InstalledPackagesService.IsOffice(Id, Name);
    public bool CanSelect => !IsSystemComponent && !ApplicationPackagePolicy.IsSelf(Id, Name);
    public bool CanRemove => !IsSystemComponent && !ApplicationPackagePolicy.IsSelf(Id, Name)
        && (IsOffice
            || SourceCategory is "WinGet" or "Microsoft Store" or "Chocolatey"
            || !string.IsNullOrWhiteSpace(UninstallString));
    public bool CanAddToCollection => ApplicationPackagePolicy.IsSelf(Id, Name) || SourceCategory is "WinGet" or "Microsoft Store" or "Chocolatey";
    public string SelectionKey => $"{SourceCategory}|{Id}";

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsSearchMatch { get; set; } = true;

    public AppEntry ToAppEntry() => new()
    {
        Id = ApplicationPackagePolicy.IsSelf(Id, Name) ? "WinProvision.Store" : Id,
        Name = Name,
        Version = Version,
        IconUrl = IconUrl,
        Source = ApplicationPackagePolicy.IsSelf(Id, Name) ? "winget" : SourceCategory switch
        {
            "WinGet" => "winget",
            "Microsoft Store" => "msstore",
            "Chocolatey" => "chocolatey",
            _ => string.Empty
        }
    };

    partial void OnIsSelectedChanged(bool value) => _owner.SelectionChanged();
}
