using System.Security.Principal;
using System.Text.Json;
using WinProvision.Adapters.WinGet.Cli.Process;
using WinProvision.Adapters.WinGet.Com;
using WinProvision.Modules.WinGet.Cli;
using WinProvision.Modules.WinGet.Com;
using WinProvision.Orchestration.Packages.Fallback;
using WinProvision.Orchestration.Packages.Selection;
using WinProvision.Packages.Contracts;

if (args is ["--host-diagnostics"])
{
    bool compatible = WinProvision.WinGet.Host.WindowsCompatibility.Verify(out int error);
    Console.WriteLine($"WINPROVISION_HOST pid={Environment.ProcessId} verifyVersionInfo={compatible} win32={error}");
    return compatible ? 0 : 6;
}

using WindowsIdentity identity = WindowsIdentity.GetCurrent();
if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
{
    Console.Error.WriteLine("Use uma sessão sem elevação. A ativação COM elevada retornou 0x80040154.");
    return 2;
}

string? source = null;
string? version = null;
string? scope = null;
string? architecture = null;
string? installerType = null;
bool server = false;
var positional = new List<string>();
bool sourceSpecified = false;
for (int index = 0; index < args.Length; index++)
{
    if (args[index] == "--com-server") server = true;
    else if (args[index] == "--source")
    {
        if (sourceSpecified || ++index == args.Length || args[index].StartsWith('-'))
            return Usage();
        sourceSpecified = true;
        source = string.IsNullOrWhiteSpace(args[index]) ? null : args[index];
    }
    else if (args[index] is "--version" or "--scope" or "--architecture" or "--installer-type")
    {
        string flag = args[index];
        if (++index == args.Length || string.IsNullOrWhiteSpace(args[index]) || args[index].StartsWith('-'))
            return Usage();
        if (flag == "--version") version = args[index];
        else if (flag == "--architecture") architecture = args[index];
        else if (flag == "--installer-type") installerType = args[index];
        else if (args[index] is "user" or "machine" or "user-or-unknown" or "machine-or-unknown") scope = args[index];
        else return Usage();
    }
    else
    {
        positional.Add(args[index]);
    }
}
args = positional.ToArray();

if (args.Length is < 2 or > 4 || string.IsNullOrWhiteSpace(args[1]))
    return Usage();

string mode = args.Length >= 3 ? args[2].ToLowerInvariant() : "com";
string command = args[0].ToLowerInvariant();
string id = args[1];
if (mode is not ("com" or "cli" or "auto") || id.StartsWith('-') || id.Any(char.IsControl))
    return Usage();

PackageOperation? operation = command switch
{
    "installer" or "version-info" when mode == "com" => PackageOperation.Show,
    "install" => PackageOperation.Install,
    "uninstall" => PackageOperation.Uninstall,
    "upgrade" => PackageOperation.Upgrade,
    "present" or "absent" => PackageOperation.List,
    _ => null
};
if (operation is null)
    return Usage();

var request = PackageSourceSelection.Resolve(new PackageOperationRequest(operation.Value, PackageId: id, Source: source, Version: version,
    Action: command switch { "installer" => "installer", "version-info" => "version-info", _ => null }));
string logPath = Path.GetFullPath(args.Length == 4 ? args[3] : $"instalacao-{DateTime.Now:yyyy-MM-dd-HHmmssfff}.log");
using var logger = new ConsoleLog(logPath);
logger.Write($"Log {logPath}");
logger.Write($"Ação={command} pacote={id} rota={mode} fonte={request.Source ?? "não especificada"}");

bool mutation = operation is PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall;
if (mutation)
{
    logger.Write($"Confirma {command} de {id} | rota={mode} | fonte={request.Source ?? "padrão"} | escopo={scope ?? "padrão"} | versão={request.Version ?? "padrão"}? (S/N)");
    if (!string.Equals(Console.ReadLine()?.Trim(), "S", StringComparison.OrdinalIgnoreCase))
    {
        logger.Write("Cancelado pelo usuário.");
        return 2;
    }
    logger.Write("Confirmado pelo usuário.");
}

using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancel = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancel;
try
{
    async Task<PackageOperationResult> RunAsync(string route)
    {
        IPackageModule module = route == "com"
            ? new WinGetComModule(server ? new WinGetOutOfProcessComApiAdapter() : new WinGetInProcessComApiAdapter())
            : new WinGetCliModule(new WinGetProcessAdapter());
        logger.Write($"Executando rota={route}");
        var options = new List<PackageOption>();
        if (route == "cli") options.Add(new("exact", "true"));
        if (scope is not null && request.Operation is PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Show)
            options.Add(new("scope", route == "com" ? scope switch
            {
                "machine" => "System",
                "user-or-unknown" => "UserOrUnknown",
                "machine-or-unknown" => "SystemOrUnknown",
                _ => scope
            } : scope));
        if (architecture is not null) options.Add(new("architecture", architecture));
        if (installerType is not null) options.Add(new("installer-type", installerType));
        if (command == "version-info" && request.Version is not null) options.Add(new("version", request.Version));
        PackageOperationResult result = await module.ExecuteAsync(request with { Options = options }, logger, cancellation.Token);
        logger.Write($"rota={route} categoria={result.Category} iniciada={result.OperationStarted} " +
            $"bruto={FormatCode(result.RawCode)} hresult={FormatCode(result.ExtendedRawCode ?? HResultOnly(result.RawCode))} " +
            $"instalador={FormatCode(result.InstallerRawCode)} reinício={result.RebootRequired?.ToString() ?? "n/d"}");
        if (!string.IsNullOrWhiteSpace(result.StandardError))
            logger.Write(result.StandardError.Trim());
        if (result.Category == PackageResultCategory.AmbiguousMatch && result.StructuredData is { } candidates)
            logger.Write($"Candidatos={candidates.GetRawText()}");
        return result;
    }

    string route = mode == "cli" ? "cli" : "com";
    PackageOperationResult result = await RunAsync(route);
    PackageOperationEffect effect = mutation ? PackageOperationEffect.ChangesState : PackageOperationEffect.ReadOnly;
    bool fallback = new PackageFallbackPolicy().CanContinue(mode == "auto", effect, result);
    if (fallback)
    {
        route = "cli";
        result = await RunAsync(route);
    }

    if (mutation)
    {
        logger.Write($"Final rota={route} categoria={result.Category} fallback={(fallback ? "sim" : "não")}");
        return result.Category == PackageResultCategory.Success ? 0 : 1;
    }

    if (operation == PackageOperation.Show)
    {
        logger.Write(result.StructuredData?.GetRawText() ?? result.Category.ToString());
        return result.Category == PackageResultCategory.Success ? 0 : 1;
    }

    bool? present = InstalledState(route, id, result);
    if (result.StructuredData is { } rows)
        logger.Write($"Itens={rows.GetRawText()}");
    string state = present switch { true => "presente", false => "ausente", null => "indeterminado" };
    logger.Write($"Final rota={route} estado={state} categoria={result.Category} fallback={(fallback ? "sim" : "não")}");
    return present == (command == "present") ? 0 : 1;
}
catch (OperationCanceledException)
{
    logger.Write("Operação cancelada.");
    return 2;
}
catch (Exception ex)
{
    logger.Write(ex.ToString());
    return 1;
}
finally
{
    Console.CancelKeyPress -= cancel;
}

static bool? InstalledState(string route, string id, PackageOperationResult result)
{
    if (route == "cli" && result.Category == PackageResultCategory.PackageNotFound)
        return false;
    if (result.Category != PackageResultCategory.Success)
        return null;
    if (route == "cli")
        return true; // list --id <id> --exact exits with PackageNotFound when no row matches.
    if (result.StructuredData is not { ValueKind: JsonValueKind.Array } rows)
        return null;
    return rows.EnumerateArray().Any(row => row.TryGetProperty("Id", out JsonElement candidate)
        && candidate.ValueKind == JsonValueKind.String
        && string.Equals(candidate.GetString(), id, StringComparison.OrdinalIgnoreCase));
}

static RawResultCode? HResultOnly(RawResultCode? code) => code?.Domain == RawResultDomain.HResult ? code : null;

static string FormatCode(RawResultCode? code) => code is null
    ? "n/d"
    : $"{code.Domain}:0x{unchecked((uint)code.Value):X8} {code.Symbol}".TrimEnd();

static int Usage()
{
    Console.Error.WriteLine("Uso: <install|uninstall|upgrade|present|absent|installer|version-info> <ID> [com|cli|auto] [arquivo.log] [--source fonte] [--version versão] [--scope user|machine|user-or-unknown|machine-or-unknown] [--architecture architecture] [--installer-type type] [--com-server]");
    return 2;
}

internal sealed class ConsoleLog(string path) : IDisposable, IProgress<PackageProgress>
{
    private readonly StreamWriter _writer = new(path, append: true) { AutoFlush = true };
    private readonly object _gate = new();
    private bool _disposed;

    public void Write(string message)
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            Console.WriteLine(message);
            _writer.WriteLine($"[{DateTimeOffset.Now:O}] {message}");
        }
    }

    public void Report(PackageProgress value) =>
        Write($"Progresso fase={value.Phase} unidades={value.CompletedUnits}/{value.TotalUnits} percentual={value.Percentage:F1} {value.RawMessage}");

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _writer.Dispose();
        }
    }
}
