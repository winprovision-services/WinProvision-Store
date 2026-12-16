namespace WinProvision.Core.Tools;

/// <summary>
/// SHA-256 das ferramentas, compilados no executável: trocar um binário e o <c>tool.json</c> ao lado dele não basta.
/// Ao atualizar uma ferramenta, atualize aqui também (um teste confere as duas fontes).
/// </summary>
public static class ToolPins
{
    public static IReadOnlyDictionary<string, string> Official { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["7zip-extra/win-x64"] = "256feca8e274e5da655e2a284fabafd9f554365eb164862089dacd4e8276d282",
        ["aria2/win-x64"] = "be2099c214f63a3cb4954b09a0becd6e2e34660b886d4c898d260febfe9d70c2",
        ["gsudo/win-x64"] = "806c1160adcc50f168dd9037880a593d12aace9601206368368b8288689238e0",
        ["pinget/win-x64"] = "f447c31d2dd0f326d2e086649a50124e697eae37c52effe377c15d71b9c365af",
        ["pinget/win-arm64"] = "374e8064f1ab8c3b3331952e49cfd717067c38661636360f600e7a52f6085d1c",
        ["winget-interop/win-x64"] = "e25048cd0cce68f9d9bc50410ffab104992ce7b6a79b7a3f4e3e78aaeb0657e7",
        ["winget-interop/win-arm64"] = "d814b74ca12345205e87dcdb9e0c2f2140223c087d9d9cbc9fb6176d931f6e22"
    };
}
