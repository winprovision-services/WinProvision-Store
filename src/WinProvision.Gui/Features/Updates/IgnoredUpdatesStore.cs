// Porte adaptado de UniGetUI.PackageEngine.Classes.Packages.Classes.IgnoredUpdatesDatabase — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md. Persistência em JSON com source generator.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Features.Updates;

/// <summary>Uma regra: <c>"*"</c> (todas as versões), uma versão exata ou <c>"&lt;yyyy-MM-dd"</c> (pausado até a data).</summary>
public sealed record IgnoredUpdate(string Key, string Name, string Id, string Source, string Rule);

/// <summary>Documento gravado em disco. <c>Keys</c> é o formato antigo (<c>chave@versão</c>), lido só para migrar.</summary>
public sealed class IgnoredUpdatesDocument
{
    public List<IgnoredUpdate> Entries { get; set; } = [];

    public List<string>? Keys { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(IgnoredUpdatesDocument))]
internal sealed partial class IgnoredUpdatesJsonContext : JsonSerializerContext;

/// <summary>Regras de atualizações ignoradas: uma por pacote, como no UniGetUI.</summary>
public sealed class IgnoredUpdatesStore
{
    public const string AllVersions = "*";
    private const char PausePrefix = '<';
    private const string DateFormat = "yyyy-MM-dd";

    private readonly string _path;
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, IgnoredUpdate> _entries;
    private readonly Lock _gate = new();

    public IgnoredUpdatesStore(string path, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _clock = clock ?? TimeProvider.System;
        _entries = Load(path);
    }

    public IReadOnlyList<IgnoredUpdate> Entries
    {
        get
        {
            lock (_gate)
                return _entries.Values.OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public bool IsIgnored(PackageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.NewVersion is null)
            return false;

        lock (_gate)
        {
            if (!_entries.TryGetValue(row.RowKey, out var entry))
                return false;

            if (entry.Rule == AllVersions)
                return true;

            if (entry.Rule.StartsWith(PausePrefix))
                return DateOnly.TryParseExact(entry.Rule[1..], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var until)
                    && Today < until;

            return entry.Rule == row.NewVersionString;
        }
    }

    /// <summary>Ignora todas as atualizações dos pacotes. Lança IO/Unauthorized se não conseguir gravar.</summary>
    public void Ignore(IEnumerable<PackageRow> rows) => Set(rows, _ => AllVersions);

    /// <summary>Ignora só a versão nova atual; a próxima volta a aparecer.</summary>
    public void SkipVersion(PackageRow row) => Set([row], item => item.NewVersionString);

    /// <summary>Esconde as atualizações do pacote pelos próximos <paramref name="days"/> dias.</summary>
    public void Pause(PackageRow row, int days) =>
        Set([row], _ => PausePrefix + Today.AddDays(days).ToString(DateFormat, CultureInfo.InvariantCulture));

    public void Remove(string key) => Mutate(entries => entries.Remove(key));

    public void Clear() => Mutate(entries => entries.Clear());

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private void Set(IEnumerable<PackageRow> rows, Func<PackageRow, string> rule)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var list = rows.ToList();
        Mutate(entries =>
        {
            foreach (var row in list)
                entries[row.RowKey] = new IgnoredUpdate(row.RowKey, row.Name, row.Id, row.Source.AsString_DisplayName, rule(row));
        });
    }

    /// <summary>Aplica a mudança e grava; se a gravação falhar, desfaz para a memória não divergir do disco.</summary>
    private void Mutate(Action<Dictionary<string, IgnoredUpdate>> change)
    {
        lock (_gate)
        {
            var previous = new Dictionary<string, IgnoredUpdate>(_entries, StringComparer.Ordinal);
            change(_entries);
            try
            {
                Save();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _entries.Clear();
                foreach (var pair in previous)
                    _entries[pair.Key] = pair.Value;
                throw;
            }
        }
    }

    private void Save()
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var document = new IgnoredUpdatesDocument { Entries = _entries.Values.OrderBy(e => e.Key, StringComparer.Ordinal).ToList() };
        var json = JsonSerializer.Serialize(document, IgnoredUpdatesJsonContext.Default.IgnoredUpdatesDocument);

        // Escreve em arquivo temporário e troca no fim, para não deixar o JSON pela metade se o processo cair.
        var temp = _path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, _path, overwrite: true);
    }

    private static Dictionary<string, IgnoredUpdate> Load(string path)
    {
        var entries = new Dictionary<string, IgnoredUpdate>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(path))
                return entries;

            var document = JsonSerializer.Deserialize(File.ReadAllText(path), IgnoredUpdatesJsonContext.Default.IgnoredUpdatesDocument);
            foreach (var legacy in document?.Keys ?? [])
            {
                var at = legacy.LastIndexOf('@');
                if (at <= 0)
                    continue;

                var key = legacy[..at];
                var id = key[(key.LastIndexOf('|') + 1)..];
                entries[key] = new IgnoredUpdate(key, id, id, key.Split('|')[0], legacy[(at + 1)..]);
            }

            foreach (var entry in document?.Entries ?? [])
                entries[entry.Key] = entry;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Arquivo ilegível: começa sem nada ignorado em vez de impedir a abertura da página.
        }

        return entries;
    }
}
