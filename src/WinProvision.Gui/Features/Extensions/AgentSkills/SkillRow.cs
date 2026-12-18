using WinProvision.Platform.Localization;
using System.Windows.Input;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

/// <summary>Cartão de uma skill, instalada ou descoberta.</summary>
public sealed class SkillRow : ExtensionItemViewModel
{
    public const string Destination = ".agents/skills";
    public SkillRow(SkillItem skill, IReadOnlyList<AgentChip>? agentChips = null)
    {
        AgentChips = agentChips ?? [];
        Source = skill;
        Title = skill.Id;
        Icon = (skill.Id.Split('-', '_').Any(word => word is "ui" or "ux" or "design" or "frontend")
            ? "icon:object.layout" : "icon:object.terminal");

        var origin = skill.Source is { Kind: SkillSourceKind.Local } folder ? folder.Name
            : skill.Source is { } source
            ? (source.Url.Host.Replace("www.", "") + source.Url.AbsolutePath).TrimEnd('/')
            : skill.Path is not null && !AgentSkills.AgentChips.IsInSharedFolder(skill.Path) ? Localizer.T("Local")
            : string.Format(Localizer.T("Local ({0})"), Destination);
        var version = skill.HasUpdate ? $"{Version(skill.Version)} → {Version(skill.NewVersion)}"
            : skill.DeclaredVersion is { } declared ? Version(declared)
            : skill.IsInstalled && skill.Version != "local" ? skill.Version : "";
        var agents = HasAgentChips ? [] : (skill.Agents ?? []).Select(AgentName).ToList();
        var agentText = agents.Count <= 3 ? string.Join(", ", agents) : $"{string.Join(", ", agents.Take(3))} +{agents.Count - 3}";
        var detail = string.Join(" • ", new[] { version, origin, agentText }.Where(part => part.Length > 0));
        Subtitle = skill.IsInstalled || skill.Description.Length == 0 ? detail : $"{detail} — {skill.Description}";

        if (skill.IsInstalled && skill.Version == "local")
            Subtitle = $"{Localizer.T("Installed outside")} • {Subtitle}";
        CanAdopt = skill.IsInstalled && skill.Path is not null && !AgentSkills.AgentChips.IsInSharedFolder(skill.Path);

        StatusText = skill.HasUpdate ? Localizer.T("Skill update") : skill.IsInstalled ? Localizer.T("Skill active") : "";
        StatusTone = skill.HasUpdate ? StatusBadgeSeverity.Info : StatusBadgeSeverity.Success;
        ActionLabel = skill.HasUpdate ? Localizer.T("Update") : !skill.IsInstalled ? Localizer.T("Install") : skill.Source is null ? Localizer.T("Remove") : Localizer.T("Configure");
    }

    public IReadOnlyList<AgentChip> AgentChips { get; }

    public bool HasAgentChips => AgentChips.Count > 0;

    /// <summary>Só existe nas pastas dos agentes: pode ir para a compartilhada.</summary>
    public bool CanAdopt { get; }

    public ICommand? AdoptCommand { get; init; }

    public bool IsUpdate => ActionLabel == Localizer.T("Update");

    /// <summary>Skill de uma fonte: o botão abre o menu em vez de agir direto.</summary>
    public bool IsConfigure => ActionLabel == Localizer.T("Configure");

    public bool IsRemove => ActionLabel == Localizer.T("Remove");

    public bool IsPlainAction => HasAction && !IsConfigure;

    public ICommand? OpenFolderCommand { get; init; }

    public ICommand? RemoveCommand { get; init; }

    private static string Version(string? value) =>
        value is { Length: > 0 } && char.IsDigit(value[0]) && value.Contains('.') ? $"v{value}" : value ?? "";

    private static string AgentName(string id) => id switch
    {
        "claude-code" => "Claude",
        "github-copilot" => "Copilot",
        "codex" => "Codex",
        "cursor" => "Cursor",
        _ => string.Join(' ', id.Split('-').Select(word => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..])),
    };
}
