// Lista de atualizações ignoradas (BLOCO-33). Escrito para o WinProvision: persiste em JSON com source generator.
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Updates;

/// <summary>Documento gravado em disco. Só a lista de chaves; a versão de cada item fica na própria chave.</summary>
public sealed class IgnoredUpdatesDocument
{
    public List<string> Keys { get; set; } = [];
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(IgnoredUpdatesDocument))]
internal sealed partial class IgnoredUpdatesJsonContext : JsonSerializerContext;

/// <summary>
/// Guarda as versões ignoradas. Ignorar vale só para a versão nova informada: quando o provedor publicar outra
/// versão, a atualização volta a aparecer.
/// </summary>
public sealed class IgnoredUpdatesStore
{
    private readonly string _path;
    private readonly HashSet<string> _keys;
    private readonly Lock _gate = new();

    public IgnoredUpdatesStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _keys = Load(path);
    }

    public static string KeyFor(PackageRow row) => $"{row.RowKey}@{row.NewVersionString}";

    public bool IsIgnored(PackageRow row)
    {
        if (row.NewVersion is null)
            return false;

        lock (_gate)
        {
            return _keys.Contains(KeyFor(row));
        }
    }

    /// <summary>Ignora as versões novas das linhas informadas e grava. Lança IO/Unauthorized se não conseguir gravar.</summary>
    public void Ignore(IEnumerable<PackageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        lock (_gate)
        {
            var added = new List<string>();
            foreach (var row in rows)
            {
                if (row.NewVersion is null)
                    continue;

                var key = KeyFor(row);
                if (_keys.Add(key))
                    added.Add(key);
            }

            if (added.Count == 0)
                return;

            try
            {
                Save();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                foreach (var key in added)
                    _keys.Remove(key);
                throw;
            }
        }
    }

    private void Save()
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var document = new IgnoredUpdatesDocument { Keys = _keys.Order(StringComparer.Ordinal).ToList() };
        var json = JsonSerializer.Serialize(document, IgnoredUpdatesJsonContext.Default.IgnoredUpdatesDocument);

        // Escreve em arquivo temporário e troca no fim, para não deixar o JSON pela metade se o processo cair.
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, _path, overwrite: true);
    }

    private static HashSet<string> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new HashSet<string>(StringComparer.Ordinal);

            var document = JsonSerializer.Deserialize(File.ReadAllText(path), IgnoredUpdatesJsonContext.Default.IgnoredUpdatesDocument);
            return new HashSet<string>(document?.Keys ?? [], StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Arquivo ilegível: começa sem nada ignorado em vez de impedir a abertura da página.
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }
}
