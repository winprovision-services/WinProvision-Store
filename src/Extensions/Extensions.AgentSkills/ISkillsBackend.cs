// Portado de UniGetUI.Extensions.AgentSkills — Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md (BLOCO-64).
using Devolutions.AgentSkills;

namespace WinProvision.Extensions.AgentSkills;

/// <summary>
/// The part of the bundled Agent Skills library the extension uses, in the user (global) scope
/// except for the members that take a project folder. Tests replace it with a fake.
/// </summary>
internal interface ISkillsBackend
{
    /// <summary>The library version.</summary>
    string Version { get; }

    /// <summary>Every agent the library can install skills for, and whether it is detected.</summary>
    IReadOnlyList<AgentInfo> GetAgents();

    IReadOnlyList<InstalledSkillInfo> GetInstalledSkills(CancellationToken cancellationToken);

    /// <summary>The skills a repository or a well-known index offers.</summary>
    IReadOnlyList<AvailableSkill> GetAvailableSkills(
        string source,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    );

    SkillPreview PreviewSkill(
        string source,
        string skill,
        CancellationToken cancellationToken
    );

    /// <param name="agents">Agent ids to install for, or null for the detected and universal agents</param>
    SkillInstallResult Install(
        string source,
        string skill,
        IReadOnlyList<string>? agents,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    );

    /// <param name="skills">The skills to check, or null for every installed skill</param>
    SkillUpdateCheckResult CheckForUpdates(
        IReadOnlyList<string>? skills,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    );

    /// <summary>Applies updates found by <see cref="CheckForUpdates"/>.</summary>
    SkillUpdateResult Update(
        IReadOnlyList<SkillUpdate> updates,
        IProgress<string>? progress,
        CancellationToken cancellationToken
    );

    /// <summary>Links an installed skill to one agent, or unlinks it, keeping the shared copy.</summary>
    void SetAgentLink(string skill, string agent, bool linked, IProgress<string>? progress, CancellationToken cancellationToken);

    /// <summary>Moves a skill that lives only in agent folders to the shared folder.</summary>
    void Adopt(string skill, IProgress<string>? progress, CancellationToken cancellationToken);

    SkillRemoveResult Remove(string skill, IProgress<string>? progress, CancellationToken cancellationToken);

    /// <summary>Home directory the global scope lives in.</summary>
    string HomeDirectory { get; }

    /// <summary>The skills of one project folder (project scope).</summary>
    IReadOnlyList<InstalledSkillInfo> GetProjectSkills(string project, CancellationToken cancellationToken);

    SkillInstallResult InstallInProject(string project, string source, string skill, IReadOnlyList<string>? agents,
        IProgress<string>? progress, CancellationToken cancellationToken);

    SkillRemoveResult RemoveFromProject(string project, string skill, IProgress<string>? progress, CancellationToken cancellationToken);

    /// <summary>Whether the Notion CLI, which Notion sources go through, is installed and signed in.</summary>
    NotionStatus GetNotionStatus(CancellationToken cancellationToken);

    /// <summary>Starts a Notion sign-in: the page to open in the browser, and the code it shows.</summary>
    NotionSignIn BeginNotionSignIn(CancellationToken cancellationToken);

    /// <summary>Waits for the user to approve the sign-in in the browser.</summary>
    void CompleteNotionSignIn(CancellationToken cancellationToken);

    void SignOutOfNotion(CancellationToken cancellationToken);
}
