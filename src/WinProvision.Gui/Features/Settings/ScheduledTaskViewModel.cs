// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.SettingsPages.ScheduledTaskViewModel
// Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-75).
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Scheduling;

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
    private static readonly int[] IntervalHours = [1, 2, 4, 8, 12, 24, 48, 72, 168];
    private static readonly int[] Minutes = [0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55];
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly Func<ScheduledTaskViewModel, Task> _toggle;
    private readonly Func<ScheduledTaskViewModel, Task> _apply;
    private int[] _intervals = IntervalHours;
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
        Func<ScheduledTaskViewModel, Task> run)
    {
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
            var day = (DayOfWeek)(((int)Culture.DateTimeFormat.FirstDayOfWeek + offset) % 7);
            Days.Add(new DayToggleViewModel(day, Culture.DateTimeFormat.AbbreviatedDayNames[(int)day], Changed));
        }

        Load(enabled: false, new ScheduleSpec(), null);
    }

    public MaintenanceTaskKind Kind { get; }

    public string Title { get; }

    public string Description { get; }

    public string IconPath { get; }

    public bool IsInstallTargetSelectorVisible => Kind == MaintenanceTaskKind.AutoUpdatePackages;

    public IReadOnlyList<string> FrequencyOptions { get; } = ["Em intervalo fixo", "Todos os dias", "Nos dias selecionados"];

    public IReadOnlyList<string> GraceOptions { get; } =
        ["Pular até a próxima ocorrência", "Executar assim que o computador puder"];

    public IReadOnlyList<string> InstallTargetOptions { get; } =
        ["Todas as atualizações disponíveis", "Só os pacotes marcados para atualização automática"];

    public IReadOnlyList<string> HourOptions { get; } =
        [.. Enumerable.Range(0, 24).Select(hour => hour.ToString("00", CultureInfo.InvariantCulture))];

    public ObservableCollection<DayToggleViewModel> Days { get; } = [];

    public IAsyncRelayCommand ToggleCommand { get; }

    public IAsyncRelayCommand RunNowCommand { get; }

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
    private string _statusText = "Desativada";

    [ObservableProperty]
    private string _runText = string.Empty;

    [ObservableProperty]
    private string _failureText = string.Empty;

    [ObservableProperty]
    private string _primaryText = string.Empty;

    [ObservableProperty]
    private string _secondaryText = string.Empty;

    public bool IsIntervalVisible => Frequency == ScheduleFrequency.Interval;

    public bool IsTimeVisible => !IsIntervalVisible;

    public bool IsDaySelectorVisible => Frequency == ScheduleFrequency.Weekly;

    public bool IsMarkedListVisible => IsInstallTargetSelectorVisible && InstallTargetIndex == 1;

    public bool HasFailure => FailureText.Length > 0;

    private ScheduleFrequency Frequency => (ScheduleFrequency)Math.Clamp(FrequencyIndex, 0, 2);

    /// <summary>O horário escolhido na tela.</summary>
    public ScheduleSpec Spec => new(
        Frequency,
        _intervals[Math.Clamp(IntervalIndex, 0, _intervals.Length - 1)],
        (Math.Clamp(HourIndex, 0, 23) * 60) + _minutes[Math.Clamp(MinuteIndex, 0, _minutes.Length - 1)],
        Days.Where(day => day.IsSelected).Aggregate(0, (mask, day) => mask | (1 << (int)day.Day)),
        RunMissed: GraceIndex == 1);

    /// <summary>Preenche a tela com o que está gravado, sem disparar nova gravação.</summary>
    public void Load(bool enabled, ScheduleSpec spec, TaskRunHistory? history)
    {
        _loading = true;
        try
        {
            // Valores definidos pela CLI entram na lista para não serem trocados pela tela.
            _intervals = With(IntervalHours, spec.IntervalHours);
            _minutes = With(Minutes, spec.StartMinutes % 60);
            IntervalOptions = [.. _intervals.Select(IntervalLabel)];
            MinuteOptions = [.. _minutes.Select(minute => minute.ToString("00", CultureInfo.InvariantCulture))];

            Enabled = enabled;
            FrequencyIndex = (int)spec.Frequency;
            IntervalIndex = Array.IndexOf(_intervals, spec.IntervalHours);
            HourIndex = spec.StartMinutes / 60;
            MinuteIndex = Array.IndexOf(_minutes, spec.StartMinutes % 60);
            GraceIndex = spec.RunMissed ? 1 : 0;
            foreach (var day in Days)
                day.IsSelected = spec.HasDay(day.Day);
        }
        finally
        {
            _loading = false;
        }

        _lastRun = history?.LastRun;
        FailureText = history?.LastFailure is { } failure
            ? $"A última tentativa falhou em {failure.ToLocalTime().ToString("g", Culture)}; veja o log para detalhes."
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
            { NeverRuns: true } => ("Nunca", "Nenhum dia selecionado"),
            { Frequency: ScheduleFrequency.Interval } => (IntervalLabel(spec.IntervalHours), "Em intervalo fixo"),
            { Frequency: ScheduleFrequency.Daily } => (time, "Todos os dias"),
            _ => (time, selected.Count == 7 ? "Todos os dias" : string.Join(", ", selected)),
        };

        var next = Enabled ? spec.NextRun(DateTime.Now, _lastRun?.LocalDateTime) : null;
        RunText = $"Última execução: {_lastRun?.ToLocalTime().ToString("g", Culture) ?? "Nunca"} · "
            + $"Próxima execução: {next?.ToString("g", Culture) ?? "—"}";
    }

    private static string IntervalLabel(int hours) => hours switch
    {
        1 => "1 hora",
        24 => "1 dia",
        168 => "1 semana",
        _ when hours % 24 == 0 => $"{hours / 24} dias",
        _ => $"{hours} horas",
    };

    private static int[] With(int[] defaults, int value) =>
        defaults.Contains(value) ? defaults : [.. defaults.Append(value).Order()];
}
