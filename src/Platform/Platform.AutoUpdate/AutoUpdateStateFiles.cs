using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>
/// Leitura e escrita atômica (arquivo temporário + troca) dos JSON de estado do módulo. Recebe o
/// <see cref="JsonTypeInfo{T}"/> source-generated, então não usa reflexão (NativeAOT).
/// </summary>
internal static class AutoUpdateStateFiles
{
    /// <summary>Lê o documento. Arquivo ausente ou corrompido resulta em <c>null</c>: o estado é só um cache.</summary>
    public static async Task<T?> TryReadAsync<T>(string path, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class
    {
        if (!File.Exists(path))
            return null;

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync(stream, typeInfo, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Grava o documento em arquivo temporário e troca pelo definitivo.</summary>
    public static async Task WriteAtomicAsync<T>(string path, T document, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporary = path + ".tmp";
        await using (var stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, document, typeInfo, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporary, path, overwrite: true);
    }
}
