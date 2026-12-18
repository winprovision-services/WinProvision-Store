using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Diagnostics;

namespace WinProvision.Gui.Features.Logs;

/// <summary>Filtro de fonte da tela de logs. <see cref="Source"/> nulo significa todas as fontes.</summary>
public sealed record LogSourceChoice(string? Source, string Label);

/// <summary>Filtro de severidade mínima. <see cref="Minimum"/> nulo significa todas as linhas.</summary>
public sealed record LogLevelChoice(LogSeverity? Minimum, string Label);

/// <summary>
/// Tela Logs (BLOCO-34): visualização filtrada por fonte e nível (<see cref="ILogReader"/>, leitura em streaming) e
/// exportação do pacote de diagnóstico <c>.zip</c> (<see cref="IDiagnosticsExporter"/>). Nunca apaga logs nesta tela.
/// </summary>
public sealed partial class LogsViewModel : ObservableObject
{
    /// <summary>Linhas exibidas por consulta; o leitor limita a 1000 (<c>LogReaderService.MaxLines</c>).</summary>
    public const int DefaultLines = 200;

    private readonly ILogReader _reader;
    private readonly IDiagnosticsExporter _exporter;
    private readonly Func<CancellationToken, Task<string>> _doctorReport;
    private bool _loaded;

    /// <param name="reader">Leitor de logs já composto.</param>
    /// <param name="exporter">Exportador do pacote de diagnóstico.</param>
    /// <param name="doctorReport">Relatório do <c>doctor</c> incluído no pacote. Padrão: aviso de indisponível na GUI.</param>
    public LogsViewModel(
        ILogReader reader,
        IDiagnosticsExporter exporter,
        Func<CancellationToken, Task<string>>? doctorReport = null)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
        _doctorReport = doctorReport ?? (_ => Task.FromResult(
            Localizer.T("The doctor report is unavailable in the GUI. Run 'winprovision doctor' in the CLI for the full details.")));

        Sources =
        [
            new LogSourceChoice(null, Localizer.T("All sources (logs)")),
            .. LogSources.Known.Select(source => new LogSourceChoice(source, Label(source))),
        ];
        Levels =
        [
            new LogLevelChoice(null, Localizer.T("All levels")),
            new LogLevelChoice(LogSeverity.Warning, Localizer.T("Warning and above")),
            new LogLevelChoice(LogSeverity.Error, Localizer.T("Errors only")),
        ];

        SelectedSource = Sources[0];
        SelectedLevel = Levels[0];
        ExportPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "WinProvision-diagnostico.zip");

        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(), () => !IsBusy);
        ExportCommand = new AsyncRelayCommand(() => ExportAsync(), () => !IsBusy);
    }

    private static string Label(string source) => source switch
    {
        LogSources.App => "Aplicativo",
        LogSources.Interactive => Localizer.T("Command line"),
        LogSources.SetupComplete => "SetupComplete",
        LogSources.FirstLogon => Localizer.T("First logon"),
        LogSources.Scheduler => "Agendador",
        LogSources.WinGet => "Gerenciador: WinGet",
        LogSources.MicrosoftStore => "Gerenciador: Microsoft Store",
        LogSources.Chocolatey => "Gerenciador: Chocolatey",
        LogSources.WindowsPowerShell => "Gerenciador: PowerShell 5.x",
        LogSources.PowerShell7 => "Gerenciador: PowerShell 7.x",
        LogSources.Download => "Downloads",
        _ => source,
    };

    public IReadOnlyList<LogSourceChoice> Sources { get; }

    public IReadOnlyList<LogLevelChoice> Levels { get; }

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand ExportCommand { get; }

    [ObservableProperty]
    private LogSourceChoice _selectedSource;

    [ObservableProperty]
    private LogLevelChoice _selectedLevel;

    [ObservableProperty]
    private string _exportPath;

    [ObservableProperty]
    private string _statusMessage = Localizer.T("Load the logs to view them.");

    [ObservableProperty]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value)
    {
        RefreshCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Carrega só na primeira abertura da tela; depois o usuário usa "Atualizar".</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
            return;

        _loaded = true;
        await RefreshAsync();
    }

    /// <summary>Lê as últimas linhas da fonte e nível selecionados.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        try
        {
            var query = new LogQuery(SelectedSource.Source, SelectedLevel.Minimum, DefaultLines);
            var result = await _reader.TailAsync(query, cancellationToken);
            Entries.Clear();

            if (!result.IsSuccess || result.Value is null)
            {
                StatusMessage = result.Message ?? Localizer.T("Failed to read the logs.");
                return;
            }

            foreach (var entry in result.Value)
                Entries.Add(entry);

            StatusMessage = Entries.Count == 0
                ? Localizer.T("No line found for the current filter.")
                : string.Format(Localizer.T("{0} line(s) loaded."), Entries.Count);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Gera o <c>.zip</c> de diagnóstico no caminho informado. Caminho vazio vira mensagem, sem exceção.</summary>
    public async Task ExportAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ExportPath))
        {
            StatusMessage = Localizer.T("Enter the path of the .zip package.");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _exporter.ExportAsync(ExportPath.Trim(), _doctorReport, cancellationToken);
            StatusMessage = result.IsSuccess && result.Value is not null
                ? string.Format(Localizer.T("Package generated at {0} ({1} log file(s), {2} Tools item(s))."), result.Value.Path, result.Value.LogFiles, result.Value.ToolFiles)
                : result.Message ?? Localizer.T("Failed to generate the diagnostic package.");
        }
        finally
        {
            IsBusy = false;
        }
    }
}
