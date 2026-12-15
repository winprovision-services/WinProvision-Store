using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Settings;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Platform.CloudBackup;

/// <summary>
/// Formato do pacote de backup: um mapa de arquivos planos (sem pastas, porque nomes de arquivo de Gist não aceitam
/// <c>/</c>). Usado tanto no Gist quanto no arquivo local. Toda restauração passa por <see cref="Verify"/> antes de
/// qualquer escrita, e nomes de arquivo são validados para impedir escrita fora da pasta de perfis.
/// </summary>
public static class CloudBackupPayload
{
    public const int SchemaVersion = 1;
    public const string SettingsFile = "settings.json";
    public const string PackagesFile = "packages.ubundle";
    public const string ManifestFile = "manifest.json";
    public const string ProfilePrefix = "profile-";
    public const string ProfileSuffix = ".json";

    /// <summary>Nome de perfil seguro: 1 a 64 letras, dígitos, <c>-</c> ou <c>_</c>.</summary>
    public static bool IsValidProfileName(string? name) =>
        name is { Length: > 0 and <= 64 } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>Reconhece <c>profile-&lt;nome&gt;.json</c> com nome válido e devolve o nome.</summary>
    public static bool TryGetProfileName(string fileName, out string profileName)
    {
        profileName = string.Empty;
        if (!fileName.StartsWith(ProfilePrefix, StringComparison.Ordinal) || !fileName.EndsWith(ProfileSuffix, StringComparison.Ordinal))
            return false;

        var candidate = fileName[ProfilePrefix.Length..^ProfileSuffix.Length];
        if (!IsValidProfileName(candidate))
            return false;

        profileName = candidate;
        return true;
    }

    /// <summary>Arquivos que o backup gerencia (usados para limpar o Gist sem apagar arquivos alheios).</summary>
    public static bool IsOwnedFile(string fileName) =>
        fileName is SettingsFile or PackagesFile or ManifestFile || TryGetProfileName(fileName, out _);

    public static string Sha256Hex(string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    /// <summary>Confere o manifesto: versão, nomes permitidos, SHA-256 de cada arquivo e o conteúdo dos arquivos obrigatórios.</summary>
    public static OperationResult Verify(IReadOnlyDictionary<string, string> files)
    {
        if (!files.TryGetValue(ManifestFile, out var manifestText))
            return OperationResult.Fail(OperationErrorCode.CatalogError, "backup sem manifest.json.");

        BackupManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize(manifestText, CloudBackupJsonContext.Default.BackupManifest);
        }
        catch (JsonException)
        {
            return OperationResult.Fail(OperationErrorCode.CatalogError, "manifest.json inválido.");
        }

        if (manifest is null || manifest.Sha256 is null || manifest.SchemaVersion != SchemaVersion)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "versão de backup não suportada.");

        foreach (var (name, expected) in manifest.Sha256)
        {
            if (!IsOwnedFile(name) || name == ManifestFile)
                return OperationResult.Fail(OperationErrorCode.InvalidArgument, $"nome de arquivo inesperado no backup: '{name}'.");

            if (!files.TryGetValue(name, out var content))
                return OperationResult.Fail(OperationErrorCode.HashMismatch, $"arquivo '{name}' ausente do backup.");

            if (!string.Equals(Sha256Hex(content), expected, StringComparison.OrdinalIgnoreCase))
                return OperationResult.Fail(OperationErrorCode.HashMismatch,
                    $"arquivo '{name}' não confere com o manifesto (backup corrompido ou alterado).");
        }

        if (!manifest.Sha256.ContainsKey(SettingsFile) || !manifest.Sha256.ContainsKey(PackagesFile))
            return OperationResult.Fail(OperationErrorCode.CatalogError, "backup incompleto: faltam settings.json ou packages.ubundle.");

        if (!PackageBundleCodec.Parse(Encoding.UTF8.GetBytes(files[PackagesFile])).IsSuccess)
            return OperationResult.Fail(OperationErrorCode.CatalogError, "packages.ubundle inválido.");

        return OperationResult.Ok();
    }

    /// <summary>Lê as preferências do backup. <c>null</c> quando o JSON não é válido.</summary>
    public static AppSettings? ParseSettings(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, CloudBackupJsonContext.Default.AppSettings);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
