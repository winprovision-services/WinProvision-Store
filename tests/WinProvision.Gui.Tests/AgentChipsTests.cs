using Devolutions.AgentSkills;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Features.Extensions.AgentSkills;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class AgentChipsTests
{
    private static readonly AgentInfo[] Agents =
    [
        new("codex", "Codex", ".agents/skills", @"C:\u\.codex\skills", true, true),
        new("claude-code", "Claude Code", ".claude/skills", @"C:\u\.claude\skills", false, true),
        new("augment", "Augment", ".augment/skills", @"C:\u\.augment\skills", false, false),
        new("one", "One", ".x/skills", @"C:\u\.x\skills", false, true),
        new("two", "Two", ".x/skills", @"C:\u\.x\skills", false, true),
    ];

    [Fact]
    public void Agrupa_universais_e_pastas_iguais_e_omite_nao_detectados()
    {
        var chips = AgentChips.Build(Agents, ["claude-code"]);

        Assert.Equal(3, chips.Count);
        Assert.False(chips[0].CanToggle);
        Assert.True(chips[0].IsChecked);
        Assert.True(chips[1].IsChecked);
        Assert.Equal("One, Two", chips[2].Label);
        Assert.False(chips[2].IsChecked);
    }

    [Fact]
    public void Agente_nao_detectado_que_tem_a_skill_aparece() =>
        Assert.Contains(AgentChips.Build(Agents, ["augment"]), chip => chip.Label == "Augment" && chip.IsChecked);

    [Fact]
    public void Lembrar_escolha()
    {
        Assert.Empty(AgentChips.Remember(AgentChips.Build(Agents, null)));
        Assert.Equal(["universal", "claude-code"], AgentChips.Remember(AgentChips.Build(Agents, ["claude-code"])));
        Assert.Equal(["universal"], AgentChips.Remember(AgentChips.Build(Agents, ["universal"])));
    }

    [Fact]
    public void So_a_pasta_compartilhada_permite_controles()
    {
        Assert.True(AgentChips.IsInSharedFolder(@"C:\u\.agents\skills\demo"));
        Assert.False(AgentChips.IsInSharedFolder(@"C:\u\.claude\skills\demo"));
        Assert.False(AgentChips.IsInSharedFolder(null));
    }

    [Fact]
    public void Cartao_com_controles_nao_repete_os_agentes_no_subtitulo()
    {
        var skill = new SkillItem("demo", "", null, "local", Agents: ["claude-code"], IsInstalled: true);
        var row = new SkillRow(skill, AgentChips.Build(Agents, skill.Agents));

        Assert.True(row.HasAgentChips);
        Assert.DoesNotContain("Claude", row.Subtitle);
    }
}
