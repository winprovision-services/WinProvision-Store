using WinProvision.Extensions.AgentSkills;
using Xunit;

namespace WinProvision.Gui.Tests;

[Collection("AgentSkillsSettings")]
public sealed class ProjectSkillTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("wp-project-").FullName;
    private readonly string _previous = CoreData.UniGetUIUserConfigurationDirectory;
    private readonly string _home;
    private readonly AgentSkillsService _service;

    public ProjectSkillTests()
    {
        CoreData.UniGetUIUserConfigurationDirectory = Path.Combine(_folder, "config");
        _home = Path.Combine(_folder, "home");
        Directory.CreateDirectory(_home);
        _service = new(new AgentSkillsBackend(_home), cacheDirectory: Path.Combine(_folder, "cache"));
    }

    public void Dispose()
    {
        CoreData.UniGetUIUserConfigurationDirectory = _previous;
        // Desfaz junções antes de apagar, para não seguir para o alvo.
        foreach (var link in new DirectoryInfo(_folder).EnumerateDirectories("*", SearchOption.AllDirectories).Where(d => d.LinkTarget is not null).ToList())
            link.Delete();
        Directory.Delete(_folder, recursive: true);
    }

    private string[] Snapshot() => Directory.GetFileSystemEntries(_home, "*", SearchOption.AllDirectories)
        .Order().Select(path => File.Exists(path) ? $"{path}:{File.ReadAllText(path)}" : path).ToArray();

    private async Task<SkillItem> AddSource()
    {
        var skill = Path.Combine(_folder, "fonte", "proj-demo");
        Directory.CreateDirectory(skill);
        File.WriteAllText(Path.Combine(skill, "SKILL.md"), "---\nname: proj-demo\ndescription: teste\n---\n");
        await _service.AddSourceAsync(Path.GetDirectoryName(skill)!);
        return Assert.Single(_service.ListProjectCandidates());
    }

    [Fact]
    public async Task Instala_e_remove_no_projeto_sem_alterar_o_global()
    {
        var item = await AddSource();
        // Uma skill global de mesmo nome não pode ser tocada.
        await _service.PerformAsync(item, SkillAction.Install, targetAgents: ["universal"]);
        var before = Snapshot();
        var project = Directory.CreateDirectory(Path.Combine(_folder, "projeto")).FullName;

        await _service.InstallInProjectAsync(project, item);
        var installed = Assert.Single(_service.ListProject(project));
        Assert.StartsWith(project, installed.Path);
        Assert.Equal(before, Snapshot());

        await _service.RemoveFromProjectAsync(project, installed);
        Assert.Empty(_service.ListProject(project));
        Assert.Equal(before, Snapshot());
        Assert.Single(_service.ListInstalled());
    }

    [Fact]
    public async Task Pasta_pessoal_e_juncao_para_o_global_sao_recusadas()
    {
        var item = await AddSource();
        await Assert.ThrowsAsync<ArgumentException>(() => _service.InstallInProjectAsync(_home, item));

        var shared = Directory.CreateDirectory(Path.Combine(_home, ".agents")).FullName;
        var project = Directory.CreateDirectory(Path.Combine(_folder, "ligado")).FullName;
        using var mklink = System.Diagnostics.Process.Start("cmd", $"/c mklink /J \"{Path.Combine(project, ".agents")}\" \"{shared}\"");
        mklink.WaitForExit();
        Assert.True(Directory.Exists(Path.Combine(project, ".agents")));

        Assert.Throws<ArgumentException>(() => _service.ListProject(project));
    }
}
