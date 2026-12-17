// Aplicação das Preferências de interface (BLOCO-109). Inspirado em UniGetUI.Avalonia.App.ApplyTheme —
// Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md.
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using WinProvision.Contracts.Settings;

namespace WinProvision.Gui.Shell;

/// <summary>Traduz <see cref="InterfaceSettings"/> em tema, fonte e modo do menu do aplicativo em execução.</summary>
public static class InterfaceAppearance
{
    private const string FontResourceKey = "ContentControlThemeFontFamily";

    /// <summary>Valor gravado → variante de tema do Avalonia; qualquer outro valor segue o sistema.</summary>
    public static ThemeVariant ThemeVariantFor(string theme) => theme switch
    {
        "light" => ThemeVariant.Light,
        "dark" => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    /// <summary>Fonte de interface do Windows: Segoe UI Variable no Windows 11 e Segoe UI nas versões anteriores.</summary>
    public static string SystemFontName() =>
        OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "Segoe UI Variable Text" : "Segoe UI";

    public static void Apply(Application app, InterfaceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(settings);

        app.RequestedThemeVariant = ThemeVariantFor(settings.Theme);

        if (settings.UseSystemFont)
            app.Resources[FontResourceKey] = new FontFamily(SystemFontName());
        else
            app.Resources.Remove(FontResourceKey);
    }
}
