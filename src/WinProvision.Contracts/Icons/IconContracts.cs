namespace WinProvision.Contracts.Icons;

/// <summary>Ícone resolvido: a função pedida e o SVG existente que a representa.</summary>
public sealed record IconDescriptor(string Key, string AbsolutePath);

/// <summary>
/// Resolve chaves semânticas (ex.: <c>action.add</c>) para ícones locais (BLOCO-28). Chaves desconhecidas devolvem <c>null</c>.
/// </summary>
public interface IIconCatalog
{
    IReadOnlyList<string> Keys { get; }

    IconDescriptor? Resolve(string semanticKey);
}
