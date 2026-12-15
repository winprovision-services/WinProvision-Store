namespace WinProvision.Contracts.Icons;

/// <summary>
/// Metadados de um ícone semântico já resolvido. <see cref="AbsolutePath"/> aponta para um SVG existente e verificado
/// pelo catálogo, sem qualquer dependência de framework de interface.
/// </summary>
public sealed record IconDescriptor(
    string Key,
    string AbsolutePath,
    string Style,
    int Size,
    string ColorRole,
    string Category);

/// <summary>
/// Resolve chaves semânticas (ex.: <c>action.add</c>) para ícones locais (BLOCO-28). Aliases são resolvidos para o
/// ícone de destino; chaves desconhecidas devolvem <c>null</c>.
/// </summary>
public interface IIconCatalog
{
    IReadOnlyList<string> Keys { get; }

    IconDescriptor? Resolve(string semanticKey);
}
