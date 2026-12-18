// Adição do WinProvision (BLOCO-199), sem equivalente no UniGetUI: liga e desliga uma skill global já
// instalada para um agente, sem rede. A cópia central (~/.agents/skills) nunca é apagada aqui.
// Ideia inspirada no skills-manager (MIT, Tianliang Zhang); nenhum código dele foi copiado.

using Skills;

namespace Devolutions.AgentSkills;

public sealed partial class SkillsManager
{
    /// <summary>
    /// Moves a global skill that lives only in agent folders to the shared folder and links it back.
    /// Folders that differ from each other are left alone.
    /// </summary>
    /// <exception cref="SkillsException">Nothing to adopt, the copies differ, or a folder could not be moved.</exception>
    public void Adopt(string skillName, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillName);
        Run(_ => { AgentLinks.Adopt(skillName); return true; }, progress, cancellationToken);
    }

    /// <summary>
    /// Makes an installed global skill visible to one agent, or hides it from that agent. The shared copy
    /// and the lock file are left as they are, and nothing that differs from the shared copy is overwritten
    /// or deleted.
    /// </summary>
    /// <param name="skillName">An installed skill.</param>
    /// <param name="agent">Agent id with its own global skills folder.</param>
    /// <param name="linked">True to link the skill to the agent, false to unlink it.</param>
    /// <param name="progress">Receives warning lines.</param>
    /// <param name="cancellationToken">Cancels before anything changes.</param>
    /// <exception cref="ArgumentException">An unknown agent id.</exception>
    /// <exception cref="SkillsException">The skill is not in the shared folder, the agent reads that folder
    /// directly, the agent has something else under this name, or the folders could not be changed.</exception>
    public void SetAgentLink(string skillName, string agent, bool linked,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillName);
        ArgumentException.ThrowIfNullOrWhiteSpace(agent);
        Run(_ => { AgentLinks.Set(skillName, agent, linked); return true; }, progress, cancellationToken);
    }
}

internal static class AgentLinks
{
    /// <summary>Tests: simulates a machine where the link cannot be created.</summary>
    internal static Func<string, string, bool> Link = Installer.CreateSymlink;

    /// Moves a skill that only exists in agent folders to the shared folder. The folder is renamed, not
    /// copied, so its bytes are untouched; if the link back cannot be created, it is renamed back.
    public static void Adopt(string skillName)
    {
        try
        {
            var canonical = Installer.GetCanonicalPath(skillName, true);
            var skill = Inventory.List(SkillScope.Global).FirstOrDefault(s => s.Name == skillName)
                ?? throw new SkillsException($"{skillName} is not installed");
            var folder = Path.GetFileName(skill.Path);
            var shared = Fs.RealPath(Installer.GetCanonicalSkillsDir(true, null));
            var found = Agents.List.Where(a => a.GlobalSkillsDir != null)
                .Select(a => (Agent: a.Name, Path: NodePath.Join(a.GlobalSkillsDir!, folder)))
                .DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
                // Pastas reais fora da compartilhada: links e a própria compartilhada ficam como estão.
                .Where(item => Directory.Exists(item.Path) && !Fs.IsSymlink(item.Path)
                    && File.Exists(Path.Combine(item.Path, "SKILL.md"))
                    && Fs.RealPath(Path.GetDirectoryName(item.Path)!) is { } parent
                    && (shared == null || !SamePath(parent, shared)))
                .ToList();
            if (found.Count == 0)
                throw new SkillsException($"{skillName} has no folder to adopt");

            var reference = Directory.Exists(canonical) ? canonical : found[0].Path;
            if (found.FirstOrDefault(item => !SameContent(reference, item.Path) && item.Path != reference).Path is { } different)
                throw new SkillsException($"{different} differs from {reference}; nothing was changed");

            var pending = found;
            if (!Directory.Exists(canonical))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(canonical)!);
                var (agent, original) = found[0];
                Directory.Move(original, canonical);
                if (!Agents.IsUniversalAgent(agent) && !Link(canonical, original))
                {
                    Directory.Move(canonical, original);
                    throw new SkillsException($"Could not create a link at {original}; nothing was changed");
                }
                pending = found[1..];
            }

            foreach (var (agent, path) in pending)
            {
                var backup = path + ".adopting";
                Directory.Move(path, backup);
                if (!Agents.IsUniversalAgent(agent) && !Link(canonical, path))
                {
                    Directory.Move(backup, path);
                    throw new SkillsException($"Could not create a link at {path}; it was left as it is");
                }
                Fs.RemoveAll(backup);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new SkillsException(e.Message, e);
        }
    }

    public static void Set(string skillName, string agent, bool linked)
    {
        InstallEngine.ValidateAgents([agent]);
        var config = Agents.Get(agent);
        if (config.GlobalSkillsDir == null)
            throw new SkillsException($"{config.DisplayName} does not support global skills");
        if (Agents.IsUniversalAgent(agent))
            throw Shared(config);

        try
        {
            var canonical = Installer.GetCanonicalPath(skillName, true);
            if (!Fs.Exists(NodePath.Join(canonical, "SKILL.md")))
                throw new SkillsException($"{skillName} is not installed in the shared skills folder");

            var path = Installer.GetInstallPath(skillName, agent, true);
            var exists = Fs.LExists(path);
            var isLink = exists && Fs.IsSymlink(path);
            var pointsToShared = exists && Fs.RealPath(path) is { } real && SamePath(real, Fs.RealPath(canonical)!);
            // A pasta do agente inteira é um link para a compartilhada: apagar aqui apagaria a cópia central.
            if (pointsToShared && !isLink)
                throw Shared(config);

            if (exists && !pointsToShared && (isLink || !SameContent(canonical, path)))
                throw new SkillsException($"{path} holds something else and was left as it is");

            if (!linked)
            {
                // RemoveAll apaga a junção sem entrar no destino.
                if (exists) Fs.RemoveAll(path);
                return;
            }

            if (exists) return;
            if (!Installer.CreateSymlink(canonical, path))
                Installer.CopyDirectory(canonical, path, agent);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new SkillsException(e.Message, e);
        }
    }

    private static SkillsException Shared(AgentConfig config) =>
        new($"{config.DisplayName} reads the shared skills folder, so the skill cannot be turned off for it alone");

    private static bool SamePath(string a, string b) =>
        a.Equals(b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// Whether every file in `copy` matches the shared one and none of the installed files is missing.
    private static bool SameContent(string canonical, string copy)
    {
        if (!Directory.Exists(copy)) return false;
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        List<string> Files(string root) => Directory.EnumerateFiles(root, "*", options)
            .Select(file => Path.GetRelativePath(root, file)).ToList();

        var copied = Files(copy);
        // O que a instalação não copia (ver Installer.IsExcluded) não conta como faltando.
        var expected = Files(canonical).Where(file =>
        {
            var parts = file.Split(Path.DirectorySeparatorChar);
            return parts[^1] != "metadata.json" && !parts[..^1].Any(part => part is ".git" or "__pycache__" or "__pypackages__");
        });
        return !expected.Except(copied).Any()
            && copied.All(file => File.Exists(Path.Combine(canonical, file))
                && File.ReadAllBytes(Path.Combine(copy, file)).AsSpan()
                    .SequenceEqual(File.ReadAllBytes(Path.Combine(canonical, file))));
    }
}
