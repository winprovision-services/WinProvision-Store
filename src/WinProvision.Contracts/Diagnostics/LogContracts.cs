namespace WinProvision.Contracts.Diagnostics;

/// <summary>Severidade de uma linha de log, em ordem crescente (o filtro mínimo compara por esta ordem).</summary>
public enum LogSeverity
{
    Debug = 0,
    Info = 1,
    Warning = 2,
    Error = 3,
}

/// <summary>
/// Fontes de log conhecidas. Cada uma é um arquivo <c>&lt;fonte&gt;.log</c> (e rotações <c>.1</c>, <c>.2</c>…)
/// em <c>%ProgramData%\WinProvision\Logs</c>.
/// </summary>
public static class LogSources
{
    public const string SetupComplete = "setup-complete";
    public const string FirstLogon = "first-logon";
    public const string Interactive = "interactive";
    public const string Scheduler = "scheduler";

    /// <summary>Log do aplicativo gráfico.</summary>
    public const string App = "app";

    /// <summary>Um log por gerenciador (o nome coincide com o id do provedor) e um para os downloads.</summary>
    public const string WinGet = "winget";
    public const string MicrosoftStore = "msstore";
    public const string Chocolatey = "chocolatey";
    public const string WindowsPowerShell = "winps";
    public const string PowerShell7 = "pwsh";
    public const string Download = "download";

    public static IReadOnlyList<string> Known { get; } =
        [App, Interactive, SetupComplete, FirstLogon, Scheduler, WinGet, MicrosoftStore, Chocolatey, WindowsPowerShell, PowerShell7, Download];
}

/// <summary>
/// Uma linha lida de um log. <see cref="Timestamp"/>, <see cref="Severity"/> e <see cref="Module"/> são nulos ou vazios
/// quando a linha não segue o formato estruturado (ex.: continuação de texto livre).
/// </summary>
public sealed record LogEntry(
    string Source,
    DateTimeOffset? Timestamp,
    LogSeverity? Severity,
    string Module,
    string Message);

/// <summary>Situação de uma fonte: se existe e quanto ocupa no disco (somando as rotações).</summary>
public sealed record LogSourceInfo(string Source, bool Exists, long Bytes, int RotatedFiles);

/// <summary>Consulta de leitura. <see cref="Source"/> nulo lê todas as fontes; <see cref="Lines"/> é o número máximo de linhas devolvidas.</summary>
public sealed record LogQuery(string? Source, LogSeverity? MinimumSeverity, int Lines);
