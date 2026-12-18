// Portado de UniGetUI.Extensions.AgentSkills — Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-64).
using Devolutions.AgentSkills;
using AgentSkillsClient = Devolutions.AgentSkills.SkillsManager;

namespace WinProvision.Extensions.AgentSkills;

/// <summary>
/// <see cref="ISkillsBackend"/> over the bundled Agent Skills library, which installs skills in
/// process, using the shared agent skills folders and lock files.
/// </summary>
/// <param name="homeDirectory">Home directory override, for tests; the user's home when null</param>
internal sealed class AgentSkillsBackend(string? homeDirectory = null) : ISkillsBackend
{
    public string Version => AgentSkillsClient.Version;

    // A client takes its options when it is created, and creating one is cheap, so each call gets
    // one built with the current GitHub sign-in.
    private AgentSkillsClient CreateClient(bool useGitHubToken = false) => new(CreateOptions(useGitHubToken));

    /// <summary>
    /// The Notion CLI is passed by path, since one that UniGetUI just installed
    /// is not on this process's PATH yet.
    /// </summary>
    internal SkillsManagerOptions CreateOptions(bool useGitHubToken) =>
        new()
        {
            HomeDirectory = homeDirectory,
            GitHubToken = useGitHubToken ? GetGitHubToken() : null,
            NotionCliPath = NotionCliTool.FindExecutable(),
        };

    /// <summary>
    /// The token of the GitHub account signed in to UniGetUI (for cloud backups), which lifts
    /// GitHub's anonymous rate limit of 60 API requests per hour. It is never sent to a GitHub
    /// Enterprise host selected with GH_HOST. Without it, the library falls back to the
    /// GITHUB_TOKEN and GH_TOKEN environment variables.
    /// </summary>
    private static string? GetGitHubToken()
    {
        string? host = Environment.GetEnvironmentVariable("GH_HOST")?.Trim();
        if (!string.IsNullOrEmpty(host) && !host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return null;

        return SecureGHTokenManager.GetToken();
    }

    public IReadOnlyList<AgentInfo> GetAgents() => CreateClient().GetAgents();

    public string HomeDirectory => homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private AgentSkillsClient CreateProjectClient(string project, bool useGitHubToken = false)
    {
        var options = CreateOptions(useGitHubToken);
        return new(new SkillsManagerOptions
        {
            ProjectDirectory = project,
            HomeDirectory = options.HomeDirectory,
            GitHubToken = options.GitHubToken,
            NotionCliPath = options.NotionCliPath,
        });
    }

    public IReadOnlyList<InstalledSkillInfo> GetProjectSkills(string project, CancellationToken cancellationToken) =>
        CreateProjectClient(project).GetInstalledSkills(SkillScope.Project, cancellationToken);

    public SkillInstallResult InstallInProject(string project, string source, string skill, IReadOnlyList<string>? agents,
        IProgress<string>? progress, CancellationToken cancellationToken) =>
        CreateProjectClient(project, useGitHubToken: true).Install(
            new SkillInstallRequest { Source = source, Skills = [skill], Agents = agents, Scope = SkillScope.Project },
            progress, cancellationToken);

    public SkillRemoveResult RemoveFromProject(string project, string skill, IProgress<string>? progress, CancellationToken cancellationToken) =>
        CreateProjectClient(project).Remove([skill], SkillScope.Project, null, progress, cancellationToken);

    public IReadOnlyList<InstalledSkillInfo> GetInstalledSkills(CancellationToken cancellationToken) =>
        CreateClient().GetInstalledSkills(SkillScope.Global, cancellationToken);

    public IReadOnlyList<AvailableSkill> GetAvailableSkills(
        string source,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    ) => CreateClient(useGitHubToken: true).GetAvailableSkills(source, false, progress, cancellationToken);

    public SkillPreview PreviewSkill(string source, string skill, CancellationToken cancellationToken) =>
        CreateClient(useGitHubToken: true).PreviewSkill(source, skill, cancellationToken);

    public SkillInstallResult Install(
        string source,
        string skill,
        IReadOnlyList<string>? agents,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    ) =>
        CreateClient(useGitHubToken: true)
            .Install(
                new SkillInstallRequest
                {
                    Source = source,
                    Skills = [skill],
                    Agents = agents,
                    Scope = SkillScope.Global,
                },
                progress,
                cancellationToken
            );

    public SkillUpdateCheckResult CheckForUpdates(
        IReadOnlyList<string>? skills,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    ) =>
        CreateClient(useGitHubToken: true)
            .CheckForUpdates(SkillScope.Global, skills, progress, cancellationToken);

    public SkillUpdateResult Update(
        IReadOnlyList<SkillUpdate> updates,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    ) => CreateClient(useGitHubToken: true).Update(updates, progress, cancellationToken);

    public void SetAgentLink(string skill, string agent, bool linked, IProgress<string>? progress, CancellationToken cancellationToken) =>
        CreateClient().SetAgentLink(skill, agent, linked, progress, cancellationToken);

    public void Adopt(string skill, IProgress<string>? progress, CancellationToken cancellationToken) =>
        CreateClient().Adopt(skill, progress, cancellationToken);

    public SkillRemoveResult Remove(
        string skill,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    ) => CreateClient().Remove([skill], SkillScope.Global, null, progress, cancellationToken);

    public NotionStatus GetNotionStatus(CancellationToken cancellationToken) =>
        CreateClient().GetNotionStatus(cancellationToken);

    public NotionSignIn BeginNotionSignIn(CancellationToken cancellationToken) =>
        CreateClient().BeginNotionSignIn(cancellationToken);

    public void CompleteNotionSignIn(CancellationToken cancellationToken) =>
        CreateClient().CompleteNotionSignIn(cancellationToken);

    public void SignOutOfNotion(CancellationToken cancellationToken) =>
        CreateClient().SignOutOfNotion(cancellationToken);
}
