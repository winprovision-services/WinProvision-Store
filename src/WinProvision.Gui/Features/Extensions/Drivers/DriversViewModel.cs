using WinProvision.Platform.Localization;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Extensions.Drivers;

/// <summary>Um dispositivo: atualização oferecida (<see cref="Update"/>) ou driver instalado (<see cref="Installed"/>).</summary>
public sealed class DriverRow : ExtensionItemViewModel
{
    private const string Symbols = ExtensionPageViewModelBase.IconRoot + "Icons/Symbols/";

    public DriverRow(WindowsUpdateItem update)
    {
        Update = update;
        var (name, icon) = Category(update.DriverClass);
        Title = update.Title;
        Subtitle = Join(" • ", name, update.Size > 0
            ? string.Create(CultureInfo.CurrentCulture, $"{update.Size / 1048576d:0.#} MB")
            : null);
        Icon = icon.Length > 0 ? Symbols + icon : "";
        ProviderIconId = icon.Length > 0 ? null : ProviderIcons.Gpu;
        Hint = Join(" • ", update.DeviceName,
            update.InstalledVersion is { Length: > 0 } version ? string.Format(Localizer.T("installed {0}"), version) : null,
            update.DriverDate is { Length: > 0 } date ? string.Format(Localizer.T("new from {0}"), date) : null,
            update.RebootBehavior == UpdateRebootBehavior.NeverReboots ? null : Localizer.T("may require restart"));
        ShowSelection = true;
        IsSelected = !update.Optional;
        StatusText = update.Optional ? Localizer.T("Optional") : Localizer.T("Recommended");
        StatusTone = update.Optional ? StatusBadgeSeverity.Warning : StatusBadgeSeverity.Info;
        ActionLabel = Localizer.T("Update");
    }

    public DriverRow(InstalledDriver installed)
    {
        Installed = installed;
        var (name, icon) = Category(installed.DriverClass);
        Title = Join(" - ", installed.Manufacturer, installed.DriverClass, installed.Version);
        Subtitle = Join(" • ", name, installed.DeviceName, Localizer.T("Installed"));
        Hint = installed.DeviceName;
        Icon = icon.Length > 0 ? Symbols + icon : "";
        ProviderIconId = icon.Length > 0 ? null : ProviderIcons.Gpu;
        ShowSelection = true;
        StatusText = Localizer.T("Updated");
        StatusTone = StatusBadgeSeverity.Success;
        ActionLabel = Localizer.T("Revert");
    }

    public WindowsUpdateItem? Update { get; }

    public InstalledDriver? Installed { get; }

    public string Hint { get; }

    public void Report(string status, StatusBadgeSeverity tone)
    {
        StatusTone = tone;
        StatusText = status;
    }

    private static string Join(string separator, params string?[] parts) =>
        string.Join(separator, parts.Where(part => !string.IsNullOrWhiteSpace(part)));

    private static (string Name, string Icon) Category(string driverClass) => driverClass.ToUpperInvariant() switch
    {
        "DISPLAY" => (Localizer.T("Graphics card"), ""),
        "MEDIA" or "AUDIOENDPOINT" or "AUDIOPROCESSINGOBJECT" => (Localizer.T("Audio"), "driver_audio_24.svg"),
        "NET" => (Localizer.T("Network"), "driver_network_24.svg"),
        "BLUETOOTH" => (Localizer.T("Bluetooth"), "driver_network_24.svg"),
        "SYSTEM" => (Localizer.T("Chipset"), "driver_chip_24.svg"),
        "PROCESSOR" => (Localizer.T("Processor"), "driver_chip_24.svg"),
        "FIRMWARE" => ("Firmware", "driver_chip_24.svg"),
        "HDC" or "SCSIADAPTER" or "DISKDRIVE" => (Localizer.T("Storage"), "hard_drive_24_regular.svg"),
        "MONITOR" => ("Monitor", "phone_desktop_24_regular.svg"),
        _ => (driverClass.Length > 0 ? driverClass : Localizer.T("Device"), "driver_chip_24.svg"),
    };
}

/// <summary>Página Drivers. Nada é consultado até o usuário pedir.</summary>
public sealed partial class DriversViewModel : ExtensionPageViewModelBase
{
    private readonly IDriverUpdatesExtension _extension;
    private readonly Func<string, string, string, Task<bool>> _confirm;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _rowAction;
    private readonly ExtensionAction _cancelAction;
    private readonly ExtensionAction _installAction;
    private readonly ExtensionAction _rollbackAction;
    private List<DriverRow> _rows = [];
    private CancellationTokenSource? _scan;

    public DriversViewModel(IDriverUpdatesExtension extension, Func<string, string, string, Task<bool>> confirm)
    {
        _extension = extension ?? throw new ArgumentNullException(nameof(extension));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        Title = Localizer.T("Drivers");
        SearchPlaceholder = Localizer.T("Search drivers");
        Summary = Localizer.T("Click Check drivers to query Windows Update.");
        _rowAction = new AsyncRelayCommand<ExtensionItemViewModel>(RunRowAsync, _ => !IsBusy);
        _cancelAction = new(Localizer.T("Cancel"), CancelCommand) { IsVisible = false };
        _installAction = new(Localizer.T("Update selected items"), InstallCommand, IsPrimary: true,
            icon: IconRoot + "Icons/Symbols/arrow_download_20_regular.svg");
        _rollbackAction = new(Localizer.T("Revert selected"), RollbackSelectedCommand) { IsVisible = false };
        Actions.Add(_cancelAction);
        Actions.Add(new("Verificar drivers", ScanCommand, icon: IconRoot + "Icons/Symbols/arrow_sync_20_regular.svg"));
        Actions.Add(_rollbackAction);
        Actions.Add(_installAction);
        AddFilters(
            new(Localizer.T("Available filter"), row => row is DriverRow { Update: not null }),
            new(Localizer.T("Optional items"), row => row is DriverRow { Update.Optional: true }),
            new(Localizer.T("All")));
    }

    /// <summary>Texto do cartão de resumo.</summary>
    [ObservableProperty] private string _summary = "";

    /// <summary>Acende o ponto verde depois de uma verificação.</summary>
    [ObservableProperty] private bool _isScanned;

    private bool CanRun => !IsBusy;

    private bool CanInstall => !IsBusy && _rows.Any(row => row.IsSelected && row.Update is not null);

    private bool CanRollback => !IsBusy && _rows.Any(row => row.IsSelected && row.Installed is not null);

    private bool CanCancel => IsBusy && _scan is not null;

    protected override void OnBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        RollbackSelectedCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        _rowAction.NotifyCanExecuteChanged();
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
            var installedTask = _extension.ListInstalledAsync(scan.Token);
            var offeredTask = _extension.ScanAsync(scan.Token);
            var installed = await installedTask;
            var offered = await offeredTask;
            if (offered.Value is not { } found)
            {
                StatusMessage = offered.Message ?? Localizer.T("Could not check Windows Update.");
                return;
            }

            var devices = installed.Value ?? [];
            var pending = found.Updates.Select(u => u.DeviceName).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            _rows =
            [
                .. found.Updates.Select(u => new DriverRow(u)),
                .. devices.Where(d => !pending.Contains(d.DeviceName)).Select(d => new DriverRow(d)),
            ];
            foreach (var row in _rows)
            {
                row.ItemActionCommand = _rowAction;
                row.PropertyChanged += OnRowChanged;
            }

            SetItems(_rows);
            IsScanned = true;
            var updates = found.Updates.Count switch
            {
                0 => Localizer.T("No updates available"),
                1 => Localizer.T("1 update available"),
                var count => string.Format(Localizer.T("{0} updates available"), count),
            };
            Summary = string.Format(Localizer.T("{0} • {1}"), updates, devices.Count == 1 ? Localizer.T("1 device") : string.Format(Localizer.T("{0} devices"), devices.Count));
            StatusMessage = installed.Value is null ? installed.Message ?? Localizer.T("Could not list the installed drivers.")
                : found.RebootPending ? Localizer.T("A restart is pending in Windows.") : "";
            UpdateSelectionLabel();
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
            UpdateSelectionLabel();
    }

    private void UpdateSelectionLabel()
    {
        var selected = _rows.Count(row => row.IsSelected && row.Update is not null);
        _installAction.Label = selected == 0 ? Localizer.T("Update selected items") : string.Format(Localizer.T("Update selected items ({0})"), selected);
        InstallCommand.NotifyCanExecuteChanged();

        var installed = _rows.Count(row => row.IsSelected && row.Installed is not null);
        _rollbackAction.Label = string.Format(Localizer.T("Revert selected ({0})"), installed);
        _rollbackAction.IsVisible = installed > 0;
        RollbackSelectedCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private Task InstallAsync() => InstallAsync([.. _rows.Where(row => row.IsSelected && row.Update is not null)]);

    [RelayCommand(CanExecute = nameof(CanRollback))]
    private Task RollbackSelectedAsync() =>
        RollbackAsync([.. _rows.Where(row => row.IsSelected && row.Installed is not null)]);

    private Task RunRowAsync(ExtensionItemViewModel? item) => item switch
    {
        DriverRow { Update: not null } row => InstallAsync([row]),
        DriverRow { Installed: not null } row => RollbackAsync([row]),
        _ => Task.CompletedTask,
    };

    private async Task RollbackAsync(List<DriverRow> rows)
    {
        if (rows.Count == 0)
            return;

        var names = string.Join("\n", rows.Select(row => row.Installed!.DeviceName));
        if (!await _confirm(Localizer.T("Revert driver"),
                Localizer.T("Go back to the previous driver version?") + "\n\n" + names + "\n\n" + Localizer.T("Devices may stop for a few moments."),
                Localizer.T("Revert")))
            return;

        IsBusy = true;
        var done = 0;
        var reboot = false;
        var failure = "";
        try
        {
            foreach (var row in rows)
            {
                row.ShowProgress = true;
                StatusMessage = string.Format(Localizer.T("Reverting {0}…"), row.Installed!.DeviceName);
                var result = await _extension.RollbackAsync(row.Installed.InstanceId);
                row.ShowProgress = false;
                if (!result.IsSuccess)
                {
                    row.Report(Localizer.T("Not reverted"), StatusBadgeSeverity.Error);
                    failure = $"{row.Installed.DeviceName}: {result.Message ?? Localizer.T("Could not revert the driver.")}";
                    continue;
                }

                done++;
                reboot |= result.Value;
                row.Report(result.Value ? "Revertido — reiniciar" : Localizer.T("Reverted"), StatusBadgeSeverity.Success);
                row.IsSelected = false;
            }

            var summary = rows.Count == 1 ? failure : string.Format(Localizer.T("{0} of {1} reverted. {2}"), done, rows.Count, failure).TrimEnd();
            StatusMessage = reboot ? (summary + " " + Localizer.T("Restart the computer to finish.")).TrimStart() : summary;
        }
        finally
        {
            foreach (var row in rows)
                row.ShowProgress = false;
            IsBusy = false;
        }
    }

    private async Task InstallAsync(List<DriverRow> selected)
    {
        if (selected.Count == 0)
            return;

        IsBusy = true;
        StatusMessage = string.Format(Localizer.T("Installing {0} driver(s). Do not turn off the computer."), selected.Count);
        foreach (var row in selected)
        {
            row.Report(Localizer.T("Installing…"), StatusBadgeSeverity.Info);
            row.ShowProgress = true;
        }

        try
        {
            var result = await _extension.InstallAsync([.. selected.Select(row => row.Update!.Id)]);
            if (result.Value is not { } report)
            {
                foreach (var row in selected)
                    row.Report(Localizer.T("Not installed"), StatusBadgeSeverity.Error);
                StatusMessage = result.Message ?? Localizer.T("Installation failed.");
                return;
            }

            foreach (var row in selected)
            {
                var one = report.Results.FirstOrDefault(r => r.Id.Equals(row.Update!.Id, StringComparison.OrdinalIgnoreCase));
                row.Report(Describe(one), one?.Succeeded == true ? StatusBadgeSeverity.Success : StatusBadgeSeverity.Error);
                if (one?.Succeeded == true)
                    row.IsSelected = false;
            }

            var done = report.Results.Count(r => r.Succeeded);
            StatusMessage = string.Format(Localizer.T("{0} of {1} driver(s) installed."), done, selected.Count)
                + (report.RebootRequired ? " " + Localizer.T("Restart the computer to finish.") : "");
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
        { Succeeded: true, RebootRequired: true } => Localizer.T("Installed — restart"),
        { Succeeded: true } => Localizer.T("Installed"),
        { ResultCode: WindowsUpdateResultCode.NotFound } => Localizer.T("No longer offered"),
        { ResultCode: WindowsUpdateResultCode.RequiresLicense } => Localizer.T("Requires accepting the licence in Windows Update"),
        { ResultCode: WindowsUpdateResultCode.DownloadFailed } => string.Format(Localizer.T("Download failed (0x{0:X8})"), result.HResult),
        _ => string.Format(Localizer.T("Failed (0x{0:X8})"), result.HResult),
    };
}
