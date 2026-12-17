using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>
/// Cobertura do sistema de idiomas. O inglês (<c>en</c>) é a fonte: toda chave usada no XAML ({t:Translate ...})
/// ou no C# (Localizer.T("...")) precisa existir nele. Os demais idiomas podem estar incompletos; as pendências
/// são gravadas em artifacts/localization/PENDENCIAS-TRADUCAO.md para revisão (ex.: com o Gemini).
/// </summary>
public sealed class LocalizationCoverageTests
{
    private static readonly Regex XamlKey = new(@"\{t:Translate\s+([^}]*?)\}", RegexOptions.Compiled);
    private static readonly Regex CodeKey = new(@"(?:Localizer\.T|TranslateExtension\.Translate)\(\s*""((?:[^""\\]|\\.)*)""\s*\)", RegexOptions.Compiled);

    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static string LanguagesRoot => Path.Combine(RepoRoot, "src", "Platform", "Platform.Localization", "Languages");

    private static string GuiRoot => Path.Combine(RepoRoot, "src", "WinProvision.Gui");

    private static Dictionary<string, HashSet<string>> ReadLocales()
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in Directory.GetDirectories(LanguagesRoot))
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string file in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                });
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: > 0 })
                        keys.Add(p.Name);
            }
            result[Path.GetFileName(dir)] = keys;
        }
        return result;
    }

    /// <summary>Chave → arquivos onde ela é usada, lidos de .axaml e .cs da GUI (sem bin/obj).</summary>
    private static Dictionary<string, SortedSet<string>> ReadUsedKeys()
    {
        var used = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(GuiRoot, "*.*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(file);
            if (ext is not (".axaml" or ".cs")) continue;
            // A própria extensão de marcação tem exemplos na documentação; não são chaves reais.
            if (Path.GetFileName(file) == "TranslateExtension.cs") continue;
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;

            string text = File.ReadAllText(file);
            string rel = Path.GetRelativePath(RepoRoot, file).Replace('\\', '/');
            var matches = XamlKey.Matches(text).Select(m => m.Groups[1].Value.Trim())
                .Concat(CodeKey.Matches(text).Select(m => Regex.Unescape(m.Groups[1].Value)));
            foreach (string key in matches.Where(k => k.Length > 0))
            {
                if (!used.TryGetValue(key, out var files)) used[key] = files = new SortedSet<string>(StringComparer.Ordinal);
                files.Add(rel);
            }
        }
        return used;
    }

    [Fact]
    public void EveryKeyUsedInUiExistsInEnglish()
    {
        var locales = ReadLocales();
        var used = ReadUsedKeys();

        var missing = used.Keys.Where(k => !locales["en"].Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0,
            "Chaves usadas na interface sem texto em en/strings.json (adicione a chave com o mesmo texto em inglês):\n  "
            + string.Join("\n  ", missing));
    }

    [Fact]
    public void WritesTranslationBacklogForReview()
    {
        var locales = ReadLocales();
        var used = ReadUsedKeys();
        var english = locales["en"].OrderBy(k => k, StringComparer.Ordinal).ToList();

        var sb = new StringBuilder();
        sb.AppendLine("# Pendências de tradução");
        sb.AppendLine();
        sb.AppendLine("Gerado automaticamente por `LocalizationCoverageTests`. Edite apenas o **valor** de cada chave no `strings.json` do idioma; não altere nem apague chaves.");
        sb.AppendLine();
        sb.AppendLine("- Preserve placeholders `{0}`, `{1}`... e o nome da marca `WinProvision Store`.");
        sb.AppendLine("- Chaves de `en` com valor vazio ou ausente no idioma aparecem abaixo.");
        sb.AppendLine();

        foreach (var (locale, keys) in locales.OrderBy(l => l.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (locale.Equals("en", StringComparison.OrdinalIgnoreCase)) continue;

            var pending = english.Where(k => !keys.Contains(k)).ToList();
            sb.AppendLine($"## `{locale}` — {pending.Count} pendente(s)");
            sb.AppendLine();
            if (pending.Count == 0) sb.AppendLine("Nenhuma pendência.");
            foreach (string key in pending)
                sb.AppendLine($"- `{key.Replace("`", "'")}`");
            sb.AppendLine();
        }

        var uiMissing = used.Keys.Where(k => !locales["en"].Contains(k)).ToList();
        sb.AppendLine($"## Chaves de interface sem entrada em `en` — {uiMissing.Count}");
        sb.AppendLine();
        foreach (string key in uiMissing.OrderBy(k => k, StringComparer.Ordinal))
            sb.AppendLine($"- `{key.Replace("`", "'")}` (usada em {string.Join(", ", used[key])})");

        string dir = Path.Combine(RepoRoot, "artifacts", "localization");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "PENDENCIAS-TRADUCAO.md"), sb.ToString(), new UTF8Encoding(false));
    }
}
