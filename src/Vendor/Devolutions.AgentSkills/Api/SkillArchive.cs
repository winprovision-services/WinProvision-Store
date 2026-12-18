// Adição do WinProvision (BLOCO-203): extrai um .zip de skills com a validação de Archive.ReadZip.

using Skills;

namespace Devolutions.AgentSkills;

/// <summary>Zip files of skills picked from this computer.</summary>
public static class SkillArchive
{
    private const long MaxArchiveBytes = 50 * 1024 * 1024;

    /// <summary>
    /// Extracts a zip into <paramref name="destination"/>. The whole archive is validated first, so a
    /// refused archive writes nothing.
    /// </summary>
    /// <exception cref="SkillsException">The file is not an acceptable zip.</exception>
    public static void Extract(string archive, string destination)
    {
        try
        {
            if (new FileInfo(archive).Length > MaxArchiveBytes)
                throw new SkillsException($"{archive} is too large");
            var files = Archive.ReadZip(File.ReadAllBytes(archive), new ArchiveLimits(4 * MaxArchiveBytes, 5000));
            var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
            var targets = files.Where(file => !file.Path.EndsWith('/'))
                .Select(file => (Target: Path.GetFullPath(Path.Combine(root, file.Path)), file.Contents)).ToList();
            if (targets.Any(file => !file.Target.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                throw new SkillsException($"{archive} contains an unsafe path");
            foreach (var (target, contents) in targets)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, contents);
            }
        }
        catch (Exception e) when (e is ArchiveValidationException or ArchiveInvalidException or IOException or UnauthorizedAccessException)
        {
            throw new SkillsException(e.Message, e);
        }
    }
}
