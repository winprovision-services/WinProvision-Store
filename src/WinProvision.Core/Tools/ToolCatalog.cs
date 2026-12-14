namespace WinProvision.Core.Tools;

/// <summary>
/// External tools that WinProvision needs in <c>Tools/</c>. <c>doctor</c> and <c>bootstrap tools</c> verify each one
/// through <see cref="IToolLocator"/> (binary present, SHA-256 declared and matching).
/// </summary>
public static class ToolCatalog
{
    public static IReadOnlyList<string> Required { get; } = ["gsudo", "winget-interop", "aria2", "pinget", "7zip-extra"];
}
