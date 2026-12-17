// Comportamento de StartMenuShortcutsDatabase do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-120).
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Gui.Features.Shortcuts;

/// <summary>Conteúdo do arquivo: regras (pacote → pasta) e atalhos já movidos (<c>pacote|original</c> → destino).</summary>
public sealed class StartMenuFolderData
{
    public Dictionary<string, string> Rules { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Relocations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

[JsonSerializable(typeof(StartMenuFolderData))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal sealed partial class StartMenuFolderJsonContext : JsonSerializerContext;

/// <summary>Guarda a pasta do Menu Iniciar escolhida por pacote e os atalhos que já foram movidos para ela.</summary>
public sealed class StartMenuFolderStore
{
    private const char Separator = '|';
    private readonly string _path;
    private readonly Lock _gate = new();
    private readonly StartMenuFolderData _data;

    public StartMenuFolderStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _data = Load();
    }

    /// <summary>Chave de regra de um pacote: provedor e id, para dois provedores não colidirem.</summary>
    public static string KeyFor(string providerId, string packageId) => $"{providerId}\\{packageId}";

    public IReadOnlyDictionary<string, string> Rules()
    {
        lock (_gate)
            return new Dictionary<string, string>(_data.Rules, StringComparer.OrdinalIgnoreCase);
    }

    public string? GetRule(string packageKey)
    {
        lock (_gate)
            return _data.Rules.TryGetValue(packageKey, out var folder) ? folder : null;
    }

    /// <summary>Pasta em branco remove a regra.</summary>
    public void SetRule(string packageKey, string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageKey);
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(folder))
                _data.Rules.Remove(packageKey);
            else
                _data.Rules[packageKey] = folder.Trim();
            Save();
        }
    }

    /// <summary>Atalhos movidos deste pacote: (caminho original, caminho atual).</summary>
    public IReadOnlyList<(string Original, string Current)> RelocationsFor(string packageKey)
    {
        lock (_gate)
        {
            List<(string, string)> found = [];
            foreach (var (key, current) in _data.Relocations)
            {
                var split = key.IndexOf(Separator);
                if (split > 0 && split < key.Length - 1
                    && string.Equals(key[..split], packageKey, StringComparison.OrdinalIgnoreCase))
                    found.Add((key[(split + 1)..], current));
            }

            return found;
        }
    }

    /// <summary>Caminhos que outro pacote já moveu (ou onde já mora um atalho movido).</summary>
    public bool IsClaimedByOther(string packageKey, string shortcutPath)
    {
        lock (_gate)
        {
            foreach (var (key, current) in _data.Relocations)
            {
                var split = key.IndexOf(Separator);
                if (split <= 0 || string.Equals(key[..split], packageKey, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(current, shortcutPath, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(key[(split + 1)..], shortcutPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }

    public void AddRelocation(string packageKey, string original, string current)
    {
        lock (_gate)
        {
            _data.Relocations[packageKey + Separator + original] = current;
            Save();
        }
    }

    public void RemoveRelocation(string packageKey, string original)
    {
        lock (_gate)
        {
            if (_data.Relocations.Remove(packageKey + Separator + original))
                Save();
        }
    }

    /// <summary>Todos os destinos de atalhos movidos, de qualquer pacote.</summary>
    public IReadOnlyList<string> AllRelocated()
    {
        lock (_gate)
            return [.. _data.Relocations.Values.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private StartMenuFolderData Load()
    {
        try
        {
            if (File.Exists(_path)
                && JsonSerializer.Deserialize(File.ReadAllText(_path), StartMenuFolderJsonContext.Default.StartMenuFolderData) is { } stored)
            {
                return new StartMenuFolderData
                {
                    Rules = new Dictionary<string, string>(stored.Rules ?? [], StringComparer.OrdinalIgnoreCase),
                    Relocations = new Dictionary<string, string>(stored.Relocations ?? [], StringComparer.OrdinalIgnoreCase),
                };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Arquivo ilegível equivale a "nenhuma regra".
        }

        return new StartMenuFolderData();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_data, StartMenuFolderJsonContext.Default.StartMenuFolderData));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A regra continua valendo nesta sessão.
        }
    }
}
