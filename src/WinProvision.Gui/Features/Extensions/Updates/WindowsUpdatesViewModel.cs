using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Extensions.Updates;

/// <summary>Uma atualização na página Windows Update.</summary>
public sealed partial class WindowsUpdateRow : ExtensionItemViewModel
{
    private const string Symbols = ExtensionPageViewModelBase.IconRoot + "Icons/Symbols/";

    // IDs de categoria do WUA: "Security Updates" e "Definition Updates".
    private static readonly string[] SecurityCategories =
        ["0fa1201d-4330-4fa8-8ae9-b877473b6441", "e0789628-ce08-4437-be74-2495b842f43b"];

    public WindowsUpdateRow(WindowsUpdateItem item)
    {
        Item = item;
        IsCumulative = item.Title.Contains("cumulativ", StringComparison.OrdinalIgnoreCase);
        IsSecurity = item.Severity.Length > 0
            || (item.Categories?.Any(id => SecurityCategories.Contains(id, StringComparer.OrdinalIgnoreCase)) ?? false);

        var version = VersionSuffix().Match(item.Title);
        var title = version.Success ? item.Title.Remove(version.Index, version.Length).Trim() : item.Title;
        var release = WindowsRelease().Match(title);
        if (release.Success)
            title = ReleaseSuffix().Replace(title, "");
        Title = item.Kb.Length > 0 && !title.Contains(item.Kb, StringComparison.OrdinalIgnoreCase) ? $"{title} ({item.Kb})" : title;

        string?[] parts =
        [
            release.Success ? release.Value.ToUpperInvariant()
                : version.Success ? "v" + version.Groups[1].Value
                : item.Optional ? Localizer.T("Optional") : null,
            item.Size > 0 ? FormatSize(item.Size) : null,
            item.Severity.ToUpperInvariant() switch
            {
                "CRITICAL" => Localizer.T("Critical"),
                "IMPORTANT" => Localizer.T("Important"),
                "MODERATE" => Localizer.T("Moderate"),
                "LOW" => Localizer.T("Low"),
                _ => null,
            },
            item.RebootBehavior == UpdateRebootBehavior.AlwaysRequiresReboot ? Localizer.T("requires restart") : null,
        ];
        Subtitle = string.Join("  •  ", parts.OfType<string>());

        ShowSelection = true;
        IsSelected = !item.Optional;
        ActionLabel = Localizer.T("Install");

        var (badge, tone, icon) = item.Optional ? (Localizer.T("Optional"), StatusBadgeSeverity.Info, "settings_24_regular.svg")
            : IsSecurity && !IsCumulative ? (Localizer.T("Security"), StatusBadgeSeverity.Error, "shield_20_regular.svg")
            : (Localizer.T("Pending"), StatusBadgeSeverity.Warning, "");
        Icon = icon.Length > 0 ? Symbols + icon : "";
        ProviderIconId = icon.Length > 0 ? null : ProviderIcons.WindowsUpdate;
        Report(badge, tone);
        IsNeutral = item.Optional;
    }

    public WindowsUpdateItem Item { get; }

    public bool IsSecurity { get; }

    public bool IsCumulative { get; }

    public bool IsInstalled { get; private set; }

    /// <summary>Selo cinza das opcionais.</summary>
    [ObservableProperty] private bool _isNeutral;

    public void Report(string status, StatusBadgeSeverity tone)
    {
        IsNeutral = false;
        StatusTone = tone;
        StatusText = status;
    }

    public void MarkInstalled()
    {
        IsInstalled = true;
        IsSelected = false;
        ShowSelection = false;
        ActionLabel = "";
    }

    private static string FormatSize(long bytes) => bytes >= 1L << 30
        ? string.Create(CultureInfo.CurrentCulture, $"{bytes / 1073741824d:0.#} GB")
        : string.Create(CultureInfo.CurrentCulture, $"{bytes / 1048576d:0.#} MB");

    [GeneratedRegex(@"\s*(?:[-–]\s*|\()(?:Version|Versão)\s+(\d+(?:\.\d+){2,})\)?", RegexOptions.IgnoreCase)]
    private static partial Regex VersionSuffix();

    [GeneratedRegex(@"\b2\dH[12]\b", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsRelease();

    [GeneratedRegex(@",?\s*(?:version|versão)\s+2\dH[12]\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseSuffix();
}

/// <summary>Página Windows Update. Nada é consultado até o usuário pedir.</summary>
public sealed partial class WindowsUpdatesViewModel : ExtensionPageViewModelBase
{
    private readonly IWindowsUpdateExtension _extension;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _installOne;
    private readonly ExtensionAction _cancelAction;
    private readonly ExtensionAction _installAction;
    private CancellationTokenSource? _scan;
    private string _checkedAt = "";

    public WindowsUpdatesViewModel(IWindowsUpdateExtension extension)
    {
        _extension = extension ?? throw new ArgumentNullException(nameof(extension));
        Title = Localizer.T("Windows Update");
        SearchPlaceholder = Localizer.T("Search updates");
        Summary = Localizer.T("Click Check updates to query Windows Update.");
        _installOne = new AsyncRelayCommand<ExtensionItemViewModel>(InstallOneAsync, _ => !IsBusy);
        _cancelAction = new(Localizer.T("Cancel"), CancelCommand) { IsVisible = false };
        _installAction = new(Localizer.T("Install selected items"), InstallCommand, IsPrimary: true,
            icon: IconRoot + "Icons/Symbols/arrow_download_20_regular.svg");
        Actions.Add(_cancelAction);
        Actions.Add(new("Buscar atualizações", ScanCommand, icon: IconRoot + "Icons/Symbols/arrow_sync_20_regular.svg"));
        Actions.Add(_installAction);
        AddFilters(
            new(Localizer.T("All updates")),
            new(Localizer.T("Security"), row => row is WindowsUpdateRow { IsSecurity: true }),
            new(Localizer.T("Cumulative"), row => row is WindowsUpdateRow { IsCumulative: true }),
            new(Localizer.T("Optional items"), row => row is WindowsUpdateRow { Item.Optional: true }));
    }

    public ObservableCollection<WindowsUpdateRow> Rows { get; } = [];

    /// <summary>Texto do cartão de resumo.</summary>
    [ObservableProperty] private string _summary = "";

    /// <summary>Acende o selo azul depois de uma verificação.</summary>
    [ObservableProperty] private bool _isScanned;

    private bool CanRun => !IsBusy;

    private bool CanInstall => !IsBusy && Rows.Any(row => row.IsSelected);

    private bool CanCancel => IsBusy && _scan is not null;

    protected override void OnBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        _installOne.NotifyCanExecuteChanged();
        _cancelAction.IsVisible = value && _scan is not null;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ScanAsync()
    {
        using var scan = new CancellationTokenSource();
        _scan = scan;
        IsBusy = true;
        StatusMessage = Localizer.T("Checking Windows Update (this may take a few minutes)…");
        try
        {
            var result = await _extension.ScanAsync(scan.Token);
            if (result.Value is not { } found)
            {
                StatusMessage = result.Message ?? Localizer.T("Could not check Windows Update.");
                return;
            }

            Rows.Clear();
            foreach (var item in found.Updates)
            {
                var row = new WindowsUpdateRow(item) { ItemActionCommand = _installOne };
                row.PropertyChanged += OnRowChanged;
                Rows.Add(row);
            }

            SetItems(Rows);
            IsScanned = true;
            _checkedAt = string.Format(CultureInfo.CurrentCulture, Localizer.T("today, {0:HH:mm}"), DateTime.Now);
            StatusMessage = found.RebootPending ? Localizer.T("A restart is pending in Windows.") : "";
            UpdateSummary();
        }
        finally
        {
            _scan = null;
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _scan?.Cancel();

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExtensionItemViewModel.IsSelected))
            UpdateSummary();
    }

    private void UpdateSummary()
    {
        var pending = Rows.Count(row => !row.Item.Optional && !row.IsInstalled);
        var count = pending switch
        {
            0 => Localizer.T("None pending"),
            1 => Localizer.T("1 pending"),
            _ => string.Format(Localizer.T("{0} pending"), pending),
        };
        Summary = count + " • " + string.Format(Localizer.T("Last check: {0}"), _checkedAt);

        var selected = Rows.Count(row => row.IsSelected);
        _installAction.Label = selected == 0 ? Localizer.T("Install selected items") : string.Format(Localizer.T("Install selected items ({0})"), selected);
        InstallCommand.NotifyCanExecuteChanged();
    }

    private Task InstallOneAsync(ExtensionItemViewModel? item) =>
        item is WindowsUpdateRow row ? InstallAsync([row]) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private Task InstallAsync() => InstallAsync([.. Rows.Where(row => row.IsSelected)]);

    private async Task InstallAsync(List<WindowsUpdateRow> selected)
    {
        if (selected.Count == 0)
            return;

        IsBusy = true;
        StatusMessage = string.Format(Localizer.T("Installing {0} update(s). Do not turn off the computer."), selected.Count);
        foreach (var row in selected)
        {
            row.Report(Localizer.T("Installing…"), StatusBadgeSeverity.Info);
            row.ShowProgress = true;
        }

        try
        {
            var result = await _extension.InstallAsync([.. selected.Select(row => row.Item.Id)]);
            if (result.Value is not { } report)
            {
                foreach (var row in selected)
                    row.Report(Localizer.T("Update not installed"), StatusBadgeSeverity.Error);
                StatusMessage = result.Message ?? Localizer.T("Installation failed.");
                return;
            }

            foreach (var row in selected)
            {
                var one = report.Results.FirstOrDefault(r => r.Id.Equals(row.Item.Id, StringComparison.OrdinalIgnoreCase));
                row.Report(Describe(one), one?.Succeeded == true ? StatusBadgeSeverity.Success : StatusBadgeSeverity.Error);
                if (one?.Succeeded == true)
                    row.MarkInstalled();
            }

            var done = report.Results.Count(r => r.Succeeded);
            StatusMessage = string.Format(Localizer.T("{0} of {1} update(s) installed."), done, selected.Count)
                + (report.RebootRequired ? " " + Localizer.T("Restart the computer to finish.") : "");
            UpdateSummary();
        }
        finally
        {
            foreach (var row in selected)
                row.ShowProgress = false;
            IsBusy = false;
        }
    }

    private static string Describe(WindowsUpdateItemResult? result) => result switch
    {
        null => Localizer.T("No result"),
        { Succeeded: true, RebootRequired: true } => Localizer.T("Update installed — restart"),
        { Succeeded: true } => Localizer.T("Installed update"),
        { ResultCode: WindowsUpdateResultCode.NotFound } => Localizer.T("Update no longer offered"),
        { ResultCode: WindowsUpdateResultCode.RequiresLicense } => Localizer.T("Requires accepting the licence in Windows Update"),
        { ResultCode: WindowsUpdateResultCode.DownloadFailed } => string.Format(Localizer.T("Download failed (0x{0:X8})"), result.HResult),
        _ => string.Format(Localizer.T("Failed (0x{0:X8})"), result.HResult),
    };
}
