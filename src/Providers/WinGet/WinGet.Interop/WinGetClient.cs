using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;

namespace WinProvision.Providers.WinGet.Interop;

/// <summary>Outcome of one WinGet CLI invocation. A non-zero exit code is data here, not an operation failure.</summary>
public sealed record WinGetCommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>Human-readable name of the exit code (e.g. <c>APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND</c>), or null.</summary>
    public string? KnownCodeName => WinGetReturnCodes.Describe(ExitCode);

    /// <summary>True when WinGet reports an empty result set (no applications or matches), which is not a failure.</summary>
    public bool IsNoResults => ExitCode == unchecked((int)(uint)WinGetHResult.NoApplicationsFound);

    /// <summary>True when WinGet reports that the requested manifest or package does not exist.</summary>
    public bool IsNotFound => ExitCode == unchecked((int)(uint)WinGetHResult.NoManifestFound);

    /// <summary>Failure envelope for a non-zero exit code, naming the operation and the official WinGet code.</summary>
    public OperationResult Failure(string operation) =>
        OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    /// <summary>Typed failure envelope for a non-zero exit code.</summary>
    public OperationResult<T> FailureFor<T>(string operation) =>
        OperationResults.Fail<T>(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    private string FailureMessage(string operation)
    {
        var name = KnownCodeName is { } known ? $" ({known})" : string.Empty;
        return $"'winget {operation}' terminou com código {ExitCode}{name}.";
    }
}

/// <summary>
/// Low-level transport to WinGet: locates <c>winget.exe</c>, resolves the portable <c>pinget.exe</c> and the
/// <c>winrtact.dll</c> COM activator from <c>Tools/</c>, and runs CLI commands out-of-process with streaming output.
/// Knows nothing about bootstrap policy or package operations.
/// </summary>
public sealed class WinGetClient
{
    public const string WinGetExecutableName = "winget.exe";
    public const string PingetToolName = "pinget";
    public const string WinRtActivatorToolName = "winget-interop";

    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Limite de instalar, baixar e reparar: matar um instalador no meio deixa a máquina quebrada.</summary>
    public static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(2);

    private readonly IProcessRunner _processRunner;
    private readonly IToolLocator _tools;
    private readonly IWinGetFileProbe _files;

    public WinGetClient(IProcessRunner processRunner, IToolLocator tools, IWinGetFileProbe files)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>Full path of the user's <c>winget.exe</c> alias, or null when it is not registered for this user.</summary>
    public string? ResolveWinGetExecutable()
    {
        var candidate = Path.Combine(_files.WindowsAppsDirectory, WinGetExecutableName);
        return _files.FileExists(candidate) ? candidate : null;
    }

    /// <summary>Verified portable WinGet client (works under <c>NT AUTHORITY\SYSTEM</c>, where the MSIX alias is unavailable).</summary>
    public Task<OperationResult<ToolLocation>> ResolvePingetAsync(CancellationToken cancellationToken = default) =>
        _tools.ResolveAsync(PingetToolName, cancellationToken);

    /// <summary>Verified <c>winrtact.dll</c> used for manual COM activation of WinGet.</summary>
    public Task<OperationResult<ToolLocation>> ResolveWinRtActivatorAsync(CancellationToken cancellationToken = default) =>
        _tools.ResolveAsync(WinRtActivatorToolName, cancellationToken);

    /// <summary>Runs <c>winget source list</c> without interactive prompts.</summary>
    public Task<OperationResult<WinGetCommandResult>> ListSourcesAsync(CancellationToken cancellationToken = default) =>
        RunWinGetAsync(["source", "list", "--disable-interactivity"], null, cancellationToken);

    /// <summary>Runs <c>winget source reset --force</c> without interactive prompts.</summary>
    public Task<OperationResult<WinGetCommandResult>> ResetSourcesAsync(CancellationToken cancellationToken = default) =>
        RunWinGetAsync(["source", "reset", "--force", "--disable-interactivity"], null, cancellationToken);

    /// <summary>
    /// Runs <c>winget.exe</c> with the given arguments. Stdout/stderr are streamed line by line through
    /// <paramref name="onOutput"/>; the exit code is returned as data for the caller to interpret.
    /// </summary>
    public async Task<OperationResult<WinGetCommandResult>> RunWinGetAsync(
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var executable = ResolveWinGetExecutable();
        if (executable is null)
            return OperationResults.Fail<WinGetCommandResult>(OperationErrorCode.ProviderUnavailable, "winget.exe não está registrado para este usuário.");

        return await RunProcessAsync(executable, arguments, onOutput, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs an arbitrary verified process through the shared <see cref="IProcessRunner"/> and maps its outcome.
    /// Used by the Bootstrap for the repair script, so every child process goes through the same streaming and timeout rules.
    /// </summary>
    public Task<OperationResult<WinGetCommandResult>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        CancellationToken cancellationToken = default) =>
        RunProcessAsync(fileName, arguments, onOutput, null, cancellationToken);

    public async Task<OperationResult<WinGetCommandResult>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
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
                    OnStandardError: onOutput),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return OperationResults.Fail<WinGetCommandResult>(OperationErrorCode.ProcessLaunchFailed, ex.Message);
        }

        if (run.TimedOut)
            return OperationResults.Fail<WinGetCommandResult>(OperationErrorCode.Timeout, $"Tempo esgotado executando '{Path.GetFileName(fileName)}'.");

        return OperationResults.Ok(new WinGetCommandResult(run.ExitCode, run.StandardOutput, run.StandardError));
    }
}
