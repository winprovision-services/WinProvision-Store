// Skills de um projeto: escopo Project, sem tocar no global (BLOCO-204).
using Devolutions.AgentSkills;

namespace WinProvision.Extensions.AgentSkills;

public sealed partial class AgentSkillsService
{
    /// <summary>
    /// A pasta de um projeto, validada. Recusa a pasta pessoal e qualquer pasta cujas pastas de skills
    /// sejam (ou levem por link a) as globais, para nenhuma operação de projeto alterar o escopo global.
    /// </summary>
    private string CheckProject(string directory)
    {
        var project = SkillSourceLocator.ParseLocal(directory)?.InstallSource;
        if (project is null || !Directory.Exists(project) || SharesGlobalFolders(project))
            throw new ArgumentException(CoreTools.Translate(
                "Choose a project folder of this computer other than your user folder."));
        return project;
    }

    private bool SharesGlobalFolders(string project)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var agents = _backend.GetAgents();
        var home = _backend.HomeDirectory;
        var global = agents.Select(agent => agent.GlobalSkillsDirectory).OfType<string>()
            .Append(Path.Combine(home, ".agents", "skills"))
            .Select(Path.GetFullPath).ToHashSet(comparer);
        if (comparer.Equals(project, Path.TrimEndingDirectorySeparator(Path.GetFullPath(home)))) return true;

        foreach (var relative in agents.Select(agent => agent.ProjectSkillsDirectory).Append(".agents/skills").Distinct(comparer))
        {
            var folder = Path.GetFullPath(Path.Combine(project, relative));
            if (global.Contains(folder)) return true;
            // Uma junção no caminho poderia apontar para fora do projeto.
            for (var current = new DirectoryInfo(folder); current is not null && !comparer.Equals(current.FullName, project); current = current.Parent)
                if (current.Exists && current.LinkTarget is not null) return true;
        }
        return false;
    }

    public IReadOnlyList<SkillItem> ListProject(string directory, CancellationToken token = default) =>
        _backend.GetProjectSkills(CheckProject(directory), token).Select(skill => new SkillItem(skill.Name, skill.Description,
            SkillSourceLocator.ForInstalled(skill), skill.IsTracked ? ShortHash(skill.Hash) : UntrackedVersion,
            Agents: skill.Agents, Path: skill.Path, DeclaredVersion: ReadDeclaredVersion(skill.Path))).ToArray();

    /// <summary>O que as fontes configuradas oferecem; uma fonte que falha não derruba as outras.</summary>
    public IReadOnlyList<SkillItem> ListProjectCandidates(IProgress<string>? progress = null, CancellationToken token = default)
    {
        var skills = new List<SkillItem>();
        foreach (var source in GetConfiguredSources())
        {
            try { skills.AddRange(ListSource(source, progress, token)); }
            catch (SkillsException ex) { progress?.Report($"{source.Name}: {ex.Message}"); }
        }
        return skills.DistinctBy(skill => skill.Id, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task InstallInProjectAsync(string directory, SkillItem skill, IProgress<string>? progress = null,
        CancellationToken token = default)
    {
        var source = GetInstallSource(skill) ?? throw NotAllowed(skill.SourceName);
        await OperationGate.WaitAsync(token);
        try
        {
            await Task.Run(() =>
            {
                var outcome = _backend.InstallInProject(CheckProject(directory), source.InstallSource, skill.Id, GetTargetAgents(), progress, token)
                    .Skills.FirstOrDefault(s => s.Name.Equals(skill.Id, StringComparison.OrdinalIgnoreCase));
                RequireSuccess(outcome?.Status, outcome?.Error, skill.Id);
            }, token);
        }
        finally { OperationGate.Release(); }
    }

    public async Task RemoveFromProjectAsync(string directory, SkillItem skill, IProgress<string>? progress = null,
        CancellationToken token = default)
    {
        await OperationGate.WaitAsync(token);
        try
        {
            await Task.Run(() =>
            {
                var outcome = _backend.RemoveFromProject(CheckProject(directory), skill.Id, progress, token).Skills.FirstOrDefault();
                if (outcome?.Status != SkillOperationStatus.NotFound) RequireSuccess(outcome?.Status, outcome?.Error, skill.Id);
            }, token);
        }
        finally { OperationGate.Release(); }
    }
}
