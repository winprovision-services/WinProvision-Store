using System.Windows.Input;
using Devolutions.AgentSkills;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

/// <summary>Um controle de agente: um agente, ou vários que usam a mesma pasta (BLOCO-200).</summary>
public sealed record AgentChip(string Label, string Tooltip, IReadOnlyList<string> AgentIds, bool IsChecked, bool CanToggle)
{
    public ICommand? Command { get; init; }
}

public static class AgentChips
{
    /// <summary>
    /// Os controles para os agentes detectados (e os que já têm a skill): um "Compartilhada" para quem lê
    /// <c>.agents/skills</c> e um por pasta própria. Marcado quando algum agente do grupo está em
    /// <paramref name="selected"/>; sem lista, todos marcados.
    /// </summary>
    public static IReadOnlyList<AgentChip> Build(IReadOnlyList<AgentInfo> agents, IReadOnlyList<string>? selected)
    {
        var relevant = agents.Where(agent => agent.GlobalSkillsDirectory is not null
            && (agent.IsDetected || selected?.Contains(agent.Id) == true)).ToList();
        List<AgentChip> chips = [];

        var shared = relevant.Where(IsShared).ToList();
        if (shared.Count > 0)
        {
            var names = string.Join(", ", shared.Select(agent => agent.DisplayName));
            chips.Add(new(Localizer.T("Shared"),
                string.Format(Localizer.T("These agents read the shared folder, so the skill cannot be turned off for one of them: {0}"), names),
                [.. shared.Select(agent => agent.Id)], IsChecked: true, CanToggle: false));
        }

        foreach (var folder in relevant.Where(agent => !IsShared(agent))
            .GroupBy(agent => agent.GlobalSkillsDirectory!, StringComparer.OrdinalIgnoreCase))
        {
            var names = string.Join(", ", folder.Select(agent => agent.DisplayName));
            chips.Add(new(names, folder.Key, [.. folder.Select(agent => agent.Id)],
                selected is null || folder.Any(agent => selected.Contains(agent.Id)), CanToggle: true));
        }

        return chips;
    }

    /// <summary>Se o grupo enxerga a skill; quem lê a compartilhada vê tudo o que está nela.</summary>
    public static bool Sees(AgentChip group, string? path, IReadOnlyList<string>? skillAgents) =>
        (!group.CanToggle && IsInSharedFolder(path)) || group.AgentIds.Any(id => skillAgents?.Contains(id) == true);

    /// <summary>Só skills da pasta compartilhada podem ser ligadas e desligadas.</summary>
    public static bool IsInSharedFolder(string? path) =>
        path is not null && IsSharedSkillsDir(Path.GetDirectoryName(path));

    /// <summary>
    /// O que guardar como escolha de instalação: vazio quando tudo está marcado, para agentes novos
    /// entrarem; "universal" (só a pasta compartilhada) mantém uma escolha sem nenhum agente próprio.
    /// </summary>
    public static IReadOnlyList<string> Remember(IReadOnlyList<AgentChip> chips)
    {
        var own = chips.Where(chip => chip.CanToggle).ToList();
        return own.All(chip => chip.IsChecked)
            ? []
            : ["universal", .. own.Where(chip => chip.IsChecked).SelectMany(chip => chip.AgentIds)];
    }

    private static bool IsShared(AgentInfo agent) => agent.IsUniversal || IsSharedSkillsDir(agent.GlobalSkillsDirectory);

    private static bool IsSharedSkillsDir(string? directory) =>
        directory?.Replace('\\', '/').TrimEnd('/').EndsWith("/.agents/skills", StringComparison.OrdinalIgnoreCase) == true;
}
