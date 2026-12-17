// Comportamento de DesktopShortcutsDatabase/StartMenuShortcutsDatabase do UniGetUI — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-119).
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Gui.Features.Shortcuts;

/// <summary>Decisão do usuário sobre um atalho: <see cref="Unknown"/> = ainda não decidiu.</summary>
public enum ShortcutVerdict
{
    Unknown,

    /// <summary>Nunca excluir este atalho.</summary>
    Maintain,

    /// <summary>Excluir, agora e sempre que uma instalação criá-lo de novo.</summary>
    Delete,
}

[JsonSerializable(typeof(Dictionary<string, bool>))]
internal sealed partial class ShortcutVerdictJsonContext : JsonSerializerContext;

/// <summary>
/// Lembra, por caminho de atalho (área de trabalho ou Menu Iniciar), se ele deve ser mantido ou excluído. Persistido em
/// JSON simples (<c>true</c> = excluir). Falha de gravação não derruba a operação: a decisão vale nesta sessão.
/// </summary>
public sealed class ShortcutVerdictStore
{
    private readonly string _path;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, bool> _verdicts;

    public ShortcutVerdictStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _verdicts = Load();
    }

    public ShortcutVerdict Get(string shortcutPath)
    {
        ArgumentNullException.ThrowIfNull(shortcutPath);
        lock (_gate)
            return _verdicts.TryGetValue(shortcutPath, out var delete)
                ? delete ? ShortcutVerdict.Delete : ShortcutVerdict.Maintain
                : ShortcutVerdict.Unknown;
    }

    /// <summary>Todos os atalhos com decisão, com <c>true</c> quando o veredito é excluir.</summary>
    public IReadOnlyDictionary<string, bool> All()
    {
        lock (_gate)
            return new Dictionary<string, bool>(_verdicts, StringComparer.OrdinalIgnoreCase);
    }

    public void Set(string shortcutPath, ShortcutVerdict verdict) => SetMany([(shortcutPath, verdict)]);

    /// <summary>Aplica várias decisões e grava uma única vez; <see cref="ShortcutVerdict.Unknown"/> remove a decisão.</summary>
    public void SetMany(IEnumerable<(string Path, ShortcutVerdict Verdict)> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        lock (_gate)
        {
            foreach (var (path, verdict) in changes)
            {
                if (verdict is ShortcutVerdict.Unknown)
                    _verdicts.Remove(path);
                else
                    _verdicts[path] = verdict is ShortcutVerdict.Delete;
            }

            Save();
        }
    }

    private Dictionary<string, bool> Load()
    {
        try
        {
            if (File.Exists(_path)
                && JsonSerializer.Deserialize(File.ReadAllText(_path), ShortcutVerdictJsonContext.Default.DictionaryStringBoolean) is { } stored)
                return new Dictionary<string, bool>(stored, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Arquivo ilegível equivale a "nenhuma decisão": os atalhos voltam a ser perguntados.
        }

        return new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_verdicts, ShortcutVerdictJsonContext.Default.DictionaryStringBoolean));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A decisão continua valendo nesta sessão.
        }
    }
}
