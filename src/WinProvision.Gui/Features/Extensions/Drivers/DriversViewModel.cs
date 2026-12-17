using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.Extensions.Drivers;

/// <summary>Um dispositivo: atualização oferecida (<see cref="Update"/>) ou driver instalado (<see cref="Installed"/>).</summary>
public sealed class DriverRow : ExtensionItemViewModel
{
    private const string Symbols = ExtensionPageViewModelBase.IconRoot + "Symbols/";

    public DriverRow(WindowsUpdateItem update)
    {
        Update = update;
        var (name, icon) = Category(update.DriverClass);
        Title = update.Title;
        Subtitle = Join(" • ", name, update.Size > 0
            ? string.Create(CultureInfo.CurrentCulture, $"{update.Size / 1048576d:0.#} MB")
            : null);
        Icon = Symbols + icon;
        Hint = Join(" • ", update.DeviceName,
            update.InstalledVersion is { Length: > 0 } version ? $"instalado {version}" : null,
            update.DriverDate is { Length: > 0 } date ? $"novo de {date}" : null,
            update.RebootBehavior == UpdateRebootBehavior.NeverReboots ? null : "pode exigir reinício");
        ShowSelection = true;
        IsSelected = !update.Optional;
        StatusText = update.Optional ? "Opcional" : "Recomendado";
        StatusTone = update.Optional ? StatusBadgeSeverity.Warning : StatusBadgeSeverity.Info;
        ActionLabel = "Atualizar";
    }

    public DriverRow(InstalledDriver installed)
    {
        Installed = installed;
        var (name, icon) = Category(installed.DriverClass);
        Title = Join(" - ", installed.Manufacturer, installed.DriverClass, installed.Version);
        Subtitle = Join(" • ", name, installed.DeviceName, "Instalado");
        Hint = installed.DeviceName;
        Icon = Symbols + icon;
        ShowSelection = true;
        StatusText = "Atualizado";
        StatusTone = StatusBadgeSeverity.Success;
        ActionLabel = "Reverter";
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
        "DISPLAY" => ("Placa de vídeo", "driver_gpu_24.svg"),
        "MEDIA" or "AUDIOENDPOINT" or "AUDIOPROCESSINGOBJECT" => ("Áudio", "driver_audio_24.svg"),
        "NET" => ("Rede", "driver_network_24.svg"),
        "BLUETOOTH" => ("Bluetooth", "driver_network_24.svg"),
        "SYSTEM" => ("Chipset", "driver_chip_24.svg"),
        "PROCESSOR" => ("Processador", "driver_chip_24.svg"),
        "FIRMWARE" => ("Firmware", "driver_chip_24.svg"),
        "HDC" or "SCSIADAPTER" or "DISKDRIVE" => ("Armazenamento", "hard_drive_24_regular.svg"),
        "MONITOR" => ("Monitor", "phone_desktop_24_regular.svg"),
        _ => (driverClass.Length > 0 ? driverClass : "Dispositivo", "driver_chip_24.svg"),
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
        Title = "Drivers";
        SearchPlaceholder = "Pesquisar drivers";
        Summary = "Clique em \"Verificar drivers\" para consultar o Windows Update.";
        _rowAction = new AsyncRelayCommand<ExtensionItemViewModel>(RunRowAsync, _ => !IsBusy);
        _cancelAction = new("Cancelar", CancelCommand) { IsVisible = false };
        _installAction = new("Atualizar selecionados", InstallCommand, IsPrimary: true,
            icon: IconRoot + "Symbols/arrow_download_20_regular.svg");
        _rollbackAction = new("Reverter selecionados", RollbackSelectedCommand) { IsVisible = false };
        Actions.Add(_cancelAction);
        Actions.Add(new("Verificar drivers", ScanCommand, icon: IconRoot + "Symbols/arrow_sync_20_regular.svg"));
        Actions.Add(_rollbackAction);
        Actions.Add(_installAction);
        AddFilters(
            new("Disponíveis", row => row is DriverRow { Update: not null }),
            new("Opcionais", row => row is DriverRow { Update.Optional: true }),
            new("Todos"));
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
        StatusMessage = "Consultando o Windows Update (pode levar alguns minutos)…";
        try
        {
            var installedTask = _extension.ListInstalledAsync(scan.Token);
            var offeredTask = _extension.ScanAsync(scan.Token);
            var installed = await installedTask;
            var offered = await offeredTask;
            if (offered.Value is not { } found)
            {
                StatusMessage = offered.Message ?? "Falha ao consultar o Windows Update.";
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
                0 => "Nenhuma atualização disponível",
                1 => "1 atualização disponível",
                var count => $"{count} atualizações disponíveis",
            };
            Summary = $"{updates} • {devices.Count} {(devices.Count == 1 ? "dispositivo" : "dispositivos")}";
            StatusMessage = installed.Value is null ? installed.Message ?? "Não foi possível listar os drivers instalados."
                : found.RebootPending ? "Há um reinício pendente no Windows." : "";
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
        _installAction.Label = selected == 0 ? "Atualizar selecionados" : $"Atualizar selecionados ({selected})";
        InstallCommand.NotifyCanExecuteChanged();

        var installed = _rows.Count(row => row.IsSelected && row.Installed is not null);
        _rollbackAction.Label = $"Reverter selecionados ({installed})";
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
        if (!await _confirm("Reverter driver",
                $"Voltar para a versão anterior do driver?\n\n{names}\n\nOs dispositivos podem parar por alguns instantes.",
                "Reverter"))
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
                StatusMessage = $"Revertendo {row.Installed!.DeviceName}…";
                var result = await _extension.RollbackAsync(row.Installed.InstanceId);
                row.ShowProgress = false;
                if (!result.IsSuccess)
                {
                    row.Report("Não revertido", StatusBadgeSeverity.Error);
                    failure = $"{row.Installed.DeviceName}: {result.Message ?? "Falha ao reverter o driver."}";
                    continue;
                }

                done++;
                reboot |= result.Value;
                row.Report(result.Value ? "Revertido — reiniciar" : "Revertido", StatusBadgeSeverity.Success);
                row.IsSelected = false;
            }

            var summary = rows.Count == 1 ? failure : $"{done} de {rows.Count} revertido(s). {failure}".TrimEnd();
            StatusMessage = reboot ? $"{summary} Reinicie o computador para concluir.".TrimStart() : summary;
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
        StatusMessage = $"Instalando {selected.Count} driver(s). Não desligue o computador.";
        foreach (var row in selected)
        {
            row.Report("Instalando…", StatusBadgeSeverity.Info);
            row.ShowProgress = true;
        }

        try
        {
            var result = await _extension.InstallAsync([.. selected.Select(row => row.Update!.Id)]);
            if (result.Value is not { } report)
            {
                foreach (var row in selected)
                    row.Report("Não instalado", StatusBadgeSeverity.Error);
                StatusMessage = result.Message ?? "Falha na instalação.";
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
            StatusMessage = $"{done} de {selected.Count} instalado(s)."
                + (report.RebootRequired ? " Reinicie o computador para concluir." : "");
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
        null => "Sem resultado",
        { Succeeded: true, RebootRequired: true } => "Instalado — reiniciar",
        { Succeeded: true } => "Instalado",
        { ResultCode: WindowsUpdateResultCode.NotFound } => "Não é mais oferecido",
        { ResultCode: WindowsUpdateResultCode.RequiresLicense } => "Exige aceitar a licença no Windows Update",
        { ResultCode: WindowsUpdateResultCode.DownloadFailed } => $"Falha no download (0x{result.HResult:X8})",
        _ => $"Falhou (0x{result.HResult:X8})",
    };
}
