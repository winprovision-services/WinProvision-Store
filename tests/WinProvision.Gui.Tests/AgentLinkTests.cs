using Devolutions.AgentSkills;
using Skills;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>
/// Ligar e desligar agente (BLOCO-199). Tudo num perfil temporário; "continue" e "augment" foram escolhidos
/// porque a pasta deles não depende de variável de ambiente.
/// </summary>
public sealed class AgentLinkTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("wp-skills-").FullName;
    private readonly SkillsManager _skills;
    private string Shared => Path.Combine(_home, ".agents", "skills", "demo");
    private string Linked => Path.Combine(_home, ".continue", "skills", "demo");

    public AgentLinkTests()
    {
        _skills = new(new SkillsManagerOptions { HomeDirectory = _home, ProjectDirectory = _home });
        Write(Shared);
    }

    private static void Write(string directory, string body = "corpo")
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "SKILL.md"), $"---\nname: demo\ndescription: teste\n---\n{body}\n");
    }

    public void Dispose()
    {
        // Desfaz as junções antes da limpeza recursiva.
        foreach (var link in new[] { Linked, Path.Combine(_home, ".continue", "skills"), Path.Combine(_home, ".augment", "skills", "demo") })
            if (new DirectoryInfo(link) is { Exists: true, LinkTarget: not null })
                Directory.Delete(link);
        Directory.Delete(_home, recursive: true);
    }

    [Fact]
    public void Adotar_move_sem_alterar_bytes_e_liga_de_volta()
    {
        var original = Path.Combine(_home, ".continue", "skills", "fora");
        Directory.CreateDirectory(original);
        File.WriteAllText(Path.Combine(original, "SKILL.md"), "---\nname: fora\ndescription: x\n---\n");
        byte[] bytes = [0, 1, 2, 255];
        File.WriteAllBytes(Path.Combine(original, "metadata.json"), bytes);

        _skills.Adopt("fora");

        var shared = Path.Combine(_home, ".agents", "skills", "fora");
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(shared, "metadata.json")));
        Assert.NotNull(new DirectoryInfo(original).LinkTarget);
        Directory.Delete(original);
    }

    [Fact]
    public void Adotar_sem_conseguir_ligar_deixa_o_original_no_lugar()
    {
        var original = Path.Combine(_home, ".continue", "skills", "fora");
        Directory.CreateDirectory(original);
        File.WriteAllText(Path.Combine(original, "SKILL.md"), "---\nname: fora\ndescription: x\n---\n");
        var link = AgentLinks.Link;
        AgentLinks.Link = (_, _) => false;
        try
        {
            Assert.Throws<SkillsException>(() => _skills.Adopt("fora"));
        }
        finally
        {
            AgentLinks.Link = link;
        }

        Assert.True(File.Exists(Path.Combine(original, "SKILL.md")));
        Assert.False(Directory.Exists(Path.Combine(_home, ".agents", "skills", "fora")));
    }

    [Fact]
    public void Adotar_recusa_copias_diferentes()
    {
        Write(Linked, "editado");
        Assert.Throws<SkillsException>(() => _skills.Adopt("demo"));
        Assert.Contains("editado", File.ReadAllText(Path.Combine(Linked, "SKILL.md")));
    }

    [Fact]
    public void Ligar_cria_link_e_desligar_preserva_a_copia_central()
    {
        _skills.SetAgentLink("demo", "continue", true);
        _skills.SetAgentLink("demo", "continue", true);
        Assert.NotNull(new DirectoryInfo(Linked).LinkTarget);

        _skills.SetAgentLink("demo", "continue", false);
        _skills.SetAgentLink("demo", "continue", false);
        Assert.False(Directory.Exists(Linked));
        Assert.True(File.Exists(Path.Combine(Shared, "SKILL.md")));
        Assert.Contains(_skills.GetInstalledSkills(SkillScope.Global), skill => skill.Name == "demo");
    }

    [Fact]
    public void Desligar_um_agente_mantem_os_outros()
    {
        _skills.SetAgentLink("demo", "continue", true);
        _skills.SetAgentLink("demo", "augment", true);
        _skills.SetAgentLink("demo", "continue", false);
        Assert.True(File.Exists(Path.Combine(_home, ".augment", "skills", "demo", "SKILL.md")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Conteudo_diferente_nunca_e_alterado(bool linked)
    {
        Write(Linked, "editado pelo usuário");
        Assert.Throws<SkillsException>(() => _skills.SetAgentLink("demo", "continue", linked));
        Assert.Contains("editado", File.ReadAllText(Path.Combine(Linked, "SKILL.md")));
    }

    [Fact]
    public void Copia_identica_pode_ser_desligada()
    {
        Write(Linked);
        _skills.SetAgentLink("demo", "continue", false);
        Assert.False(Directory.Exists(Linked));
        Assert.True(Directory.Exists(Shared));
    }

    [Fact]
    public void Pasta_do_agente_apontando_para_a_compartilhada_nao_apaga_nada()
    {
        Directory.CreateDirectory(Path.Combine(_home, ".continue"));
        // Junção, como as que o app cria: não exige privilégio, então o teste sempre roda no Windows.
        var link = Path.Combine(_home, ".continue", "skills");
        using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "cmd.exe", $"/c mklink /J \"{link}\" \"{Path.GetDirectoryName(Shared)}\"") { CreateNoWindow = true })!)
            process.WaitForExit();
        Assert.NotNull(new DirectoryInfo(link).LinkTarget);

        Assert.Throws<SkillsException>(() => _skills.SetAgentLink("demo", "continue", false));
        Assert.True(File.Exists(Path.Combine(Shared, "SKILL.md")));
    }

    [Fact]
    public void Agente_universal_skill_ausente_e_agente_desconhecido_sao_recusados()
    {
        Assert.Throws<SkillsException>(() => _skills.SetAgentLink("demo", "cursor", false));
        Assert.Throws<SkillsException>(() => _skills.SetAgentLink("outra", "continue", true));
        Assert.Throws<ArgumentException>(() => _skills.SetAgentLink("demo", "nao-existe", true));
    }
}
