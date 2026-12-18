using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Features.Extensions.AgentSkills;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class SkillRowTests
{
    [Fact]
    public void LocalSkill_OffersRemove()
    {
        var row = new SkillRow(new("powershell-7-automation", "", null, "local", IsInstalled: true, DeclaredVersion: "2.1.0"));

        Assert.Equal("powershell-7-automation", row.Title);
        Assert.Equal("Instalada por fora • v2.1.0 • Local (.agents/skills)", row.Subtitle);
        Assert.Equal("Ativa", row.StatusText);
        Assert.True(row.IsRemove);
    }

    [Fact]
    public void Update_ShowsBothVersionsAndAgents()
    {
        var row = new SkillRow(new("avalonia-ui-patterns", "", null, "0.9.4", "1.0.1",
            ["cursor", "claude-code"], IsInstalled: true, HasUpdate: true));

        Assert.StartsWith("v0.9.4 → v1.0.1 • ", row.Subtitle);
        Assert.EndsWith("Cursor, Claude", row.Subtitle);
        Assert.Equal("Atualização", row.StatusText);
        Assert.True(row.IsUpdate);
        Assert.EndsWith("icon:object.layout", row.Icon);
    }
}
