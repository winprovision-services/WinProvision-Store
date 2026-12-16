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
    public static XDocument Build(MaintenanceTaskKind kind, int intervalHours, string executablePath, DateTimeOffset startBoundary) =>
        Build(kind, new ScheduleSpec(IntervalHours: intervalHours), executablePath, startBoundary);

    /// <summary>Monta o documento a partir do horário completo. Semanal sem dias não tem gatilho e é recusado.</summary>
    public static XDocument Build(MaintenanceTaskKind kind, ScheduleSpec schedule, string executablePath, DateTimeOffset startBoundary)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        var intervalHours = schedule.IntervalHours;
        if (!MaintenanceScheduleStore.IsValidInterval(intervalHours))
            throw new ArgumentOutOfRangeException(nameof(schedule), intervalHours, "o intervalo deve ficar entre 1 e 720 horas.");

        if (schedule.NeverRuns)
            throw new ArgumentException("o agendamento semanal precisa de ao menos um dia.", nameof(schedule));

        var workingDirectory = System.IO.Path.GetDirectoryName(executablePath) ?? string.Empty;
        var start = startBoundary.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

        XElement trigger;
        if (schedule.Frequency == ScheduleFrequency.Interval)
        {
            trigger = new XElement(TaskNs + "TimeTrigger",
                new XElement(TaskNs + "Repetition",
                    new XElement(TaskNs + "Interval", $"PT{intervalHours.ToString(CultureInfo.InvariantCulture)}H")),
                new XElement(TaskNs + "StartBoundary", start),
                new XElement(TaskNs + "Enabled", "true"));
        }
        else
        {
            var at = startBoundary.Date.AddMinutes(schedule.StartMinutes).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
            var recurrence = schedule.Frequency == ScheduleFrequency.Daily
                ? new XElement(TaskNs + "ScheduleByDay", new XElement(TaskNs + "DaysInterval", "1"))
                : new XElement(TaskNs + "ScheduleByWeek",
                    new XElement(TaskNs + "DaysOfWeek",
                        Enum.GetValues<DayOfWeek>().Where(schedule.HasDay).Select(day => new XElement(TaskNs + day.ToString()))),
                    new XElement(TaskNs + "WeeksInterval", "1"));
            trigger = new XElement(TaskNs + "CalendarTrigger",
                new XElement(TaskNs + "StartBoundary", at),
                new XElement(TaskNs + "Enabled", "true"),
                recurrence);
        }

        return new XDocument(
            new XElement(TaskNs + "Task",
                new XAttribute("version", "1.4"),
                new XElement(TaskNs + "RegistrationInfo",
                    new XElement(TaskNs + "Description",
                        $"WinProvision: manutenção {MaintenanceTaskNames.Name(kind)} em segundo plano (EcoQoS).")),
                new XElement(TaskNs + "Triggers", trigger),
                new XElement(TaskNs + "Principals",
                    new XElement(TaskNs + "Principal",
                        new XAttribute("id", "Author"),
                        new XElement(TaskNs + "LogonType", "InteractiveToken"),
                        new XElement(TaskNs + "RunLevel", "LeastPrivilege"))),
                new XElement(TaskNs + "Settings",
                    new XElement(TaskNs + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(TaskNs + "DisallowStartIfOnBatteries", "false"),
                    new XElement(TaskNs + "StopIfGoingOnBatteries", "false"),
                    new XElement(TaskNs + "StartWhenAvailable", schedule.RunMissed ? "true" : "false"),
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
