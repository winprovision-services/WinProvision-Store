using System.ComponentModel;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;

namespace WinProvision.Providers.Chocolatey.Interop;

/// <summary>Outcome of one <c>choco</c> invocation. A non-zero exit code is data here, not an operation failure.</summary>
public sealed record ChocolateyCommandResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>
    /// Para listagens: com os códigos de saída estendidos ligados, o choco sai com 2 quando há atualizações
    /// ou quando nada foi encontrado, e isso não é falha (regra portada do UniGetUI).
    /// </summary>
    public bool ListingSucceeded => ExitCode is 0 or 2;

    /// <summary>Failure envelope for a non-zero exit code, naming the operation.</summary>
    public OperationResult Failure(string operation) =>
        OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    /// <summary>Typed failure envelope for a non-zero exit code.</summary>
    public OperationResult<T> FailureFor<T>(string operation) =>
        OperationResults.Fail<T>(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    private string FailureMessage(string operation) => $"'choco {operation}' terminou com código {ExitCode}.";
}

/// <summary>
/// Low-level transport to Chocolatey: locates <c>choco.exe</c> and runs processes out-of-process with streaming output
/// through the shared <see cref="IProcessRunner"/>. Elevation is decided by <c>IElevationService</c>, not here.
/// Knows nothing about bootstrap policy or package operations.
/// </summary>
public sealed class ChocolateyClient
{
    public const string ExecutableName = "choco.exe";

    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromMinutes(15);

    /// <summary>Limite de instalar, atualizar e desinstalar: matar um instalador no meio deixa a máquina quebrada.</summary>
    public static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(2);

    private readonly IProcessRunner _processRunner;
    private readonly IChocolateyFileProbe _files;

    public ChocolateyClient(IProcessRunner processRunner, IChocolateyFileProbe files)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>Full path of a signed <c>choco.exe</c> under the Chocolatey install folder, or null when there is none.</summary>
    public string? ResolveChocoExecutable()
    {
        // Caminho escolhido pelo usuário só vale se também tiver a assinatura da Chocolatey Software.
        if (CustomExecutable?.Invoke() is { } custom && _files.FileExists(custom) && _files.IsTrustedExecutable(custom))
            return custom;

        return _files.FileExists(CandidatePath) && _files.IsTrustedExecutable(CandidatePath) ? CandidatePath : null;
    }

    /// <summary>Caminho personalizado do <c>choco.exe</c> (Direitos de administrador); nulo ou ausente usa o padrão.</summary>
    public Func<string?>? CustomExecutable { get; set; }

    /// <summary>True when a <c>choco.exe</c> exists but its signature does not prove it is the official one.</summary>
    public bool HasUntrustedExecutable() =>
        _files.FileExists(CandidatePath) && !_files.IsTrustedExecutable(CandidatePath);

    private string CandidatePath => Path.Combine(_files.InstallDirectory, "bin", ExecutableName);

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
    public Task<OperationResult<ChocolateyCommandResult>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput = null,
        IReadOnlyDictionary<string, string>? environmentVariables = null,
        CancellationToken cancellationToken = default) =>
        RunProcessAsync(fileName, arguments, onOutput, environmentVariables, null, cancellationToken);

    public async Task<OperationResult<ChocolateyCommandResult>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput,
        IReadOnlyDictionary<string, string>? environmentVariables,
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
