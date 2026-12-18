using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

public sealed partial class AgentSkillsViewModel
{
    private IReadOnlyList<SkillPreset> _presets = [];

    public bool IsPresetsTab => FilterIndex == 5;

    [ObservableProperty] private string _presetName = "";

    /// <summary>Pedem o arquivo ao usuário; a view liga, porque o seletor é da janela. Null cancela.</summary>
    public Func<Task<string?>>? PickPresetToImport { get; set; }

    public Func<string, Task<string?>>? PickPresetExport { get; set; }

    private PresetRow PresetRow(SkillPreset preset) => new(preset)
    {
        ItemActionCommand = _itemAction,
        ExportCommand = new AsyncRelayCommand(() => ExportPresetAsync(preset)),
        DeleteCommand = new AsyncRelayCommand(() => DeletePresetAsync(preset)),
    };

    private void LoadPresets()
    {
        _presets = _service.GetPresets();
        Publish();
    }

    [RelayCommand]
    private Task SavePresetAsync() => RunAsync((_, _) =>
    {
        var skipped = _service.SavePreset(PresetName, Installed);
        PresetName = "";
        LoadPresets();
        StatusMessage = skipped.Count == 0 ? Localizer.T("Preset saved.")
            : string.Format(Localizer.T("Preset saved without these skills, which have no source: {0}"), string.Join(", ", skipped));
        return Task.CompletedTask;
    });

    [RelayCommand]
    private Task ImportPresetAsync() => RunAsync(async (_, _) =>
    {
        if (PickPresetToImport is null || await PickPresetToImport() is not { } path)
            return;

        var imported = _service.ImportPresets(path);
        LoadPresets();
        StatusMessage = string.Format(Localizer.T("{0} preset(s) imported."), imported.Count);
    });

    private Task ExportPresetAsync(SkillPreset preset) => RunAsync(async (_, _) =>
    {
        if (PickPresetExport is null || await PickPresetExport(preset.Name) is not { } path)
            return;

        _service.ExportPreset(preset, path);
        StatusMessage = string.Format(Localizer.T("{0} exported."), preset.Name);
    });

    private Task DeletePresetAsync(SkillPreset preset) => RunAsync(async (_, _) =>
    {
        if (!await _confirm(Localizer.T("Delete preset"),
            string.Format(Localizer.T("Delete the preset {0}? Installed skills are kept."), preset.Name), Localizer.T("Remove")))
            return;

        _service.DeletePreset(preset.Name);
        LoadPresets();
    });

    private Task ApplyPresetAsync(SkillPreset preset) => RunAsync(async (progress, token) =>
    {
        var plan = await _service.PlanPresetAsync(preset, progress, token);
        if (plan.Count == 0)
        {
            StatusMessage = Localizer.T("Every skill in this preset is already installed.");
            return;
        }

        var lines = plan.Select(item =>
        {
            var line = $"• {item.Skill.Name} — {item.Skill.Source}";
            if (item.Error is not null)
                return $"{line}\n  {item.Error}";
            if (item.Scripts)
                line += "\n  " + Localizer.T("WARNING: contains scripts or executables.");
            return item.AllowedTools.Count == 0 ? line
                : line + "\n  " + Localizer.T("Requests access to tools: ") + string.Join(", ", item.AllowedTools);
        });
        if (!await _confirm(Localizer.T("Apply preset"),
            Localizer.T("These skills will instruct your agents:") + "\n\n" + string.Join('\n', lines), Localizer.T("Install")))
            return;

        try
        {
            var results = await _service.ApplyPresetAsync(plan, progress, token);
            StatusMessage = string.Join("; ", results.Select(result => result.Error is null
                ? string.Format(Localizer.T("{0} installed."), result.Name)
                : $"{result.Name}: {result.Error}"));
        }
        finally
        {
            LoadSources();
            await ReloadInstalledAsync(CancellationToken.None);
        }
    });
}
