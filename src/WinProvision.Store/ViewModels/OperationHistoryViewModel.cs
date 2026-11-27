using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using WinProvision.Copy;
using WinProvision.Copy.Composition;
using WinProvision.Core.Models;
using WinProvision.Core.Services;
using WinProvision.Store.Services;

namespace WinProvision.Store.ViewModels;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class OperationHistoryViewModel : ObservableObject
{
    private readonly HistoryStore _history;
    private readonly IPackageBackend _backend;
    private readonly IPresentationService _presentation;
    private readonly IDesktopIntegrationService _desktop;
    private readonly IClipboardService _clipboard;
    private readonly IAppLog _log;
    private readonly IUiDispatcher _dispatcher;
    private readonly ApplicationPreferencesService _preferences;
    private readonly ManagerTaskLogStore _managerTaskLogs;
    private readonly ICopyProvider _texts;
    private readonly Describe _describe;
    private bool _isDarkTheme;

    public ObservableCollection<OperationHistoryRecord> Records { get; } = [];
    public ObservableCollection<OperationHistoryRowViewModel> Rows { get; } = [];
    public ObservableCollection<HistoryFilterOption> StatusOptions { get; } = [];
    public ObservableCollection<HistoryFilterOption> TypeOptions { get; } = [];
    public ObservableCollection<HistoryFilterOption> ManagerOptions { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedStatus { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedType { get; set; } = string.Empty;
    [ObservableProperty] public partial string SelectedManager { get; set; } = string.Empty;
    [ObservableProperty] public partial HistoryFilterOption? SelectedStatusOption { get; set; }
    [ObservableProperty] public partial HistoryFilterOption? SelectedTypeOption { get; set; }
    [ObservableProperty] public partial HistoryFilterOption? SelectedManagerOption { get; set; }
    [ObservableProperty] public partial string LogText { get; private set; } = "Nenhum registro ainda";
    [ObservableProperty] public partial string LogStatus { get; private set; } = string.Empty;
    [ObservableProperty] public partial bool IsLoadingLog { get; private set; }
    [ObservableProperty] public partial string StatusMessage { get; private set; } = string.Empty;
    public bool HasRecords => Records.Count > 0;
    public bool IsEmpty => Records.Count == 0;
    public string EmptyTitle => _describe.EmptyState("history").Title;
    public string EmptySubtitle => _describe.EmptyState("history").Subtitle ?? string.Empty;
    public bool HasEmptySubtitle => !string.IsNullOrEmpty(EmptySubtitle);
    public string HistoryTabLabel => _texts.Get(new("history.tab.history"));
    public string TechnicalTabLabel => _texts.Get(new("history.tab.technicalDetails"));
    public string HeaderOperation => _texts.Get(new("history.column.operation"));
    public string HeaderPackage => _texts.Get(new("history.column.package"));
    public string HeaderVersion => _texts.Get(new("history.column.version"));
    public string HeaderSource => _texts.Get(new("history.column.source"));
    public string HeaderStatus => _texts.Get(new("history.column.status"));
    public string HeaderDate => _texts.Get(new("history.column.date"));
    public string HeaderActions => _texts.Get(new("history.column.actions"));
    public string ClearHistoryLabel => _texts.Get(new("history.action.clear"));
    public string StatusFilterLabel => _texts.Get(new("history.filter.status.label"));
    public string TypeFilterLabel => _texts.Get(new("history.filter.type.label"));
    public string SourceFilterLabel => _texts.Get(new("history.filter.source.label"));
    public string TechnicalDetailsExpandLabel => _texts.Get(new("history.technical.expand"));
    public string LogsFolder => _log.LogDirectory;
    public ManagerTaskLogStore ManagerTaskLogs => _managerTaskLogs;
    public HistoryStore History => _history;
    public IAppLog AppLog => _log;
    public IClipboardService Clipboard => _clipboard;
    public IPresentationService Presentation => _presentation;
    public PackageManagerDescriptor[] EnabledManagers => _preferences.WingetEnabled
        ? _preferences.ChocolateyEnabled
            ? [new PackageManagerDescriptor { Id = "winget", DisplayName = "WinGet", SortOrder = 0 }, new PackageManagerDescriptor { Id = "chocolatey", DisplayName = "Chocolatey", SortOrder = 2 }]
            : [new PackageManagerDescriptor { Id = "winget", DisplayName = "WinGet", SortOrder = 0 }]
        : _preferences.ChocolateyEnabled
            ? [new PackageManagerDescriptor { Id = "chocolatey", DisplayName = "Chocolatey", SortOrder = 2 }]
            : [];

    public OperationHistoryViewModel(HistoryStore history, IPackageBackend backend, IPresentationService presentation,
        IDesktopIntegrationService desktop, IClipboardService clipboard, IAppLog log, IUiDispatcher dispatcher,
        ApplicationPreferencesService preferences, ManagerTaskLogStore managerTaskLogs,
        ICopyProvider texts, Describe describe)
    {
        _history = history; _backend = backend; _presentation = presentation; _desktop = desktop; _clipboard = clipboard; _log = log; _preferences = preferences;
        _managerTaskLogs = managerTaskLogs;
        _texts = texts;
        _describe = describe;
        _texts.Changed += Texts_Changed;
        _dispatcher = dispatcher;
        RefreshManagerOptions();
        _preferences.WingetEnabledChanged += OnManagerEnabledChanged;
        _preferences.ChocolateyEnabledChanged += OnManagerEnabledChanged;
        _history.Changed += History_Changed;
        Records.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasRecords)); OnPropertyChanged(nameof(IsEmpty)); };
        RefreshFilterOptions();
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => Refresh();
    partial void OnSelectedStatusChanged(string value) { Refresh(); if (SelectedStatusOption?.Value != value) SelectedStatusOption = StatusOptions.FirstOrDefault(option => option.Value == value); }
    partial void OnSelectedTypeChanged(string value) { Refresh(); if (SelectedTypeOption?.Value != value) SelectedTypeOption = TypeOptions.FirstOrDefault(option => option.Value == value); }
    partial void OnSelectedManagerChanged(string value) { Refresh(); if (SelectedManagerOption?.Value != value) SelectedManagerOption = ManagerOptions.FirstOrDefault(option => option.Value == value); }
    partial void OnSelectedStatusOptionChanged(HistoryFilterOption? value) { if (value is not null && value.Value != SelectedStatus) SelectedStatus = value.Value; }
    partial void OnSelectedTypeOptionChanged(HistoryFilterOption? value) { if (value is not null && value.Value != SelectedType) SelectedType = value.Value; }
    partial void OnSelectedManagerOptionChanged(HistoryFilterOption? value) { if (value is not null && value.Value != SelectedManager) SelectedManager = value.Value; }

    public void Refresh()
    {
        Records.Clear();
        Rows.Clear();
        foreach (OperationHistoryRecord record in _history.Query(SearchText, SelectedStatus, SelectedType, SelectedManager))
        {
            Records.Add(record);
            var row = new OperationHistoryRowViewModel(record, _texts);
            row.SetDarkTheme(_isDarkTheme);
            Rows.Add(row);
        }
    }

    private void Texts_Changed(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptySubtitle));
        OnPropertyChanged(nameof(HasEmptySubtitle));
        OnPropertyChanged(nameof(HistoryTabLabel));
        OnPropertyChanged(nameof(TechnicalTabLabel));
        OnPropertyChanged(nameof(HeaderOperation));
        OnPropertyChanged(nameof(HeaderPackage));
        OnPropertyChanged(nameof(HeaderVersion));
        OnPropertyChanged(nameof(HeaderSource));
        OnPropertyChanged(nameof(HeaderStatus));
        OnPropertyChanged(nameof(HeaderDate));
        OnPropertyChanged(nameof(HeaderActions));
        OnPropertyChanged(nameof(ClearHistoryLabel));
        OnPropertyChanged(nameof(StatusFilterLabel));
        OnPropertyChanged(nameof(TypeFilterLabel));
        OnPropertyChanged(nameof(SourceFilterLabel));
        OnPropertyChanged(nameof(TechnicalDetailsExpandLabel));
        RefreshFilterOptions();
        RefreshManagerOptions();
        foreach (OperationHistoryRowViewModel row in Rows) row.NotifyCopyChanged();
    }

    private void RefreshFilterOptions()
    {
        StatusOptions.Clear();
        StatusOptions.Add(new(_texts.Get(new("history.filter.status.all")), string.Empty));
        StatusOptions.Add(new(_texts.Get(OperationCopy.History(OperationHistoryStatus.Succeeded, OperationKind.Install)), "succeeded"));
        StatusOptions.Add(new(_texts.Get(OperationCopy.History(OperationHistoryStatus.Failed, OperationKind.Install)), "failed"));
        StatusOptions.Add(new(_texts.Get(OperationCopy.History(OperationHistoryStatus.Cancelled, OperationKind.Install)), "cancelled"));
        SelectedStatusOption = StatusOptions.FirstOrDefault(option => option.Value == SelectedStatus);

        TypeOptions.Clear();
        TypeOptions.Add(new(_texts.Get(new("history.filter.type.all")), string.Empty));
        foreach (OperationHistoryType type in Enum.GetValues<OperationHistoryType>())
            TypeOptions.Add(new(_texts.Get(OperationCopy.HistoryType(type)), type.ToString().ToLowerInvariant()));
        SelectedTypeOption = TypeOptions.FirstOrDefault(option => option.Value == SelectedType);
    }

    public async Task ClearHistoryAsync()
    {
        if (_history.Records.Count == 0) return;
        if (!await _presentation.ConfirmAsync(_texts.Get(new("history.confirm.clear.title")),
            _texts.Plural(new("history.confirm.clear"), _history.Records.Count), ClearHistoryLabel)) return;
        _history.Clear();
        StatusMessage = _texts.Get(new("history.status.cleared"));
    }

    public void Remove(OperationHistoryRecord record) => _history.Remove(record);
    public bool CanRepeat(OperationHistoryRecord record) => record.Snapshot is not null;
    public string RepeatToolTip(OperationHistoryRecord record) => _texts.Get(new("operations.menu.item.retry"));

    public async Task RepeatAsync(OperationHistoryRecord record)
    {
        if (record.Snapshot is not { } snapshot) { StatusMessage = _texts.Get(new("history.status.repeatUnavailable")); return; }
        try
        {
            if (snapshot.Kind == OperationKind.Uninstall
                && !await _presentation.ConfirmAsync(_texts.Get(new("history.confirm.repeatUninstall.title")),
                    _texts.Get(new("history.confirm.repeatUninstall"), CopyArgument.Text("package", DisplayPackageName(record))),
                    _texts.Get(new("history.confirm.uninstall.action")))) return;
            await OperationReplayService.ReplayAsync(_backend, snapshot);
        }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "OperationHistory.Repeat"); StatusMessage = _texts.Get(new("history.status.repeatFailed")); }
    }

    public async Task UndoAsync(OperationHistoryRecord record)
    {
        if (record.Status != OperationHistoryStatus.Succeeded) return;
        try
        {
            switch (record.Type)
            {
                case OperationHistoryType.Install:
                    if (!await _presentation.ConfirmAsync(_texts.Get(new("history.confirm.undoInstall.title")),
                        _texts.Get(new("history.confirm.package"), CopyArgument.Text("package", DisplayPackageName(record))),
                        _texts.Get(new("history.confirm.uninstall.action")))) return;
                    await _backend.UninstallAsync(CreateApp(record));
                    break;
                case OperationHistoryType.Uninstall:
                    AppEntry app = CreateApp(record);
                    app.Version = record.VersionFrom ?? string.Empty;
                    await _backend.InstallAsync(app, new PackageInstallOptions(Version: app.Version));
                    break;
                case OperationHistoryType.Update:
                    if (string.IsNullOrWhiteSpace(record.VersionFrom)) { StatusMessage = _texts.Get(new("history.status.undoVersionUnavailable")); return; }
                    if (!await _presentation.ConfirmAsync(_texts.Get(new("history.confirm.undoUpdate.title")),
                        _texts.Get(new("history.confirm.undoUpdate"), CopyArgument.Text("package", DisplayPackageName(record)),
                            CopyArgument.Text("version", record.VersionFrom)),
                        _texts.Get(new("history.confirm.revert.action")))) return;
                    await _backend.UpdateAsync(new UpgradablePackage { Id = record.PackageId ?? string.Empty, Name = record.PackageName ?? string.Empty,
                        Source = GetPackageSource(record), CurrentVersion = record.VersionTo ?? string.Empty, AvailableVersion = record.VersionFrom });
                    break;
            }
        }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "OperationHistory.Undo"); StatusMessage = _texts.Get(new("history.status.undoFailed")); }
    }

    public async Task LoadLogAsync()
    {
        IsLoadingLog = true;
        try
        {
            OperationHistoryRecord[] records = _history.Records.ToArray();
            string text = await Task.Run(() => FormatOperationLogs(records));
            LogText = string.IsNullOrWhiteSpace(text) ? "Nenhum registro ainda" : text;
            LogStatus = string.Empty;
        }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "OperationHistory.LoadLog"); LogText = $"Não foi possível ler o registro: {exception.Message}"; LogStatus = string.Empty; }
        finally { IsLoadingLog = false; }
    }

    public Task<string> BuildOperationLogForViewerAsync() => Task.Run(() => FormatOperationLogs(_history.Records));
    public Task<string> BuildOperationLogForExportAsync() => Task.Run(() => FormatOperationLogs(_history.Records, int.MaxValue, long.MaxValue));

    public bool CopyLog() => _clipboard.TrySetText(LogText);
    public async Task<bool> ExportLogAsync()
    {
        try
        {
            string? path = await _presentation.PickSaveAsync("Registro-de-operacoes.txt", ".txt");
            if (path is null) return false;
            OperationHistoryRecord[] records = _history.Records.ToArray();
            string text = await Task.Run(() => FormatOperationLogs(records, int.MaxValue, long.MaxValue));
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        { WinProvisionLog.Warning(exception, "OperationHistory.ExportLog"); return false; }
    }

    private string FormatOperationLogs(IReadOnlyList<OperationHistoryRecord> records, int maximumBlocks = 200, long maximumCharacters = 2 * 1024 * 1024)
    {
        var blocks = new List<string>(Math.Min(records.Count, maximumBlocks));
        long totalCharacters = 0;
        foreach (OperationHistoryRecord record in records.Take(maximumBlocks))
        {
            string output = _history.ReadOutput(record);
            string block = BuildOperationBlock(record, output);
            if (blocks.Count > 0 && totalCharacters + block.Length > maximumCharacters) break;
            blocks.Add(block);
            totalCharacters += block.Length + Environment.NewLine.Length * 2;
        }
        return string.Join(Environment.NewLine + Environment.NewLine, blocks);
    }

    private static string BuildOperationBlock(OperationHistoryRecord record, string output)
    {
        string type = record.Type switch
        {
            OperationHistoryType.Install => "Instalar",
            OperationHistoryType.Update => "Atualizar",
            OperationHistoryType.Uninstall => "Desinstalar",
            _ => "Baixar"
        };
        string manager = record.Manager?.Equals("chocolatey", StringComparison.OrdinalIgnoreCase) == true ? "Chocolatey"
            : record.Manager?.Equals("winget", StringComparison.OrdinalIgnoreCase) == true ? "WinGet"
            : "Office";
        string name = record.PackageName ?? record.PackageId ?? "Pacote desconhecido";
        string version = record.VersionTo ?? record.VersionFrom ?? string.Empty;
        string status = record.Status switch
        {
            OperationHistoryStatus.Succeeded => "Bem-sucedida",
            OperationHistoryStatus.Failed => "Falhou",
            _ => "Cancelada"
        };
        string date = record.FinishedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        string header = $"Operação: {type} {manager} {name}{(string.IsNullOrWhiteSpace(version) ? string.Empty : $" ({version})")} [{status}] — {date}";
        string separator = new('█', 83);
        var lines = new List<string> { separator, header };
        if (!string.IsNullOrWhiteSpace(output)) lines.AddRange(output.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'));
        string finalMessage = record.Status switch
        {
            OperationHistoryStatus.Succeeded when record.Type == OperationHistoryType.Uninstall => $"{name} foi desinstalado com sucesso",
            OperationHistoryStatus.Succeeded when record.Type == OperationHistoryType.Update => $"{name} foi atualizado com sucesso",
            OperationHistoryStatus.Succeeded when record.Type == OperationHistoryType.Install => $"{name} foi instalado com sucesso",
            OperationHistoryStatus.Succeeded => $"{name} foi baixado com sucesso",
            OperationHistoryStatus.Failed => $"Falha ao {type.ToLowerInvariant()} {name}",
            _ => $"Operação cancelada: {name}"
        };
        lines.Add(finalMessage);
        return string.Join(Environment.NewLine, lines);
    }

    public void OpenLogsFolder()
    {
        try { _desktop.OpenFolder(LogsFolder); }
        catch (Exception exception) { WinProvisionLog.Warning(exception, "OperationHistory.OpenLogsFolder"); StatusMessage = "A pasta de logs ainda não existe."; }
    }
    public string ReadOutput(OperationHistoryRecord record) => _history.ReadOutput(record);
    public void SetStatusMessage(string message) => StatusMessage = message;

    private static AppEntry CreateApp(OperationHistoryRecord record) => new() { Id = record.PackageId ?? string.Empty, Name = record.PackageName ?? record.PackageId ?? "Office", Source = GetPackageSource(record), Version = record.VersionTo ?? string.Empty };
    private static string GetPackageSource(OperationHistoryRecord record) => record.Manager?.Equals("chocolatey", StringComparison.OrdinalIgnoreCase) == true
        ? "chocolatey" : record.SourceName?.Equals("msstore", StringComparison.OrdinalIgnoreCase) == true ? "msstore" : "winget";
    private async Task<string> ReadTailAsync(string path, int limit)
    {
        if (!File.Exists(path)) return "Nenhum registro ainda";
        var lines = new Queue<string>(limit);
        await using var stream = new FileStream(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read,
            Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 4096, leaveOpen: true);
        while (await reader.ReadLineAsync() is { } line) { if (lines.Count == limit) lines.Dequeue(); lines.Enqueue(line); }
        string text = string.Join(Environment.NewLine, lines);
        return string.IsNullOrWhiteSpace(text) ? "Nenhum registro ainda" : text;
    }
    private void History_Changed() => _dispatcher.Post(Refresh);

    public void SetDarkTheme(bool isDark)
    {
        _isDarkTheme = isDark;
        foreach (OperationHistoryRowViewModel row in Rows) row.SetDarkTheme(isDark);
    }

    private void OnManagerEnabledChanged(bool _) => _dispatcher.Post(RefreshManagerOptions);

    private void RefreshManagerOptions()
    {
        ManagerOptions.Clear();
        ManagerOptions.Add(new(_texts.Get(new("history.filter.source.all")), string.Empty));
        if (_preferences.WingetEnabled) ManagerOptions.Add(new("WinGet", "winget"));
        if (_preferences.ChocolateyEnabled) ManagerOptions.Add(new("Chocolatey", "chocolatey"));
        if (!ManagerOptions.Any(option => option.Value.Equals(SelectedManager, StringComparison.OrdinalIgnoreCase)))
            SelectedManager = string.Empty;
        SelectedManagerOption = ManagerOptions.FirstOrDefault(option => option.Value == SelectedManager);
    }

    private string DisplayPackageName(OperationHistoryRecord record) =>
        record.PackageName ?? _texts.Get(new("history.package.unknown"));

    internal ICopyProvider CopyProvider => _texts;
    internal Describe TextDescription => _describe;
}

public sealed record HistoryFilterOption(string Label, string Value);

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class OperationHistoryRowViewModel(OperationHistoryRecord record, ICopyProvider texts) : ObservableObject
{
    private static readonly Brush LightSuccessBackground = new SolidColorBrush(Color.FromArgb(35, 46, 160, 67));
    private static readonly Brush DarkSuccessBackground = new SolidColorBrush(Color.FromArgb(45, 46, 160, 67));
    private static readonly Brush LightFailureBackground = new SolidColorBrush(Color.FromArgb(35, 196, 43, 28));
    private static readonly Brush DarkFailureBackground = new SolidColorBrush(Color.FromArgb(45, 196, 43, 28));
    private static readonly Brush LightNeutralBackground = new SolidColorBrush(Color.FromArgb(32, 128, 128, 128));
    private static readonly Brush DarkNeutralBackground = new SolidColorBrush(Color.FromArgb(38, 128, 128, 128));
    private static readonly Brush LightSuccessForeground = new SolidColorBrush(Color.FromArgb(255, 24, 108, 46));
    private static readonly Brush DarkSuccessForeground = new SolidColorBrush(Color.FromArgb(255, 121, 217, 154));
    private static readonly Brush LightFailureForeground = new SolidColorBrush(Color.FromArgb(255, 165, 32, 25));
    private static readonly Brush DarkFailureForeground = new SolidColorBrush(Color.FromArgb(255, 255, 129, 122));
    private static readonly Brush LightNeutralForeground = new SolidColorBrush(Color.FromArgb(255, 95, 99, 104));
    private static readonly Brush DarkNeutralForeground = new SolidColorBrush(Color.FromArgb(255, 194, 194, 194));
    private bool _isDarkTheme;
    public OperationHistoryRecord Record { get; } = record;
    private ICopyProvider Texts { get; } = texts;

    public void SetDarkTheme(bool isDark)
    {
        if (_isDarkTheme == isDark) return;
        _isDarkTheme = isDark;
        OnPropertyChanged(nameof(StatusBackground));
        OnPropertyChanged(nameof(StatusForeground));
    }
    public string TypeLabel => Texts.Get(OperationCopy.HistoryType(Record.Type));
    public string TypeIconKey => Record.Type switch { OperationHistoryType.Install => WinProvision.Store.Icons.IconKeys.ActionDownload, OperationHistoryType.Uninstall => WinProvision.Store.Icons.IconKeys.ActionDelete, OperationHistoryType.Update => WinProvision.Store.Icons.IconKeys.ActionSync, _ => WinProvision.Store.Icons.IconKeys.ActionCode };
    public string StatusIconKey => Record.Status switch { OperationHistoryStatus.Succeeded => WinProvision.Store.Icons.IconKeys.StatusSuccess, OperationHistoryStatus.Failed => WinProvision.Store.Icons.IconKeys.StatusError, _ => string.Empty };
    public bool HasStatusIconKey => Record.Status != OperationHistoryStatus.Cancelled;
    public string PackageNameLabel => Record.PackageName ?? Texts.Get(new("history.package.unknown"));
    public string PackageNameTooltip => PackageNameLabel;
    public string VersionLabel => Record.Type switch
    {
        OperationHistoryType.Install => Record.VersionTo is null ? "—" : Texts.Get(new("history.version.to"), CopyArgument.Text("version", Record.VersionTo)),
        OperationHistoryType.Uninstall => Record.VersionFrom is null ? "—" : Texts.Get(new("history.version.from"), CopyArgument.Text("version", Record.VersionFrom)),
        _ => Record.VersionFrom is null && Record.VersionTo is null ? "—"
            : Record.VersionFrom is null ? Texts.Get(new("history.version.to"), CopyArgument.Text("version", Record.VersionTo!))
            : Record.VersionTo is null ? Texts.Get(new("history.version.from"), CopyArgument.Text("version", Record.VersionFrom))
            : Texts.Get(new("history.version.range"), CopyArgument.Text("from", Record.VersionFrom), CopyArgument.Text("to", Record.VersionTo))
    };
    public string SourceLabel => DisplayManager(Record.Manager) is not { } manager ? Texts.Get(new("history.source.unknown"))
        : string.IsNullOrWhiteSpace(Record.SourceName) || Record.SourceName.Equals(Record.Manager, StringComparison.OrdinalIgnoreCase)
            ? manager : Texts.Get(new("history.source.named"), CopyArgument.Text("manager", manager), CopyArgument.Text("source", Record.SourceName));
    public string StatusLabel => Texts.Get(OperationCopy.History(Record.Status, ToOperationKind(Record.Type)));
    public string StatusTooltip => StatusLabel;
    public string DetailsSummary => Texts.Get(new("history.details.summary"), CopyArgument.Text("type", TypeLabel),
        CopyArgument.Text("status", StatusLabel), CopyArgument.Date("date", Record.FinishedAt));
    public string TimestampLabel
    {
        get
        {
            TimeSpan age = DateTimeOffset.UtcNow - Record.FinishedAt;
            if (age.TotalDays >= 7) return Texts.Get(new("history.time.date"), CopyArgument.Date("date", Record.FinishedAt));
            if (age.TotalDays >= 1) return Texts.Plural(new("history.time.days"), (int)age.TotalDays);
            if (age.TotalHours >= 1) return Texts.Plural(new("history.time.hours"), (int)age.TotalHours);
            return Texts.Plural(new("history.time.minutes"), Math.Max(1, (int)age.TotalMinutes));
        }
    }
    public string TimestampTooltip => Texts.Get(new("history.time.tooltip"), CopyArgument.Date("date", Record.FinishedAt));
    private bool HasActionContext => (Record.Manager is "winget" or "chocolatey")
        && !string.IsNullOrWhiteSpace(Record.PackageId)
        && (Record.Type is OperationHistoryType.Install or OperationHistoryType.Uninstall or OperationHistoryType.Update);
    public bool CanUndo => HasActionContext && Record.Status == OperationHistoryStatus.Succeeded
        && (Record.Type is OperationHistoryType.Install or OperationHistoryType.Uninstall
            || Record.Type == OperationHistoryType.Update && Record.VersionFrom is not null);
    public bool CanRepeat => HasActionContext && Record.Snapshot is not null;
    public string UndoLabel => Texts.Get(new("history.action.undo"));
    public string RepeatLabel => Texts.Get(new("history.action.repeat"));
    public string DetailsLabel => Texts.Get(new("history.action.details"));
    public string RemoveLabel => Texts.Get(new("history.action.remove"));
    public string UndoTooltip => UndoLabel;
    public string RepeatTooltip => Texts.Get(new("operations.menu.item.retry"));
    public bool HasOutput => !string.IsNullOrWhiteSpace(Record.OutputFile);
    public Brush StatusBackground => Record.Status switch
    {
        OperationHistoryStatus.Succeeded => _isDarkTheme ? DarkSuccessBackground : LightSuccessBackground,
        OperationHistoryStatus.Failed => _isDarkTheme ? DarkFailureBackground : LightFailureBackground,
        _ => _isDarkTheme ? DarkNeutralBackground : LightNeutralBackground
    };
    public Brush StatusForeground => Record.Status switch
    {
        OperationHistoryStatus.Succeeded => _isDarkTheme ? DarkSuccessForeground : LightSuccessForeground,
        OperationHistoryStatus.Failed => _isDarkTheme ? DarkFailureForeground : LightFailureForeground,
        _ => _isDarkTheme ? DarkNeutralForeground : LightNeutralForeground
    };

    public void NotifyCopyChanged()
    {
        OnPropertyChanged(nameof(TypeLabel));
        OnPropertyChanged(nameof(PackageNameLabel));
        OnPropertyChanged(nameof(VersionLabel));
        OnPropertyChanged(nameof(SourceLabel));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(DetailsSummary));
        OnPropertyChanged(nameof(TimestampLabel));
        OnPropertyChanged(nameof(TimestampTooltip));
        OnPropertyChanged(nameof(UndoLabel));
        OnPropertyChanged(nameof(RepeatLabel));
        OnPropertyChanged(nameof(DetailsLabel));
        OnPropertyChanged(nameof(RemoveLabel));
        OnPropertyChanged(nameof(UndoTooltip));
        OnPropertyChanged(nameof(RepeatTooltip));
    }

    private static OperationKind ToOperationKind(OperationHistoryType type) => type switch
    {
        OperationHistoryType.Install => OperationKind.Install,
        OperationHistoryType.Update => OperationKind.Update,
        OperationHistoryType.Uninstall => OperationKind.Uninstall,
        _ => OperationKind.Download
    };

    private static string? DisplayManager(string? manager) => manager?.ToLowerInvariant() switch
    {
        "winget" => "WinGet",
        "chocolatey" => "Chocolatey",
        _ => null
    };
}
