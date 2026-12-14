using System.ComponentModel;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Core.Tools;

namespace WinProvision.Providers.Chocolatey.Interop;

/// <summary>Outcome of one <c>choco</c> invocation. A non-zero exit code is data here, not an operation failure.</summary>
public sealed record ChocolateyCommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>Failure envelope for a non-zero exit code, naming the operation.</summary>
    public OperationResult Failure(string operation) =>
        OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    /// <summary>Typed failure envelope for a non-zero exit code.</summary>
    public OperationResult<T> FailureFor<T>(string operation) =>
        OperationResults.Fail<T>(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    private string FailureMessage(string operation) => $"'choco {operation}' terminou com código {ExitCode}.";
}

/// <summary>
/// Low-level transport to Chocolatey: locates <c>choco.exe</c>, resolves the verified <c>gsudo</c> elevator from
/// <c>Tools/</c> and runs processes out-of-process with streaming output through the shared <see cref="IProcessRunner"/>.
/// Knows nothing about bootstrap policy or package operations.
/// </summary>
public sealed class ChocolateyClient
{
    public const string ExecutableName = "choco.exe";
    public const string GsudoToolName = "gsudo";

    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromMinutes(15);

    private readonly IProcessRunner _processRunner;
    private readonly IToolLocator _tools;
    private readonly IChocolateyFileProbe _files;

    public ChocolateyClient(IProcessRunner processRunner, IToolLocator tools, IChocolateyFileProbe files)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>Full path of <c>choco.exe</c> under the Chocolatey install folder, or null when it is not installed.</summary>
    public string? ResolveChocoExecutable()
    {
        var candidate = Path.Combine(_files.InstallDirectory, "bin", ExecutableName);
        return _files.FileExists(candidate) ? candidate : null;
    }

    /// <summary>Verified <c>gsudo</c> elevator from <c>Tools/</c>, used only in an interactive session.</summary>
    public Task<OperationResult<ToolLocation>> ResolveGsudoAsync(CancellationToken cancellationToken = default) =>
        _tools.ResolveAsync(GsudoToolName, cancellationToken);

    /// <summary>Runs <c>choco.exe</c> with the given arguments, streaming each output line through <paramref name="onOutput"/>.</summary>
    public async Task<OperationResult<ChocolateyCommandResult>> RunChocoAsync(
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        CancellationToken cancellationToken = default)
    {
        var executable = ResolveChocoExecutable();
        if (executable is null)
            return OperationResults.Fail<ChocolateyCommandResult>(
                OperationErrorCode.ProviderUnavailable,
                "choco.exe não está instalado; execute ProvisionAsync primeiro.");

        return await RunProcessAsync(executable, arguments, onOutput, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs an arbitrary process through the shared runner and maps its outcome. Used for <c>choco.exe</c>, the gsudo
    /// elevator and the bootstrap script, so every child process shares the same streaming and timeout rules.
    /// </summary>
    public async Task<OperationResult<ChocolateyCommandResult>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        IReadOnlyDictionary<string, string>? environmentVariables = null,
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
                    Timeout: DefaultCommandTimeout,
                    EnvironmentVariables: environmentVariables,
                    OnStandardOutput: onOutput,
                    OnStandardError: onOutput),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return OperationResults.Fail<ChocolateyCommandResult>(OperationErrorCode.ProcessLaunchFailed, ex.Message);
        }

        if (run.TimedOut)
            return OperationResults.Fail<ChocolateyCommandResult>(
                OperationErrorCode.Timeout,
                $"Tempo esgotado executando '{Path.GetFileName(fileName)}'.");

        return OperationResults.Ok(new ChocolateyCommandResult(run.ExitCode, run.StandardOutput, run.StandardError));
    }
}
