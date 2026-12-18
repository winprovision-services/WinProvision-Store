using System.Text;
using System.Text.Json;

namespace WinProvision.Platform.Icons;

/// <summary>
/// Índice v3 (<c>{"version":3,"icons":{"winget:Id":"winget/...png"}}</c>) em forma compacta: guarda os bytes do
/// próprio JSON e, por entrada, só o hash da chave e a posição do caminho. Cerca de 2 MB para 24 mil entradas,
/// sem uma string por chave ou valor.
/// </summary>
public sealed class PackageIconIndex
{
    private readonly byte[] _json;
    private readonly ulong[] _hashes;
    private readonly (int Start, int Length)[] _paths;

    private PackageIconIndex(byte[] json, ulong[] hashes, (int, int)[] paths)
    {
        _json = json;
        _hashes = hashes;
        _paths = paths;
    }

    public int Count => _hashes.Length;

    public static PackageIconIndex Parse(byte[] json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var hashes = new List<ulong>(32 * 1024);
        var paths = new List<(int, int)>(32 * 1024);
        var reader = new Utf8JsonReader(json);
        var version = 0;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
                continue;

            if (reader.ValueTextEquals("version"u8))
            {
                reader.Read();
                version = reader.GetInt32();
            }
            else if (reader.ValueTextEquals("icons"u8))
            {
                reader.Read();
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var key = reader.GetString()!;
                    reader.Read();
                    if (reader.TokenType != JsonTokenType.String || reader.ValueIsEscaped || !IsSafePath(reader.ValueSpan))
                        continue;

                    hashes.Add(Hash(key));
                    paths.Add(((int)reader.TokenStartIndex + 1, reader.ValueSpan.Length));
                }
            }
        }

        if (version != 3)
            throw new JsonException("Versão do índice de ícones não suportada.");

        var sortedHashes = hashes.ToArray();
        var sortedPaths = paths.ToArray();
        Array.Sort(sortedHashes, sortedPaths);
        return new PackageIconIndex(json, sortedHashes, sortedPaths);
    }

    /// <summary>Caminho relativo do ícone do pacote; nulo quando o índice não o conhece.</summary>
    public string? Find(string providerId, string packageId, string? source)
    {
        ArgumentNullException.ThrowIfNull(providerId);
        ArgumentNullException.ThrowIfNull(packageId);

        if (providerId == "winget" && source == "msstore")
            providerId = "msstore";
        else if (providerId == "chocolatey")
            providerId = "choco"; // O app identifica o provedor como "chocolatey"; o índice usa o prefixo curto.

        var found = Lookup($"{providerId}:{packageId}");
        if (found is not null || providerId != "choco")
            return found;

        // Chocolatey: variantes .install/.portable usam o ícone do pacote base, e o UniGetUI indexa pelo mesmo nome.
        var name = packageId
            .Replace(".install", "", StringComparison.OrdinalIgnoreCase)
            .Replace(".portable", "", StringComparison.OrdinalIgnoreCase);
        return Lookup("choco:" + name) ?? Lookup("unigetui:" + name.Replace('.', '-'));
    }

    private string? Lookup(string key)
    {
        var position = Array.BinarySearch(_hashes, Hash(key));
        if (position < 0)
            return null;

        var (start, length) = _paths[position];
        return Encoding.ASCII.GetString(_json, start, length);
    }

    /// <summary>FNV-1a de 64 bits, sem diferenciar maiúsculas.</summary>
    private static ulong Hash(string key)
    {
        var hash = 14695981039346656037UL;
        foreach (var character in key)
            hash = (hash ^ char.ToLowerInvariant(character)) * 1099511628211UL;

        return hash;
    }

    /// <summary>Só caminhos relativos simples: o índice vem da rede e vira parte de uma URL.</summary>
    private static bool IsSafePath(ReadOnlySpan<byte> path)
    {
        if (path.IsEmpty || path[0] == '/' || path.IndexOf(".."u8) >= 0)
            return false;

        foreach (var value in path)
        {
            if (!char.IsAsciiLetterOrDigit((char)value) && value is not ((byte)'/' or (byte)'.' or (byte)'-' or (byte)'_'))
                return false;
        }

        return true;
    }
}
