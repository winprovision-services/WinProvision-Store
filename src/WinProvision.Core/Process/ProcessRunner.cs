using System.Diagnostics;
using System.Text;

namespace WinProvision.Core.Process;

/// <summary>
/// Default AOT-compatible process runner with streaming output, timeout, and cancellation support.
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <summary>Teto por fluxo (docs/03): o streaming entrega tudo; o resultado guarda só o final da saída.</summary>
    internal const int MaxBufferedChars = 4 * 1024 * 1024;

    public async Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.FileName);

        using var process = new System.Diagnostics.Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = options.FileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = options.CloseStandardInput,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (!string.IsNullOrWhiteSpace(options.WorkingDirectory))
            process.StartInfo.WorkingDirectory = options.WorkingDirectory;

        foreach (var arg in options.Arguments)
            process.StartInfo.ArgumentList.Add(arg);

        if (options.EnvironmentVariables is not null)
        {
            foreach (var (key, value) in options.EnvironmentVariables)
                process.StartInfo.Environment[key] = value;
        }

        var stdout = new BoundedTextBuffer(MaxBufferedChars);
        var stderr = new BoundedTextBuffer(MaxBufferedChars);
        var stdoutClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) { stdoutClosed.TrySetResult(); return; }
            stdout.AppendLine(e.Data);
            options.OnStandardOutput?.Invoke(e.Data);
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) { stderrClosed.TrySetResult(); return; }
            stderr.AppendLine(e.Data);
            options.OnStandardError?.Invoke(e.Data);
        };

        if (!process.Start())
            throw new InvalidOperationException($"Failed to start process '{options.FileName}'.");

        if (options.CloseStandardInput)
            process.StandardInput.Close();

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = options.Timeout is { } timeout
            ? new CancellationTokenSource(timeout)
            : new CancellationTokenSource();
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            TryKillTree(process);
        }
        catch (OperationCanceledException)
        {
            TryKillTree(process);
            throw;
        }

        await Task.WhenAll(stdoutClosed.Task, stderrClosed.Task).ConfigureAwait(false);

        return new ProcessRunResult(
            process.ExitCode,
            stdout.ToString(),
            stderr.ToString(),
            timedOut);
    }

    private static void TryKillTree(System.Diagnostics.Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // Best-effort cleanup when terminating timed-out or cancelled child processes.
        }
    }
}
