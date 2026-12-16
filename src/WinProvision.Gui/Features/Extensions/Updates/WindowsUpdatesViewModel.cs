using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.Extensions.Updates;

/// <summary>Uma linha das extensões Windows Update e Drivers.</summary>
public sealed class WindowsUpdateRow : ExtensionItemViewModel
{
    public WindowsUpdateRow(WindowsUpdateItem item)
    {
        Item = item;
        Title = item.Title;
        Subtitle = Describe(item);
        ShowSelection = true;
        IsSelected = !item.Optional;
        Status = item.Optional ? "Opcional" : "";
    }

    public WindowsUpdateItem Item { get; }

    public string Status
    {
        get => StatusText;
        set
        {
            StatusTone = value.StartsWith("Instalada", StringComparison.Ordinal) ? StatusBadgeSeverity.Success
                : value.StartsWith("Falh", StringComparison.Ordinal) || value == "Não instalada" ? StatusBadgeSeverity.Error
                : StatusBadgeSeverity.Info;
            StatusText = value;
            ShowProgress = value == "Instalando…";
        }
    }

    private static string Describe(WindowsUpdateItem item)
    {
        List<string> parts = [];
        void Add(string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                parts.Add(value);
        }

        Add(item.DeviceName);
        Add(item.DriverClass);
        Add(item.InstalledVersion is { Length: > 0 } version ? $"instalado {version}" : null);
        Add(item.DriverDate is { Length: > 0 } date ? $"novo de {date}" : null);
        Add(item.Kb);
        Add(item.Severity);
        Add(item.Size > 0 ? string.Create(CultureInfo.CurrentCulture, $"{item.Size / 1048576d:0.#} MB") : null);
        Add(item.RebootBehavior == UpdateRebootBehavior.NeverReboots ? null : "pode exigir reinício");
        return string.Join(" · ", parts);
    }
}

/// <summary>Página comum às extensões baseadas no Windows Update Agent. Nada é consultado até o usuário pedir.</summary>
public sealed partial class WindowsUpdatesViewModel : ExtensionPageViewModelBase
{
    private readonly IWindowsUpdateExtension _extension;
    private CancellationTokenSource? _scan;

    public WindowsUpdatesViewModel(IWindowsUpdateExtension extension, string title, string description)
    {
        _extension = extension ?? throw new ArgumentNullException(nameof(extension));
        Title = title;
        Detail = description;
        SearchPlaceholder = "Pesquisar atualizações";
        StatusMessage = "Clique em \"Verificar\" para consultar o Windows Update.";
        Actions.Add(new("Cancelar", CancelCommand));
        Actions.Add(new("Instalar selecionadas", InstallCommand));
        Actions.Add(new("Verificar", ScanCommand, IsPrimary: true));
        AddFilters(
            new("Todas"),
            new("Recomendadas", row => row is WindowsUpdateRow { Item.Optional: false }),
            new("Opcionais", row => row is WindowsUpdateRow { Item.Optional: true }));
        _installOne = new AsyncRelayCommand<ExtensionItemViewModel>(InstallOneAsync, _ => !IsBusy);
    }

    private readonly AsyncRelayCommand<ExtensionItemViewModel> _installOne;

    protected override void OnBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        _installOne.NotifyCanExecuteChanged();
    }

    private Task InstallOneAsync(ExtensionItemViewModel? item) =>
        item is WindowsUpdateRow row ? InstallAsync([row]) : Task.CompletedTask;

    public ObservableCollection<WindowsUpdateRow> Rows { get; } = [];

    private bool CanRun => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ScanAsync()
    {
        using var scan = new CancellationTokenSource();
        _scan = scan;
        IsBusy = true;
        StatusMessage = "Consultando o Windows Update (pode levar alguns minutos)…";
        try
        {
            var result = await _extension.ScanAsync(scan.Token);
            if (result.Value is not { } found)
            {
                StatusMessage = result.Message ?? "Falha ao consultar o Windows Update.";
                return;
            }

            Rows.Clear();
            foreach (var item in found.Updates)
                Rows.Add(new WindowsUpdateRow(item)
                {
                    Icon = IconRoot + "Icons/fluent/mcp/arrow_sync_20_regular.svg",
                    ActionLabel = "Instalar",
                    ItemActionCommand = _installOne,
                });
            SetItems(Rows);

            var summary = Rows.Count == 0 ? "Nenhuma atualização pendente." : $"{Rows.Count} atualização(ões) disponível(is).";
            StatusMessage = found.RebootPending ? summary + " Há um reinício pendente no Windows." : summary;
        }
        finally
        {
            _scan = null;
            IsBusy = false;
        }
    }

    private bool CanCancel => IsBusy && _scan is not null;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _scan?.Cancel();

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task InstallAsync() => InstallAsync([.. Rows.Where(row => row.IsSelected)]);

    private async Task InstallAsync(List<WindowsUpdateRow> selected)
    {
        if (selected.Count == 0)
        {
            StatusMessage = "Marque ao menos uma atualização.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"Instalando {selected.Count} atualização(ões). Não desligue o computador.";
        foreach (var row in selected)
            row.Status = "Instalando…";
        try
        {
            var result = await _extension.InstallAsync([.. selected.Select(row => row.Item.Id)]);
            if (result.Value is not { } report)
            {
                foreach (var row in selected)
                    row.Status = "Não instalada";
                StatusMessage = result.Message ?? "Falha na instalação.";
                return;
            }

            foreach (var row in selected)
            {
                var one = report.Results.FirstOrDefault(r => r.Id.Equals(row.Item.Id, StringComparison.OrdinalIgnoreCase));
                row.Status = Describe(one);
                if (one?.Succeeded == true)
                    row.IsSelected = false;
            }

            var done = report.Results.Count(r => r.Succeeded);
            StatusMessage = $"{done} de {selected.Count} instalada(s)."
                + (report.RebootRequired ? " Reinicie o computador para concluir." : "");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string Describe(WindowsUpdateItemResult? result) => result switch
    {
        null => "Sem resultado",
        { Succeeded: true, RebootRequired: true } => "Instalada — reiniciar",
        { Succeeded: true } => "Instalada",
        { ResultCode: WindowsUpdateResultCode.NotFound } => "Não é mais oferecida",
        { ResultCode: WindowsUpdateResultCode.RequiresLicense } => "Exige aceitar a licença no Windows Update",
        { ResultCode: WindowsUpdateResultCode.DownloadFailed } => $"Falha no download (0x{result.HResult:X8})",
        _ => $"Falhou (0x{result.HResult:X8})",
    };
}
