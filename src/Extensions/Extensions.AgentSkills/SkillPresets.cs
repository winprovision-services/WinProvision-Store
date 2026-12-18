// Presets de skills (BLOCO-202). Ideia do skills-manager (MIT, Tianliang Zhang); nenhum código dele foi copiado.
using System.Text.Json;
using System.Text.Json.Serialization;
using Devolutions.AgentSkills;

namespace WinProvision.Extensions.AgentSkills;

public sealed record PresetSkill(string Name, string Source);

public sealed record SkillPreset(string Name, IReadOnlyList<PresetSkill> Skills);

/// <summary>Uma skill do preset que falta instalar, com os avisos da prévia, ou o motivo de não poder.</summary>
public sealed record PresetPlanItem(PresetSkill Skill, bool Scripts, IReadOnlyList<string> AllowedTools, string? Error = null);

public sealed record PresetResult(string Name, string? Error = null);

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<SkillPreset>))]
internal sealed partial class PresetJsonContext : JsonSerializerContext;

public sealed partial class AgentSkillsService
{
    private const long MaxPresetFileBytes = 1024 * 1024;

    private static string PresetsFile => Path.Combine(CoreData.UniGetUIUserConfigurationDirectory, "presets.json");

    public IReadOnlyList<SkillPreset> GetPresets() => File.Exists(PresetsFile) ? ReadPresets(PresetsFile) : [];

    /// <summary>
    /// Guarda as skills instaladas que têm fonte, substituindo um preset de mesmo nome. Devolve os nomes das
    /// que ficaram de fora por não terem fonte.
    /// </summary>
    public IReadOnlyList<string> SavePreset(string name, IReadOnlyList<SkillItem> installed)
    {
        var skills = installed.Where(skill => skill.Source is not null)
            .Select(skill => new PresetSkill(skill.Id, skill.Source!.InstallSource)).ToList();
        if (string.IsNullOrWhiteSpace(name) || skills.Count == 0)
            throw new SkillsException(CoreTools.Translate("A preset needs a name and at least one skill with a source."));

        WritePresets(PresetsFile, Merge(GetPresets(), [new(name.Trim(), skills)]));
        return installed.Where(skill => skill.Source is null).Select(skill => skill.Id).ToList();
    }

    public void DeletePreset(string name) =>
        WritePresets(PresetsFile, GetPresets().Where(preset => !SameName(preset.Name, name)).ToList());

    public void ExportPreset(SkillPreset preset, string path) => WritePresets(path, [preset]);

    /// <summary>Acrescenta os presets de um arquivo; os de mesmo nome são substituídos.</summary>
    public IReadOnlyList<SkillPreset> ImportPresets(string path)
    {
        var imported = ReadPresets(path);
        WritePresets(PresetsFile, Merge(GetPresets(), imported));
        return imported;
    }

    /// <summary>O que aplicar o preset instalaria: nada é alterado.</summary>
    public async Task<IReadOnlyList<PresetPlanItem>> PlanPresetAsync(SkillPreset preset, IProgress<string>? progress = null,
        CancellationToken token = default) => await Task.Run(() =>
    {
        var installed = _backend.GetInstalledSkills(token).Select(skill => skill.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<PresetPlanItem> plan = [];
        foreach (var skill in preset.Skills.Where(skill => !installed.Contains(skill.Name)))
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(skill.Name);
            try
            {
                var preview = _backend.PreviewSkill(PresetLocator(skill).InstallSource, skill.Name, token);
                plan.Add(new(skill, preview.ContainsScripts || preview.ContainsExecutables, preview.AllowedTools));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                plan.Add(new(skill, false, [], ex.Message));
            }
        }

        return (IReadOnlyList<PresetPlanItem>)plan;
    }, token);

    /// <summary>Instala os itens confirmados. A falha de uma skill não interrompe as outras.</summary>
    public async Task<IReadOnlyList<PresetResult>> ApplyPresetAsync(IReadOnlyList<PresetPlanItem> plan,
        IProgress<string>? progress = null, CancellationToken token = default)
    {
        List<PresetResult> results = [];
        foreach (var item in plan)
        {
            token.ThrowIfCancellationRequested();
            if (item.Error is not null)
            {
                results.Add(new(item.Skill.Name, item.Error));
                continue;
            }

            await OperationGate.WaitAsync(token);
            try
            {
                _cachedUpdates = null;
                await Task.Run(() =>
                {
                    var source = PresetLocator(item.Skill);
                    var outcome = _backend.Install(source.InstallSource, item.Skill.Name, GetTargetAgents(), progress, token)
                        .Skills.FirstOrDefault(s => s.Name.Equals(item.Skill.Name, StringComparison.OrdinalIgnoreCase));
                    RequireSuccess(outcome?.Status, outcome?.Error, item.Skill.Name);
                    RememberInstalledSource(source);
                }, token);
                results.Add(new(item.Skill.Name));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results.Add(new(item.Skill.Name, ex.Message));
            }
            finally { OperationGate.Release(); }
        }

        return results;
    }

    /// <summary>A mesma leitura das fontes digitadas: caminhos locais e endereços sem criptografia são recusados.</summary>
    private static SkillSourceLocator PresetLocator(PresetSkill skill) => SkillSourceLocator.Parse(skill.Source)
        ?? throw new SkillsException(CoreTools.Translate("{0} is not an accepted source.", skill.Source));

    private static bool SameName(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static List<SkillPreset> Merge(IReadOnlyList<SkillPreset> current, IReadOnlyList<SkillPreset> added) =>
    [
        .. current.Where(preset => !added.Any(other => SameName(other.Name, preset.Name))),
        .. added,
    ];

    private static List<SkillPreset> ReadPresets(string path)
    {
        try
        {
            if (new FileInfo(path).Length <= MaxPresetFileBytes
                && JsonSerializer.Deserialize(File.ReadAllText(path), PresetJsonContext.Default.ListSkillPreset) is { } presets
                && presets.All(preset => !string.IsNullOrWhiteSpace(preset?.Name) && preset.Skills is not null
                    && preset.Skills.All(skill => !string.IsNullOrWhiteSpace(skill?.Name) && !string.IsNullOrWhiteSpace(skill.Source))))
                return presets;
        }
        catch (JsonException ex)
        {
            Logger.Warn(ex);
        }

        throw new SkillsException(CoreTools.Translate("{0} is not a valid presets file.", path));
    }

    private static void WritePresets(string path, List<SkillPreset> presets)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(presets, PresetJsonContext.Default.ListSkillPreset));
        File.Move(temporary, path, overwrite: true);
    }
}
