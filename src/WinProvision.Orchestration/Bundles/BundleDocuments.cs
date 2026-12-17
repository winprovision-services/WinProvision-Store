// Fachada de leitura e escrita de bundles para a GUI (BLOCO-34). A GUI só alcança o motor pela orquestração,
// então o codec de Engine.Base é exposto aqui sem referência direta do projeto da GUI.
using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Bundles;

namespace WinProvision.Orchestration.Bundles;

public static class BundleDocuments
{
    /// <summary>Detecta o formato (winget ou .ubundle) e converte o JSON em um bundle.</summary>
    public static OperationResult<PackageBundle> Parse(ReadOnlyMemory<byte> utf8Json) =>
        PackageBundleCodec.Parse(utf8Json);

    /// <summary>Escreve o bundle no formato pedido. Devolve quantas entradas foram omitidas (só no formato winget).</summary>
    public static int Write(Stream stream, PackageBundle bundle, BundleFormat format) =>
        PackageBundleCodec.Write(stream, bundle, format);
}
