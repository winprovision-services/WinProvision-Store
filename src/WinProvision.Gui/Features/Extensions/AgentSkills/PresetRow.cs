using System.Windows.Input;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

/// <summary>Cartão de um preset (BLOCO-202).</summary>
public sealed class PresetRow : ExtensionItemViewModel
{
    public PresetRow(SkillPreset preset)
    {
        Source = preset;
        Icon = "icon:object.document";
        Title = preset.Name;
        Subtitle = string.Join(", ", preset.Skills.Select(skill => skill.Name));
        ActionLabel = Localizer.T("Apply");
    }

    public ICommand? ExportCommand { get; init; }

    public ICommand? DeleteCommand { get; init; }
}
