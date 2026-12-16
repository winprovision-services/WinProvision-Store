using WinProvision.Contracts.Scheduling;

namespace WinProvision.Platform.Scheduler;

/// <summary>
/// Nomes estáveis das tarefas de manutenção, usados na CLI, no JSON do agendador e no Task Scheduler.
/// Mapeamento explícito (sem reflexão nem <c>Enum.Parse</c>), compatível com NativeAOT.
/// </summary>
public static class MaintenanceTaskNames
{
    /// <summary>Ordem canônica de listagem e de persistência.</summary>
    public static IReadOnlyList<MaintenanceTaskKind> All { get; } =
    [
        MaintenanceTaskKind.CheckUpdates,
        MaintenanceTaskKind.AutoUpdatePackages,
        MaintenanceTaskKind.SelfUpdate,
        MaintenanceTaskKind.CloudBackup,
        MaintenanceTaskKind.CleanupCache,
        MaintenanceTaskKind.LocalBackup,
    ];

    public static string Name(MaintenanceTaskKind kind) => kind switch
    {
        MaintenanceTaskKind.CheckUpdates => "CheckUpdates",
        MaintenanceTaskKind.AutoUpdatePackages => "AutoUpdatePackages",
        MaintenanceTaskKind.SelfUpdate => "SelfUpdate",
        MaintenanceTaskKind.CloudBackup => "CloudBackup",
        MaintenanceTaskKind.CleanupCache => "CleanupCache",
        MaintenanceTaskKind.LocalBackup => "LocalBackup",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "tarefa de manutenção desconhecida."),
    };

    /// <summary>Converte o nome informado (sem diferenciar maiúsculas) na tarefa correspondente.</summary>
    public static bool TryParse(string? raw, out MaintenanceTaskKind kind)
    {
        var candidate = raw?.Trim();
        foreach (var option in All)
        {
            if (string.Equals(Name(option), candidate, StringComparison.OrdinalIgnoreCase))
            {
                kind = option;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>Tarefas que baixam ou instalam pacotes e, por isso, são adiadas com a máquina na bateria.</summary>
    public static bool IsHeavy(MaintenanceTaskKind kind) =>
        kind is MaintenanceTaskKind.AutoUpdatePackages or MaintenanceTaskKind.SelfUpdate or MaintenanceTaskKind.CloudBackup;

    /// <summary>Intervalo padrão, em horas, antes de o usuário ajustá-lo com <c>--interval</c>.</summary>
    public static int DefaultIntervalHours(MaintenanceTaskKind kind) => kind switch
    {
        MaintenanceTaskKind.SelfUpdate or MaintenanceTaskKind.CleanupCache => 168,
        _ => 24,
    };
}
