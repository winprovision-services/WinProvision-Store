// Porte adaptado de UniGetUI.Core.Tools/InstallerFileNaming.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md (BLOCO-116).
using System.Text;

namespace WinProvision.Core.Download;

/// <summary>Como o arquivo de instalação baixado é nomeado.</summary>
public enum InstallerNameScheme
{
    /// <summary>Nome devolvido pelo gerenciador (padrão: nada é renomeado).</summary>
    PublisherName,
    NameAndVersion,
    IdAndVersion,
    PublisherNameAndVersion,
}

/// <summary>Montagem pura (sem E/S) do nome do instalador baixado.</summary>
public static class InstallerFileNaming
{
    public const string PublisherNameValue = "publisher";
    public const string NameAndVersionValue = "name_version";
    public const string IdAndVersionValue = "id_version";
    public const string PublisherNameAndVersionValue = "publisher_version";

    private const string FallbackStem = "installer";
    private const int MaxExtensionLength = 16;

    private static readonly Dictionary<string, string> ExtensionsByInstallerType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["exe"] = ".exe", ["burn"] = ".exe", ["inno"] = ".exe", ["nullsoft"] = ".exe", ["wix"] = ".exe", ["portable"] = ".exe",
        ["msi"] = ".msi", ["msix"] = ".msix", ["appx"] = ".appx", ["msixbundle"] = ".msixbundle", ["appxbundle"] = ".appxbundle",
        ["zip"] = ".zip", ["nupkg"] = ".nupkg",
    };

    public static InstallerNameScheme? ParseScheme(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            PublisherNameValue => InstallerNameScheme.PublisherName,
            NameAndVersionValue => InstallerNameScheme.NameAndVersion,
            IdAndVersionValue => InstallerNameScheme.IdAndVersion,
            PublisherNameAndVersionValue => InstallerNameScheme.PublisherNameAndVersion,
            _ => null,
        };

    public static string Build(
        string? publisherFileName,
        string? packageName,
        string? packageId,
        string? version,
        string? installerType,
        InstallerNameScheme scheme)
    {
        var publisherFile = Sanitize(publisherFileName);
        var publisherExtension = ExtractExtension(publisherFile);
        var publisherStem = Sanitize(publisherFile[..^publisherExtension.Length]);
        var name = Sanitize(packageName);
        var id = Sanitize(packageId);

        if (scheme is InstallerNameScheme.PublisherName)
            return FirstNonEmpty(publisherFile, name, id, FallbackStem);

        var extension = publisherExtension.Length > 0 ? publisherExtension : ExtensionForType(installerType);
        var normalizedVersion = NormalizeVersion(version);

        var stem = scheme switch
        {
            InstallerNameScheme.NameAndVersion => Join(FirstNonEmpty(name, id, publisherStem, FallbackStem), normalizedVersion),
            InstallerNameScheme.IdAndVersion => Join(FirstNonEmpty(id, name, publisherStem, FallbackStem), normalizedVersion),
            InstallerNameScheme.PublisherNameAndVersion => Join(FirstNonEmpty(publisherStem, name, id, FallbackStem), normalizedVersion),
            _ => publisherStem,
        };

        var built = TrimTrailingSeparators(FirstNonEmpty(stem, publisherStem, name, id, FallbackStem) + extension);
        return built.Length > 0 ? built : FallbackStem + extension;
    }

    /// <summary>Extensão (com ponto) quando o nome termina em algo com forma de extensão; trata <c>.tar.gz</c>.</summary>
    public static string ExtractExtension(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        if (!IsExtensionShaped(extension))
            return string.Empty;

        var inner = Path.GetExtension(fileName[..^extension.Length]);
        return inner.Equals(".tar", StringComparison.OrdinalIgnoreCase) ? inner + extension : extension;
    }

    private static string Join(string stem, string version)
    {
        if (version.Length == 0)
            return stem;
        if (stem.Length == 0)
            return version;
        return stem.Contains(version, StringComparison.OrdinalIgnoreCase) ? stem : $"{stem}_{version}";
    }

    private static string NormalizeVersion(string? version)
    {
        var normalized = Sanitize(version);
        if (!normalized.Any(char.IsDigit))
            return string.Empty;

        var builder = new StringBuilder(normalized.Length);
        var lastWasSeparator = false;
        foreach (var character in normalized)
        {
            if (char.IsWhiteSpace(character))
            {
                if (!lastWasSeparator)
                    builder.Append('_');
                lastWasSeparator = true;
                continue;
            }

            builder.Append(character);
            lastWasSeparator = character is '_';
        }

        return TrimTrailingSeparators(builder.ToString()).Trim('_');
    }

    private static bool IsExtensionShaped(string extension) =>
        extension.Length is > 1 and <= MaxExtensionLength
        && extension.Skip(1).All(char.IsLetterOrDigit)
        && extension.Any(char.IsLetter);

    private static string ExtensionForType(string? installerType) =>
        ExtensionsByInstallerType.GetValueOrDefault((installerType ?? string.Empty).Trim().TrimStart('.'), string.Empty);

    /// <summary>Troca caracteres inválidos em nomes de arquivo e colapsa espaços repetidos.</summary>
    private static string Sanitize(string? value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder();
        var lastWasSpace = false;
        foreach (var character in value ?? string.Empty)
        {
            if (char.IsWhiteSpace(character))
            {
                lastWasSpace = true;
                continue;
            }

            if (lastWasSpace && builder.Length > 0)
                builder.Append(' ');
            lastWasSpace = false;
            builder.Append(Array.IndexOf(invalid, character) >= 0 ? '_' : character);
        }

        return builder.ToString();
    }

    private static string TrimTrailingSeparators(string value) => value.TrimEnd('.', ' ', '_');

    private static string FirstNonEmpty(params string[] candidates) =>
        candidates.FirstOrDefault(candidate => candidate.Length > 0) ?? string.Empty;
}
