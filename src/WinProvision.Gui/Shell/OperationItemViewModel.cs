// Porte adaptado de UniGetUI.Avalonia.ViewModels.OperationViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using Avalonia.Media;
using WinProvision.Platform.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Gui.Features.History;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shell;

/// <summary>Cartão do painel de operações, ligado a uma <see cref="OperationRun"/>.</summary>
public sealed partial class OperationItemViewModel : ObservableObject
{
    private readonly Action<Action> _dispatch;
    private readonly Action<OperationItemViewModel> _close;
    private OperationRunState _state = OperationRunState.Queued;

    public OperationItemViewModel(OperationRun run, Action<Action> dispatch, Action<OperationItemViewModel> close)
    {
        ArgumentNullException.ThrowIfNull(run);
        Run = run;
        _dispatch = dispatch;
        _close = close;
        Title = OperationText.Title(run.Action, run.Description.Name);
        // Operações de origem não têm pacote: ficam com o ícone da ação. As demais, sem ícone do app, usam o genérico.
        var isSource = run.Action.StartsWith("source-", StringComparison.Ordinal);
        IconPath = isSource ? OperationText.IconPath(run.Action) : "icon:object.package";
        Run.Changed += OnRunChanged;
        if (!isSource && PackageIcons.Current is { } icons && InterfacePreferences.Current.ShowIcons)
            _ = LoadIconAsync(icons);
    }

    public OperationRun Run { get; }

    /// <summary>Disparado quando o estado muda (fila, execução ou término).</summary>
    public event Action<OperationItemViewModel>? StateChanged;

    public string Title { get; }

    /// <summary>Selos do UniGetUI: como a operação foi pedida.</summary>
    public string Badges => string.Join(" · ", new[]
    {
        Run.Install?.RunElevated == true || Run.Uninstall?.RunElevated == true ? Localizer.T("Administrator") : null,
        Run.Install?.Silent == false || Run.Uninstall?.Silent == false ? Localizer.T("Interactive") : null,
        Run.Install?.SkipHashCheck == true ? Localizer.T("No hash check") : null,
    }.OfType<string>());

    public bool HasBadges => Badges.Length > 0;

    /// <summary>Ícone desenhado enquanto não há <see cref="IconBitmap"/>.</summary>
    public string IconPath { get; }

    /// <summary>Ícone do app, do mesmo cache das listas.</summary>
    public IImage? IconBitmap { get; private set; }

    public bool HasAppIcon => IconBitmap is not null;

    public bool IsQueued => _state == OperationRunState.Queued;

    public bool IsRunning => _state == OperationRunState.Running;

    public bool IsSucceeded => _state == OperationRunState.Succeeded;

    public bool IsFailed => _state == OperationRunState.Failed;

    public bool IsCanceled => _state == OperationRunState.Canceled;

    public bool IsFinished => IsSucceeded || IsFailed || IsCanceled;

    public string LiveLine => _state switch
    {
        OperationRunState.Queued => Localizer.T("Queued..."),
        OperationRunState.Running => Run.LiveLine.Length > 0 ? Run.LiveLine : Localizer.T("Please wait..."),
        OperationRunState.Succeeded => OperationText.Success(Run),
        OperationRunState.Failed => Run.Result?.Message is { Length: > 0 } message
            ? $"{OperationText.Failure(Run)}: {message}"
            : OperationText.Failure(Run),
        _ => Localizer.T("Operation cancelled"),
    };

    public string ButtonText => IsFinished ? Localizer.T("Close") : Localizer.T("Cancel");

    public bool ProgressIndeterminate => IsRunning && Run.Percentage is null;

    public double ProgressValue => IsFinished ? 100 : Run.Percentage ?? 0;

    private async Task LoadIconAsync(PackageIcons icons)
    {
        IconBitmap = await icons.LoadAsync(new PackageRow(Run.Identity, Run.Description.Name, ""));
        if (IconBitmap is null)
            return;

        OnPropertyChanged(nameof(IconBitmap));
        OnPropertyChanged(nameof(HasAppIcon));
    }

    [RelayCommand]
    private void Button()
    {
        if (IsFinished)
            _close(this);
        else
            Run.Cancel();
    }

    public void Detach() => Run.Changed -= OnRunChanged;

    /// <summary>Relê o estado da operação e atualiza o cartão.</summary>
    public void Refresh()
    {
        var previous = _state;
        _state = Run.State;
        OnPropertyChanged(string.Empty);
        if (previous != _state)
            StateChanged?.Invoke(this);
    }

    private void OnRunChanged(OperationRun run) => _dispatch(Refresh);
}
