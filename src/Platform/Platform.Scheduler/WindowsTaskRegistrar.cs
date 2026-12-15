using System.ComponentModel;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Core.Process;

namespace WinProvision.Platform.Scheduler;

/// <summary>
/// Registra, consulta e remove tarefas com <c>schtasks.exe</c> (incluído no Windows), via <see cref="IProcessRunner"/>.
/// Não usa COM nem reflexão, o que mantém a compatibilidade com NativeAOT. A definição vai em XML UTF-16 temporário.
/// </summary>
public sealed class WindowsTaskRegistrar(IProcessRunner processRunner)
{
    private const string SchtasksExe = "schtasks.exe";
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(60);

    public async Task<OperationResult> RegisterAsync(XDocument definition, MaintenanceTaskKind kind, CancellationToken cancellationToken)
    {
        var xmlPath = Path.Combine(Path.GetTempPath(), $"winprovision-task-{Guid.NewGuid():N}.xml");
        try
        {
            WriteUtf16(definition, xmlPath);
            var run = await RunAsync(["/Create", "/TN", ScheduledTaskDefinition.TaskPath(kind), "/XML", xmlPath, "/F"], cancellationToken)
                .ConfigureAwait(false);
            return run.ExitCode == 0
                ? OperationResult.Ok()
                : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, $"schtasks /Create falhou ({run.ExitCode}): {Summary(run)}", run.ExitCode);
        }
        catch (Win32Exception ex)
        {
            return OperationResult.Fail(OperationErrorCode.ProcessLaunchFailed, $"não foi possível executar schtasks: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"não foi possível gravar a definição da tarefa: {ex.Message}");
        }
        finally
        {
            TryDelete(xmlPath);
        }
    }

    /// <summary>Verdadeiro quando <c>schtasks /Query</c> encontra a tarefa. Falha ao executar o processo lança exceção.</summary>
    public async Task<bool> ExistsAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken)
    {
        var run = await RunAsync(["/Query", "/TN", ScheduledTaskDefinition.TaskPath(kind)], cancellationToken).ConfigureAwait(false);
        return run.ExitCode == 0;
    }

    public async Task<OperationResult> RemoveAsync(MaintenanceTaskKind kind, CancellationToken cancellationToken)
    {
        var run = await RunAsync(["/Delete", "/TN", ScheduledTaskDefinition.TaskPath(kind), "/F"], cancellationToken).ConfigureAwait(false);
        return run.ExitCode == 0
            ? OperationResult.Ok()
            : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, $"schtasks /Delete falhou ({run.ExitCode}): {Summary(run)}", run.ExitCode);
    }

    private Task<ProcessRunResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        processRunner.RunAsync(new ProcessRunOptions(SchtasksExe, arguments, Timeout: CommandTimeout), cancellationToken);

    /// <summary>Grava o XML em UTF-16, o formato que o <c>schtasks /XML</c> documenta.</summary>
    private static void WriteUtf16(XDocument definition, string path)
    {
        using var stream = File.Create(path);
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = Encoding.Unicode, Indent = false });
        definition.Save(writer);
    }

    private static string Summary(ProcessRunResult run)
    {
        var text = string.IsNullOrWhiteSpace(run.StandardError) ? run.StandardOutput : run.StandardError;
        return text.Trim().Length <= 200 ? text.Trim() : text.Trim()[..200];
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // Arquivo temporário sem uso posterior: falha ao apagar não invalida o registro.
        }
    }
}
