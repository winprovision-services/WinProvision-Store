using WinProvision.Contracts.Settings;

namespace WinProvision.Gui.Shell;

/// <summary>
/// Cópia em memória das preferências de interface para quem decide na hora de desenhar (listas, detalhes).
/// Atualizada pelo App quando as configurações carregam ou mudam; os padrões são os de <see cref="InterfaceSettings"/>.
/// </summary>
public static class InterfacePreferences
{
    private static volatile InterfaceSettings _current = new();

    public static InterfaceSettings Current
    {
        get => _current;
        set => _current = value ?? new InterfaceSettings();
    }
}
