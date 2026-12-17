using System.ComponentModel;
using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;

namespace WinProvision.Engine.Base.PowerShell;

public sealed record PowerShellRun(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Succeeded => ExitCode == 0;

    /// <summary>Failure envelope carrying the last error line PowerShell printed.</summary>
    public OperationResult<T> FailureFor<T>(string operation) =>
        OperationResults.Fail<T>(OperationErrorCode.ProcessNonZeroExit, FailureMessage(operation), ExitCode);

    public string FailureMessage(string operation)
    {
        var detail = StandardError.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return $"'{operation}' terminou com código {ExitCode}." + (detail is null ? string.Empty : $" {detail}");
    }
}

/// <summary>
/// Transport to one PowerShell edition: locates its executable and runs scripts through the shared
/// <see cref="IProcessRunner"/>. Scripts travel as <c>-EncodedCommand</c>, so no shell re-parses them.
/// </summary>
public abstract class PowerShellHost
{
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan InstallTimeout = TimeSpan.FromHours(1);

    private readonly IProcessRunner _runner;

    protected PowerShellHost(IProcessRunner runner) => _runner = runner ?? throw new ArgumentNullException(nameof(runner));

    /// <summary>Full path of the edition's executable, or null when it is not installed.</summary>
    public abstract string? ResolveExecutable();

    /// <summary>Caminho personalizado (Direitos de administrador). Só vale com assinatura da Microsoft: o executável pode rodar elevado.</summary>
    public Func<string?>? CustomExecutable { get; set; }

    protected string? ResolveCustomExecutable() =>
        CustomExecutable?.Invoke() is { } custom
        && File.Exists(custom)
        && WinProvision.Core.Security.AuthenticodeVerifier.IsSignedBy(custom, "Microsoft Corporation")
            ? custom
            : null;

    /// <summary>Edition-specific environment fixes, run before every script.</summary>
    protected virtual string Prologue => string.Empty;

    /// <summary>Arguments that run <paramref name="script"/>: terminating errors become exit code 1.</summary>
    public IReadOnlyList<string> BuildArguments(string script)
    {
        var full = "$ProgressPreference='SilentlyContinue'; $ErrorActionPreference='Stop'; "
            + "try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch {}; "
            + Prologue
            + "try { " + script + " } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }; exit 0";
        return ["-NoLogo", "-NoProfile", "-NonInteractive", "-OutputFormat", "Text", "-ExecutionPolicy", "Bypass",
            "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(full))];
    }

    public async Task<OperationResult<PowerShellRun>> RunAsync(string script, CancellationToken cancellationToken = default)
    {
        if (ResolveExecutable() is not { } executable)
            return OperationResults.Fail<PowerShellRun>(OperationErrorCode.ProviderUnavailable,
                "O PowerShell não está instalado; execute o bootstrap primeiro.");

        return await RunProcessAsync(executable, BuildArguments(script), null, CommandTimeout, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<PowerShellRun>> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        Action<string>? onOutput,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ProcessRunResult run;
        try
        {
            run = await _runner.RunAsync(
                new ProcessRunOptions(fileName, arguments, Timeout: timeout, OnStandardOutput: onOutput, OnStandardError: onOutput),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return OperationResults.Fail<PowerShellRun>(OperationErrorCode.ProcessLaunchFailed, ex.Message);
        }

        if (run.TimedOut)
            return OperationResults.Fail<PowerShellRun>(OperationErrorCode.Timeout, $"Tempo esgotado executando '{Path.GetFileName(fileName)}'.");

        return OperationResults.Ok(new PowerShellRun(run.ExitCode, run.StandardOutput, run.StandardError));
    }
}
