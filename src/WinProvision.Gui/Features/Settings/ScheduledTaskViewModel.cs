// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.SettingsPages.ScheduledTaskViewModel
// Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-75).
using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Scheduling;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Settings;

/// <summary>Um dia da semana no seletor do agendamento semanal.</summary>
public sealed partial class DayToggleViewModel(DayOfWeek day, string label, Action changed) : ObservableObject
{
    public DayOfWeek Day { get; } = day;

    public string Label { get; } = label;

    [ObservableProperty]
    private bool _isSelected = true;

    partial void OnIsSelectedChanged(bool value) => changed();
}

/// <summary>
/// Cartão de uma tarefa de manutenção. Guarda as escolhas da tela e delega a gravação a quem o criou: cada mudança com a
/// tarefa ligada é aplicada na hora.
/// </summary>
public sealed partial class ScheduledTaskViewModel : ObservableObject
{
    private static readonly int[] Intervals = [10, 30, 60, 120, 240, 480, 720, 1440, 2880, 4320, 10080];
    private static readonly int[] Graces = [0, 30, 60, 120, 240, 480, ScheduleSpec.UnlimitedGrace];
    private static readonly int[] Minutes = [0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55];
    // A interface roda em modo de globalização invariante: nomes e formatos em pt-BR são explícitos.
    private static readonly string[] DayNames = [Localizer.T("Sun."), Localizer.T("Mon."), Localizer.T("Tue."), Localizer.T("Wed."), Localizer.T("Thu."), Localizer.T("Fri."), Localizer.T("Sat.")];

    private readonly Func<ScheduledTaskViewModel, Task> _toggle;
    private readonly Func<ScheduledTaskViewModel, Task> _apply;
    private int[] _intervals = Intervals;
    private int[] _graces = Graces;
    private ScheduleFrequency[] _frequencies = [];
    private int[] _minutes = Minutes;
    private DateTimeOffset? _lastRun;
    private bool _loading;

    public ScheduledTaskViewModel(
        MaintenanceTaskKind kind,
        string title,
        string description,
        string icon,
        Func<ScheduledTaskViewModel, Task> toggle,
        Func<ScheduledTaskViewModel, Task> apply,
        Func<ScheduledTaskViewModel, Task> run,
        Func<Task>? manageMarked = null)
    {
        ManageCommand = new AsyncRelayCommand(async () =>
        {
            if (manageMarked is not null)
                await manageMarked();
            OnPropertyChanged(nameof(MarkedSummary));
        });
        Kind = kind;
        Title = title;
        Description = description;
        IconPath = $"avares://WinProvision.Gui/Assets/{icon}.svg";
        _toggle = toggle;
        _apply = apply;
        ToggleCommand = new AsyncRelayCommand(() => _toggle(this));
        RunNowCommand = new AsyncRelayCommand(() => run(this));
        for (var offset = 0; offset < 7; offset++)
        {
            var day = (DayOfWeek)offset;
            Days.Add(new DayToggleViewModel(day, DayNames[offset], Changed));
        }

        Load(enabled: false, new ScheduleSpec(), null);
    }

    public MaintenanceTaskKind Kind { get; }

    public string Title { get; }

    public string Description { get; }

    public string IconPath { get; }

    public bool IsInstallTargetSelectorVisible => Kind == MaintenanceTaskKind.AutoUpdatePackages;

    [ObservableProperty]
    private IReadOnlyList<string> _frequencyOptions = [];

    [ObservableProperty]
    private IReadOnlyList<string> _graceOptions = [];

    public IReadOnlyList<string> InstallTargetOptions { get; } =
        [Localizer.T("All available updates"), Localizer.T("Only packages marked for automatic update")];

    public IReadOnlyList<string> HourOptions { get; } =
        [.. Enumerable.Range(0, 24).Select(hour => hour.ToString("00", CultureInfo.InvariantCulture))];

    public ObservableCollection<DayToggleViewModel> Days { get; } = [];

    public IAsyncRelayCommand ToggleCommand { get; }

    public IAsyncRelayCommand RunNowCommand { get; }

    public IAsyncRelayCommand ManageCommand { get; }

    /// <summary>Quantos pacotes estão marcados.</summary>
    public string MarkedSummary
    {
        get
        {
            var count = IsMarkedListVisible ? InstallOptionsStore.ListAutoUpdate().Count : 0;
            return count == 0
                ? Localizer.T("No package marked yet, so nothing will be installed")
                : string.Format(Localizer.T("{0} package(s) marked"), count);
        }
    }

    [ObservableProperty]
    private double _headerOpacity = 1;

    [ObservableProperty]
    private IReadOnlyList<string> _intervalOptions = [];

    [ObservableProperty]
    private IReadOnlyList<string> _minuteOptions = [];

    [ObservableProperty]
    private bool _enabled;

    [ObservableProperty]
    private int _frequencyIndex;

    [ObservableProperty]
    private int _intervalIndex;

    [ObservableProperty]
    private int _hourIndex;

    [ObservableProperty]
    private int _minuteIndex;

    [ObservableProperty]
    private int _graceIndex;

    [ObservableProperty]
    private int _installTargetIndex;

    /// <summary>Estado no Agendador de Tarefas.</summary>
    [ObservableProperty]
    private string _statusText = Localizer.T("Disabled (settings)");

    [ObservableProperty]
    private string _runText = string.Empty;

    [ObservableProperty]
    private string _failureText = string.Empty;

    [ObservableProperty]
    private string _primaryText = string.Empty;

    [ObservableProperty]
    private string _secondaryText = string.Empty;

    public bool IsIntervalVisible => Frequency == ScheduleFrequency.Interval;

    public bool IsTimeVisible => Frequency is ScheduleFrequency.Daily or ScheduleFrequency.Weekly;

    public bool IsDaySelectorVisible => Frequency == ScheduleFrequency.Weekly;

    public bool IsMarkedListVisible => IsInstallTargetSelectorVisible && InstallTargetIndex == 1;

    public bool HasFailure => FailureText.Length > 0;

    private ScheduleFrequency Frequency => _frequencies[Math.Clamp(FrequencyIndex, 0, _frequencies.Length - 1)];

    /// <summary>O horário escolhido na tela.</summary>
    public ScheduleSpec Spec => new(
        Frequency,
        _intervals[Math.Clamp(IntervalIndex, 0, _intervals.Length - 1)],
        (Math.Clamp(HourIndex, 0, 23) * 60) + _minutes[Math.Clamp(MinuteIndex, 0, _minutes.Length - 1)],
        Days.Where(day => day.IsSelected).Aggregate(0, (mask, day) => mask | (1 << (int)day.Day)),
        _graces[Math.Clamp(GraceIndex, 0, _graces.Length - 1)]);

    /// <summary>Preenche a tela com o que está gravado, sem disparar nova gravação.</summary>
    public void Load(bool enabled, ScheduleSpec spec, TaskRunHistory? history)
    {
        _loading = true;
        try
        {
            // Valores definidos pela CLI entram na lista para não serem trocados pela tela.
            _intervals = With(Intervals, spec.IntervalMinutes);
            _graces = Graces.Contains(spec.GraceMinutes) ? Graces
                : [.. Graces.Where(g => g >= 0).Append(spec.GraceMinutes).Order(), ScheduleSpec.UnlimitedGrace];
            // Uma repetição definida pela CLI que a tela não oferece para este tipo continua na lista.
            var supported = SupportedFrequencies(Kind);
            _frequencies = supported.Contains(spec.Frequency) ? supported : [spec.Frequency, .. supported];
            FrequencyOptions = [.. _frequencies.Select(FrequencyLabel)];
            GraceOptions = [.. _graces.Select(GraceLabel)];
            _minutes = With(Minutes, spec.StartMinutes % 60);
            IntervalOptions = [.. _intervals.Select(IntervalLabel)];
            MinuteOptions = [.. _minutes.Select(minute => minute.ToString("00", CultureInfo.InvariantCulture))];

            Enabled = enabled;
            FrequencyIndex = Array.IndexOf(_frequencies, spec.Frequency);
            IntervalIndex = Array.IndexOf(_intervals, spec.IntervalMinutes);
            HourIndex = spec.StartMinutes / 60;
            MinuteIndex = Array.IndexOf(_minutes, spec.StartMinutes % 60);
            GraceIndex = Array.IndexOf(_graces, spec.GraceMinutes);
            foreach (var day in Days)
                day.IsSelected = spec.HasDay(day.Day);
        }
        finally
        {
            _loading = false;
        }

        _lastRun = history?.LastRun;
        FailureText = history?.LastFailure is { } failure
            ? string.Format(Localizer.T("The last attempt failed on {0}; see the log for details."), DateText(failure.ToLocalTime().DateTime))
            : string.Empty;
        Refresh();
    }

    /// <summary>Reenvia o estado à tela: a chave muda ao clique mesmo quando o agendador recusa.</summary>
    public void SyncEnabled() => OnPropertyChanged(nameof(Enabled));

    partial void OnFrequencyIndexChanged(int value) => Changed();

    partial void OnIntervalIndexChanged(int value) => Changed();

    partial void OnHourIndexChanged(int value) => Changed();

    partial void OnMinuteIndexChanged(int value) => Changed();

    partial void OnGraceIndexChanged(int value) => Changed();

    partial void OnInstallTargetIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsMarkedListVisible));
        OnPropertyChanged(nameof(MarkedSummary));
        Changed();
    }

    partial void OnFailureTextChanged(string value) => OnPropertyChanged(nameof(HasFailure));

    /// <summary>A última gravação disparada por uma mudança na tela.</summary>
    public Task PendingApply { get; private set; } = Task.CompletedTask;

    private void Changed()
    {
        // A lista suspensa zera a seleção (-1) enquanto troca de itens; isso não é escolha do usuário.
        if (_loading || IntervalIndex < 0 || MinuteIndex < 0 || HourIndex < 0 || FrequencyIndex < 0 || GraceIndex < 0 || InstallTargetIndex < 0)
            return;

        Refresh();
        PendingApply = _apply(this);
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(IsIntervalVisible));
        OnPropertyChanged(nameof(IsTimeVisible));
        OnPropertyChanged(nameof(IsDaySelectorVisible));

        var spec = Spec;
        var time = $"{spec.StartMinutes / 60:00}:{spec.StartMinutes % 60:00}";
        var selected = Days.Where(day => day.IsSelected).Select(day => day.Label).ToList();
        (PrimaryText, SecondaryText) = spec switch
        {
            { NeverRuns: true } => (Localizer.T("Never"), Localizer.T("No day selected")),
            { IsEventBased: true } => (FrequencyLabel(spec.Frequency), string.Empty),
            { Frequency: ScheduleFrequency.Interval } => (IntervalLabel(spec.IntervalMinutes), Localizer.T("At fixed interval")),
            { Frequency: ScheduleFrequency.Daily } => (time, Localizer.T("Every day")),
            _ => (time, selected.Count == 7 ? Localizer.T("Every day") : string.Join(", ", selected)),
        };

        if (spec.IsTimeBased && spec.GraceMinutes > 0 && !spec.NeverRuns)
            SecondaryText += " · " + string.Format(Localizer.T("within {0}"), IntervalLabel(spec.GraceMinutes));

        HeaderOpacity = spec.NeverRuns ? 0.7 : 1;
        var next = Enabled ? spec.NextRun(DateTime.Now, _lastRun?.LocalDateTime) : null;
        RunText = string.Format(Localizer.T("Last run: {0}"), _lastRun is { } last ? DateText(last.ToLocalTime().DateTime) : Localizer.T("Never")) + " · "
            + string.Format(Localizer.T("Next run: {0}"), next is { } upcoming ? DateText(upcoming) : "—");
    }

    private static ScheduleFrequency[] SupportedFrequencies(MaintenanceTaskKind kind) => kind switch
    {
        MaintenanceTaskKind.CheckUpdates => [ScheduleFrequency.Interval, ScheduleFrequency.Daily, ScheduleFrequency.Weekly],
        MaintenanceTaskKind.AutoUpdatePackages => [ScheduleFrequency.AfterEveryUpdateCheck, ScheduleFrequency.Daily, ScheduleFrequency.Weekly],
        MaintenanceTaskKind.SelfUpdate => [ScheduleFrequency.Interval],
        _ => [ScheduleFrequency.AtAppStart, ScheduleFrequency.Daily, ScheduleFrequency.Weekly],
    };

    private static string FrequencyLabel(ScheduleFrequency frequency) => frequency switch
    {
        ScheduleFrequency.AtAppStart => Localizer.T("When the app opens"),
        ScheduleFrequency.AfterEveryUpdateCheck => Localizer.T("After each check"),
        ScheduleFrequency.Daily => Localizer.T("Every day"),
        ScheduleFrequency.Weekly => Localizer.T("On selected days (settings)"),
        _ => Localizer.T("At fixed interval"),
    };

    private static string GraceLabel(int minutes) => minutes switch
    {
        ScheduleSpec.UnlimitedGrace => Localizer.T("Run as soon as the computer can"),
        0 => Localizer.T("Skip until the next occurrence (settings)"),
        _ => string.Format(Localizer.T("Run within {0}"), IntervalLabel(minutes)),
    };

    private static string IntervalLabel(int minutes) => minutes switch
    {
        60 => Localizer.T("1 hour"),
        1440 => Localizer.T("1 day"),
        10080 => Localizer.T("1 week"),
        _ when minutes % 1440 == 0 => string.Format(Localizer.T("{0} days"), minutes / 1440),
        _ when minutes % 60 == 0 => string.Format(Localizer.T("{0} hours"), minutes / 60),
        _ => string.Format(Localizer.T("{0} minutes"), minutes),
    };

    private static string DateText(DateTime value) => value.ToString("dd'/'MM'/'yyyy HH':'mm", CultureInfo.InvariantCulture);

    private static int[] With(int[] defaults, int value) =>
        defaults.Contains(value) ? defaults : [.. defaults.Append(value).Order()];
}
