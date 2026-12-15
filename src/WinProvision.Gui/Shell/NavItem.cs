// Itens de navegação da barra lateral. Cada página é uma pasta em Features/ e é portada em seu próprio bloco.
namespace WinProvision.Gui.Shell;

/// <param name="Key">Identificador estável da página (ex.: "Discover").</param>
/// <param name="Title">Rótulo exibido na barra lateral (pt-BR).</param>
/// <param name="IconPath">Ícone Microsoft Fluent (MIT) em avares://.</param>
/// <param name="PlannedBlock">Bloco do roteiro que porta a página completa.</param>
public sealed record NavItem(string Key, string Title, string IconPath, string PlannedBlock);
