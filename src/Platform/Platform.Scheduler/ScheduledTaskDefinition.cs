using System.Globalization;
using System.Xml.Linq;
using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>
/// Gera a definição XML do Task Scheduler (<c>schtasks /Create /XML</c>). Função pura: não toca o sistema, por isso
/// é testável. A tarefa executa <c>winprovision schedule run &lt;tarefa&gt; --background</c> no contexto do usuário,
/// sem privilégio elevado, em pasta própria <c>\WinProvision\</c>.
/// </summary>
public static class ScheduledTaskDefinition
{
    public const string Folder = @"\WinProvision\";

    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    /// <summary>Caminho completo da tarefa no Task Scheduler, por exemplo <c>\WinProvision\CheckUpdates</c>.</summary>
    public static string TaskPath(MaintenanceTaskKind kind) => Folder + MaintenanceTaskNames.Name(kind);

    /// <summary>Argumentos passados ao executável quando o Task Scheduler dispara a tarefa.</summary>
    public static string Arguments(MaintenanceTaskKind kind) =>
        $"schedule run {MaintenanceTaskNames.Name(kind)} --background";

    /// <summary>Monta o documento da tarefa. <paramref name="executablePath"/> é o caminho absoluto do <c>winprovision.exe</c>.</summary>
    public static XDocument Build(MaintenanceTaskKind kind, int intervalHours, string executablePath, DateTimeOffset startBoundary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!MaintenanceScheduleStore.IsValidInterval(intervalHours))
            throw new ArgumentOutOfRangeException(nameof(intervalHours), intervalHours, "o intervalo deve ficar entre 1 e 720 horas.");

        var workingDirectory = System.IO.Path.GetDirectoryName(executablePath) ?? string.Empty;
        var start = startBoundary.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

        return new XDocument(
            new XElement(TaskNs + "Task",
                new XAttribute("version", "1.4"),
                new XElement(TaskNs + "RegistrationInfo",
                    new XElement(TaskNs + "Description",
                        $"WinProvision: manutenção {MaintenanceTaskNames.Name(kind)} em segundo plano (EcoQoS).")),
                new XElement(TaskNs + "Triggers",
                    new XElement(TaskNs + "TimeTrigger",
                        new XElement(TaskNs + "Repetition",
                            new XElement(TaskNs + "Interval", $"PT{intervalHours.ToString(CultureInfo.InvariantCulture)}H")),
                        new XElement(TaskNs + "StartBoundary", start),
                        new XElement(TaskNs + "Enabled", "true"))),
                new XElement(TaskNs + "Principals",
                    new XElement(TaskNs + "Principal",
                        new XAttribute("id", "Author"),
                        new XElement(TaskNs + "LogonType", "InteractiveToken"),
                        new XElement(TaskNs + "RunLevel", "LeastPrivilege"))),
                new XElement(TaskNs + "Settings",
                    new XElement(TaskNs + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(TaskNs + "DisallowStartIfOnBatteries", "false"),
                    new XElement(TaskNs + "StopIfGoingOnBatteries", "false"),
                    new XElement(TaskNs + "StartWhenAvailable", "true"),
                    new XElement(TaskNs + "Enabled", "true"),
                    new XElement(TaskNs + "Hidden", "true"),
                    new XElement(TaskNs + "ExecutionTimeLimit", "PT2H")),
                new XElement(TaskNs + "Actions",
                    new XAttribute("Context", "Author"),
                    new XElement(TaskNs + "Exec",
                        new XElement(TaskNs + "Command", executablePath),
                        new XElement(TaskNs + "Arguments", Arguments(kind)),
                        new XElement(TaskNs + "WorkingDirectory", workingDirectory)))));
    }
}
