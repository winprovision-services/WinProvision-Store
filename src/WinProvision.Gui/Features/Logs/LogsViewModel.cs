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
            "Relatório do doctor indisponível na GUI. Execute 'winprovision doctor' na CLI para o detalhe completo."));

        Sources =
        [
            new LogSourceChoice(null, "Todas as fontes"),
            .. LogSources.Known.Select(source => new LogSourceChoice(source, Label(source))),
        ];
        Levels =
        [
            new LogLevelChoice(null, "Todos os níveis"),
            new LogLevelChoice(LogSeverity.Warning, "Aviso e acima"),
            new LogLevelChoice(LogSeverity.Error, "Somente erros"),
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
        LogSources.Interactive => "Linha de comando",
        LogSources.SetupComplete => "SetupComplete",
        LogSources.FirstLogon => "Primeiro logon",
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
    private string _statusMessage = "Carregue os logs para visualizar.";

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
                StatusMessage = result.Message ?? "Falha ao ler os logs.";
                return;
            }

            foreach (var entry in result.Value)
                Entries.Add(entry);

            StatusMessage = Entries.Count == 0
                ? "Nenhuma linha encontrada para o filtro atual."
                : $"{Entries.Count} linha(s) carregada(s).";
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
            StatusMessage = "Informe o caminho do pacote .zip.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _exporter.ExportAsync(ExportPath.Trim(), _doctorReport, cancellationToken);
            StatusMessage = result.IsSuccess && result.Value is not null
                ? $"Pacote gerado em {result.Value.Path} ({result.Value.LogFiles} arquivo(s) de log, {result.Value.ToolFiles} item(ns) de Tools)."
                : result.Message ?? "Falha ao gerar o pacote de diagnóstico.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
