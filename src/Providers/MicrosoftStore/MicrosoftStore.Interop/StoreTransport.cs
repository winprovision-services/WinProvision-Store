using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;

namespace WinProvision.Providers.MicrosoftStore.Interop;

/// <summary>Outcome of one <c>store.exe</c> invocation. A non-zero exit code is data here, not an operation failure.</summary>
public sealed record StoreCommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>
    /// The first line that <c>store.exe</c> prints as <c>Error: ...</c>. The Store CLI can report a failure with exit code 0,
    /// so the orchestrator must check this as well as <see cref="Succeeded"/>.
    /// </summary>
    public string? ErrorLine
    {
        get
        {
            foreach (string line in StandardOutput.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
                    return trimmed["Error:".Length..].Trim();
            }

            return null;
        }
    }

    /// <summary>Failure envelope for a non-zero exit code, naming the operation.</summary>
    public OperationResult<T> FailureFor<T>(string operation) =>
        OperationResults.Fail<T>(OperationErrorCode.ProcessNonZeroExit, $"'store {operation}' terminou com código {ExitCode}.", ExitCode);
}

/// <summary>File-system facts the Store specialists need. Abstracted so health logic is testable without a real Store.</summary>
public interface IStoreFileProbe
{
    /// <summary>Folder that hosts the <c>store.exe</c> alias for the current user.</summary>
    string WindowsAppsDirectory { get; }

    /// <summary>The system directory (<c>System32</c>), where <c>wsreset.exe</c> lives.</summary>
    string SystemDirectory { get; }

    bool FileExists(string path);
}

/// <summary>Default implementation backed by the real file system.</summary>
public sealed class SystemStoreFileProbe : IStoreFileProbe
{
    public string WindowsAppsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");

    public string SystemDirectory => Environment.SystemDirectory;

    public bool FileExists(string path) => File.Exists(path);
}

/// <summary>
/// Low-level transport to the Microsoft Store: locates <c>store.exe</c> and <c>wsreset.exe</c> and runs them out of process
/// with streaming output. It knows nothing about bootstrap policy or package operations.
/// </summary>
public sealed class StoreClient
{
    public const string StoreExecutableName = "store.exe";
    public const string WsResetExecutableName = "wsreset.exe";

    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Limite de instalar e atualizar, que dependem do tamanho do app e da rede.</summary>
    public static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(2);

    private readonly IProcessRunner _processRunner;
    private readonly IStoreFileProbe _files;

    public StoreClient(IProcessRunner processRunner, IStoreFileProbe files)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>Full path of the user's <c>store.exe</c> alias, or null when it is not registered for this user.</summary>
    public string? ResolveStoreExecutable()
    {
        var candidate = Path.Combine(_files.WindowsAppsDirectory, StoreExecutableName);
        return _files.FileExists(candidate) ? candidate : null;
    }

    /// <summary>Full path of <c>wsreset.exe</c>, which reinstalls the Store for the current user.</summary>
    public string ResolveWsResetExecutable() => Path.Combine(_files.SystemDirectory, WsResetExecutableName);

    /// <summary>Runs <c>store.exe</c> with the given arguments, streaming each output line through <paramref name="onOutput"/>.</summary>
    public Task<OperationResult<StoreCommandResult>> RunStoreAsync(
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        CancellationToken cancellationToken = default) =>
        RunStoreAsync(arguments, onOutput, null, cancellationToken);

    public async Task<OperationResult<StoreCommandResult>> RunStoreAsync(
        IReadOnlyList<string> arguments,
        Action<string>? onOutput,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var executable = ResolveStoreExecutable();
        if (executable is null)
            return OperationResults.Fail<StoreCommandResult>(OperationErrorCode.ProviderUnavailable, "store.exe não está registrado para este usuário.");

        return await RunProcessAsync(executable, arguments, onOutput, timeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs an arbitrary process through the shared <see cref="IProcessRunner"/> and maps its outcome. Every child
    /// process goes through the same streaming and timeout rules.
    /// </summary>
    public async Task<OperationResult<StoreCommandResult>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        ProcessRunResult run;
        try
        {
            run = await _processRunner.RunAsync(
                new ProcessRunOptions(
                    fileName,
                    arguments,
                    Timeout: timeout ?? DefaultCommandTimeout,
                    OnStandardOutput: onOutput,
                    OnStandardError: onOutput,
                    // "store updates" termina perguntando "[y/n]"; sem stdin fechado, no app sem console ele espera até o timeout (UniGetUI faz o mesmo).
                    CloseStandardInput: true),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return OperationResults.Fail<StoreCommandResult>(OperationErrorCode.ProcessLaunchFailed, ex.Message);
        }

        if (run.TimedOut)
            return OperationResults.Fail<StoreCommandResult>(OperationErrorCode.Timeout, $"Tempo esgotado executando '{Path.GetFileName(fileName)}'.");

        return OperationResults.Ok(new StoreCommandResult(run.ExitCode, run.StandardOutput, run.StandardError));
    }
}
