using WinProvision.Core.Diagnostics;

namespace WinProvision.Core.Process;

/// <summary>Registra cada processo de um gerenciador (executável, argumentos, saída e código de retorno).</summary>
public sealed class LoggingProcessRunner(IProcessRunner inner, AppendLogWriter writer, string module) : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var task = new ManagerTaskLog(writer, module,
            $"Executando \"{options.FileName}\" {string.Join(' ', options.Arguments)}");
        var logged = options with
        {
            OnStandardOutput = line => { task.Output(line); options.OnStandardOutput?.Invoke(line); },
            OnStandardError = line => { task.Error(line); options.OnStandardError?.Invoke(line); },
        };

        var success = false;
        var summary = "Interrompido antes do fim";
        try
        {
            var result = await inner.RunAsync(logged, cancellationToken).ConfigureAwait(false);
            success = !result.TimedOut && result.ExitCode == 0;
            summary = result.TimedOut
                ? "Tempo limite excedido"
                : $"Código de retorno: {result.ExitCode} (0x{(uint)result.ExitCode:X})";
            return result;
        }
        finally
        {
            task.Close(success, summary);
        }
    }
}
