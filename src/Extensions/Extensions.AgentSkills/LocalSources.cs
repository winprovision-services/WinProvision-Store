// Fontes deste computador: pasta e .zip (BLOCO-203).
using System.Security.Cryptography;
using System.Text;
using Devolutions.AgentSkills;

namespace WinProvision.Extensions.AgentSkills;

public sealed partial record SkillSourceLocator
{
    /// <summary>
    /// A folder of this computer, by absolute path. Network paths are refused. Only for what the user
    /// picked and the saved list: presets, search results and lock files go through <see cref="Parse"/>.
    /// </summary>
    public static SkillSourceLocator? ParseLocal(string? input)
    {
        var path = input?.Trim().Trim('"', '\'');
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
            || path.StartsWith("//", StringComparison.Ordinal))
            return null;

        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return new(SkillSourceKind.Local, path, path, new Uri(path));
    }

    /// <summary>Uma entrada da lista salva de fontes.</summary>
    public static SkillSourceLocator? ParseStored(string? entry) => Parse(entry) ?? ParseLocal(entry);
}

public sealed partial class AgentSkillsService
{
    private static string ExtractedFolder => Path.Combine(CoreData.UniGetUIUserConfigurationDirectory, "LocalSources");

    /// <summary>
    /// A pasta escolhida, ou a extração de um .zip escolhido; null se o texto não é um nem outro.
    /// </summary>
    private static SkillSourceLocator? ResolveLocalInput(string address)
    {
        if (SkillSourceLocator.ParseLocal(address) is not { } local) return null;
        if (Directory.Exists(local.InstallSource)) return local;
        if (!File.Exists(local.InstallSource) || !local.InstallSource.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return null;

        var file = local.InstallSource;
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file)))[..8];
        var folder = Path.Combine(ExtractedFolder, $"{Path.GetFileNameWithoutExtension(file)}-{id}");
        var temporary = folder + ".tmp";
        DeleteFolder(temporary);
        try
        {
            SkillArchive.Extract(file, temporary);
            DeleteFolder(folder);
            Directory.Move(temporary, folder);
        }
        finally { DeleteFolder(temporary); }

        return SkillSourceLocator.ParseLocal(folder);
    }

    /// <summary>Apaga só o que foi extraído por nós.</summary>
    private static void DiscardExtracted(SkillSourceLocator source)
    {
        if (source.Kind is SkillSourceKind.Local
            && source.InstallSource.StartsWith(ExtractedFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            DeleteFolder(source.InstallSource);
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
