using System.IO.Compression;
using Devolutions.AgentSkills;
using WinProvision.Extensions.AgentSkills;
using Xunit;

namespace WinProvision.Gui.Tests;

[Collection("AgentSkillsSettings")]
public sealed class LocalSourceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("wp-local-").FullName;
    private readonly string _previous = CoreData.UniGetUIUserConfigurationDirectory;
    private readonly AgentSkillsService _service;

    public LocalSourceTests()
    {
        CoreData.UniGetUIUserConfigurationDirectory = Path.Combine(_folder, "config");
        _service = new(new AgentSkillsBackend(Path.Combine(_folder, "home")), cacheDirectory: Path.Combine(_folder, "cache"));
    }

    public void Dispose()
    {
        CoreData.UniGetUIUserConfigurationDirectory = _previous;
        Directory.Delete(_folder, recursive: true);
    }

    private const string Skill = "---\nname: local-demo\ndescription: teste\n---\n";

    private string Zip(string name, string entry, string content)
    {
        var path = Path.Combine(_folder, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
        writer.Write(content);
        return path;
    }

    [Fact]
    public async Task Pasta_com_espaco_vira_fonte_instalavel()
    {
        var folder = Path.Combine(_folder, "minhas skills", "local-demo");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "SKILL.md"), Skill);

        var added = await _service.AddSourceAsync($"\"{Path.GetDirectoryName(folder)}\"");
        var item = Assert.Single(_service.ListSource(added.Source));
        await _service.PerformAsync(item, SkillAction.Install, targetAgents: ["universal"]);

        var installed = Assert.Single(_service.ListInstalled());
        Assert.Equal("local-demo", installed.Id);
        Assert.NotEqual("local", installed.Version); // não aparece como instalada por fora
        Assert.Equal(SkillSourceKind.Local, Assert.Single(AgentSkillsService.GetConfiguredSources()).Kind);
    }

    [Fact]
    public async Task Zip_e_extraido_e_removido_junto_com_a_fonte()
    {
        var added = await _service.AddSourceAsync(Zip("ok.zip", "local-demo/SKILL.md", Skill));
        Assert.True(Directory.Exists(added.Source.InstallSource));

        _service.RemoveSource(added.Source);
        Assert.False(Directory.Exists(added.Source.InstallSource));
    }

    [Theory]
    [InlineData("leia.txt")]
    [InlineData("../fora/SKILL.md")]
    public async Task Zip_sem_skill_ou_malicioso_e_recusado_sem_deixar_arquivos(string entry)
    {
        var zip = Zip("ruim.zip", entry, Skill);

        await Assert.ThrowsAsync<SkillsException>(() => _service.AddSourceAsync(zip));

        Assert.Empty(AgentSkillsService.GetConfiguredSources());
        Assert.Empty(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Where(file => file != zip));
    }

    [Theory]
    [InlineData(@"C:\nao\existe\mesmo")]
    [InlineData(@"\\servidor\pasta")]
    [InlineData(@"relativa\pasta")]
    public async Task Caminho_inexistente_de_rede_ou_relativo_e_recusado(string path) =>
        await Assert.ThrowsAsync<ArgumentException>(() => _service.AddSourceAsync(path));
}
