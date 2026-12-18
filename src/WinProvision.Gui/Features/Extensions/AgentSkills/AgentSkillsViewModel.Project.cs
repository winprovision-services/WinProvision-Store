using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

/// <summary>Uma skill na visão de projeto: já nele, ou disponível numa fonte.</summary>
public sealed record ProjectSkill(SkillItem Skill, bool InProject);

public sealed partial class AgentSkillsViewModel
{
    private IReadOnlyList<ProjectSkill> _projectSkills = [];

    public bool IsProjectTab => FilterIndex == 6;

    [ObservableProperty] private string _projectFolder = "";

    /// <summary>Seletor de pasta, ligado pela view. Null cancela.</summary>
    public Func<Task<string?>>? PickProjectFolder { get; set; }

    private ExtensionItemViewModel ProjectRow(ProjectSkill entry) => new()
    {
        Source = entry,
        Icon = "icon:object.terminal",
        Title = entry.Skill.Id,
        Subtitle = entry.InProject ? entry.Skill.Path ?? "" : entry.Skill.Description,
        StatusText = entry.InProject ? Localizer.T("In the project") : "",
        StatusTone = StatusBadgeSeverity.Success,
        ActionLabel = entry.InProject ? Localizer.T("Remove") : Localizer.T("Install"),
        ItemActionCommand = _itemAction,
    };

    [RelayCommand]
    private Task ChooseProjectAsync() => RunAsync(async (progress, token) =>
    {
        if (PickProjectFolder is null || await PickProjectFolder() is not { } folder)
            return;

        _projectSkills = [];
        ProjectFolder = "";
        Publish();
        await LoadProjectAsync(folder, progress, token);
    });

    private async Task LoadProjectAsync(string folder, IProgress<string> progress, CancellationToken token)
    {
        var (installed, available) = await Task.Run(() =>
            (_service.ListProject(folder, token), _service.ListProjectCandidates(progress, token)), token);
        var ids = installed.Select(skill => skill.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ProjectFolder = folder;
        _projectSkills =
        [
            .. installed.Select(skill => new ProjectSkill(skill, true)),
            .. available.Where(skill => !ids.Contains(skill.Id)).Select(skill => new ProjectSkill(skill, false)),
        ];
        Publish();
    }

    private Task ProjectActionAsync(ProjectSkill entry) => RunAsync(async (progress, token) =>
    {
        var (skill, folder) = (entry.Skill, ProjectFolder);
        if (entry.InProject)
        {
            if (!await _confirm(Localizer.T("Remove skill"),
                string.Format(Localizer.T("Remove {0} from this project?"), skill.Id), Localizer.T("Remove")))
                return;
            await _service.RemoveFromProjectAsync(folder, skill, progress, token);
        }
        else
        {
            var warnings = Warnings(await _service.PreviewAsync(skill, token));
            if (!await _confirm(Localizer.T("Install skill"),
                warnings + string.Format(Localizer.T("Install {0} from {1} into this project? It will instruct the agents used there."),
                    skill.Name, skill.SourceName), Localizer.T("Install")))
                return;
            await _service.InstallInProjectAsync(folder, skill, progress, token);
        }

        await LoadProjectAsync(folder, progress, token);
        StatusMessage = string.Format(entry.InProject ? Localizer.T("{0} removed.") : Localizer.T("{0} installed."), skill.Name);
    });
}
