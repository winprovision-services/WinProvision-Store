namespace WinProvision.Platform.Localization;

/// <summary>
/// Ponto de acesso único ao idioma da aplicação. A GUI chama <see cref="Initialize"/> uma vez na inicialização;
/// antes disso, <see cref="Current"/> usa o idioma padrão de <c>Languages/</c> ao lado do executável.
/// </summary>
public static class Localizer
{
    /// <summary>Idioma padrão do produto, igual ao padrão de <c>AppSettings.DisplayLanguage</c>.</summary>
    public const string DefaultLocale = "pt-br";

    private static readonly object Gate = new();
    private static LanguageEngine? _current;

    /// <summary>Pasta padrão dos idiomas: <c>Languages/</c> ao lado do executável.</summary>
    public static string DefaultLanguagesRoot => Path.Combine(AppContext.BaseDirectory, "Languages");

    public static LanguageEngine Current
    {
        get
        {
            lock (Gate)
            {
                return _current ??= LanguageEngine.Load(DefaultLanguagesRoot, DefaultLocale);
            }
        }
    }

    /// <summary>Define o idioma em uso (por exemplo, a configuração <c>Language</c>). Devolve o engine carregado.</summary>
    public static LanguageEngine Initialize(string requestedLocale, string? languagesRoot = null)
    {
        lock (Gate)
        {
            _current = LanguageEngine.Load(languagesRoot ?? DefaultLanguagesRoot, requestedLocale);
            return _current;
        }
    }

    /// <summary>Atalho: traduz uma chave com o idioma atual.</summary>
    public static string T(string key) => Current.Translate(key);
}
