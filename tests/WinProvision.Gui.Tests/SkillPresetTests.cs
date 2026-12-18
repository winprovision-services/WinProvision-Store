using Devolutions.AgentSkills;
using WinProvision.Extensions.AgentSkills;
using Xunit;

namespace WinProvision.Gui.Tests;

[Collection("AgentSkillsSettings")]
public sealed class SkillPresetTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("wp-presets-").FullName;
    private readonly string _previous = CoreData.UniGetUIUserConfigurationDirectory;
    private readonly AgentSkillsService _service;

    public SkillPresetTests()
    {
        CoreData.UniGetUIUserConfigurationDirectory = _folder;
        _service = new(new AgentSkillsBackend(Path.Combine(_folder, "home")), cacheDirectory: _folder);
    }

    public void Dispose()
    {
        CoreData.UniGetUIUserConfigurationDirectory = _previous;
        Directory.Delete(_folder, recursive: true);
    }

    private static SkillItem Installed(string id, string? source) =>
        new(id, "", source is null ? null : SkillSourceLocator.Parse(source), IsInstalled: true);

    [Fact]
    public void Salvar_exportar_e_importar_mantem_o_preset()
    {
        var skipped = _service.SavePreset(" base ", [Installed("a", "owner/repo"), Installed("local", null)]);
        Assert.Equal(["local"], skipped);

        var file = Path.Combine(_folder, "out", "base.json");
        _service.ExportPreset(_service.GetPresets()[0], file);
        _service.DeletePreset("BASE");
        Assert.Empty(_service.GetPresets());

        _service.ImportPresets(file);
        var preset = Assert.Single(_service.GetPresets());
        Assert.Equal("base", preset.Name);
        Assert.Equal("https://github.com/owner/repo", preset.Skills[0].Source);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[{\"name\":\"x\",\"skills\":[null]}]")]
    [InlineData("nada")]
    public void Arquivo_invalido_e_recusado(string content)
    {
        var file = Path.Combine(_folder, "ruim.json");
        File.WriteAllText(file, content);
        Assert.Throws<SkillsException>(() => _service.ImportPresets(file));
        Assert.Empty(_service.GetPresets());
    }

    [Fact]
    public async Task Fonte_local_vira_erro_do_item_sem_parar_os_outros()
    {
        SkillPreset preset = new("x", [new("um", @"C:\qualquer"), new("dois", "http://exemplo.com")]);

        var plan = await _service.PlanPresetAsync(preset);
        var results = await _service.ApplyPresetAsync(plan);

        Assert.Equal(["um", "dois"], results.Select(result => result.Name));
        Assert.All(results, result => Assert.NotNull(result.Error));
    }
}
