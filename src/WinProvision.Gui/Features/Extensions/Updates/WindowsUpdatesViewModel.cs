using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;

namespace WinProvision.Gui.Features.Extensions.Updates;

/// <summary>Uma linha das extensões Windows Update e Drivers.</summary>
public sealed partial class WindowsUpdateRow(WindowsUpdateItem item) : ObservableObject
{
    public WindowsUpdateItem Item { get; } = item;

    public string Title => Item.Title;

    public string Details { get; } = Describe(item);

    [ObservableProperty]
    private bool _isSelected = !item.Optional;

    [ObservableProperty]
    private string _status = item.Optional ? "Opcional" : "";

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
public sealed partial class WindowsUpdatesViewModel : ObservableObject
{
    private readonly IWindowsUpdateExtension _extension;
    private CancellationTokenSource? _scan;

    public WindowsUpdatesViewModel(IWindowsUpdateExtension extension, string title, string description)
    {
        _extension = extension ?? throw new ArgumentNullException(nameof(extension));
        Title = title;
        Description = description;
    }

    public string Title { get; }

    public string Description { get; }

    public ObservableCollection<WindowsUpdateRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "Clique em \"Verificar\" para consultar o Windows Update.";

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
                Rows.Add(new WindowsUpdateRow(item));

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
    private async Task InstallAsync()
    {
        var selected = Rows.Where(row => row.IsSelected).ToList();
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
