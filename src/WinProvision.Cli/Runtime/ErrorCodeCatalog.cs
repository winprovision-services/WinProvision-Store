using System.Globalization;
using WinProvision.Contracts.Operations;

namespace WinProvision.Cli.Runtime;

/// <summary>Tradução de códigos HRESULT, MSI e Win32 para o verbo <c>error</c>. Tabela pequena e explícita (sem reflexão).</summary>
public static class ErrorCodeCatalog
{
    public sealed record Entry(string Name, string Description);

    private static readonly Dictionary<uint, Entry> Known = new()
    {
        [0] = new("SUCCESS", "Sucesso."),
        [2] = new("ERROR_FILE_NOT_FOUND", "Arquivo não encontrado."),
        [5] = new("ERROR_ACCESS_DENIED", "Acesso negado. Execute como Administrador."),
        [1603] = new("ERROR_INSTALL_FAILURE", "Falha fatal durante a instalação (Windows Installer)."),
        [1618] = new("ERROR_INSTALL_ALREADY_RUNNING", "Outra instalação do Windows Installer está em andamento."),
        [3010] = new("ERROR_SUCCESS_REBOOT_REQUIRED", "Sucesso; reinicialização do Windows necessária."),
        [0x80070005] = new("E_ACCESSDENIED", "Acesso negado (HRESULT)."),
        [(uint)WinGetHResult.NoApplicationsFound] = new(nameof(WinGetHResult.NoApplicationsFound), "Nenhum aplicativo corresponde à consulta."),
        [(uint)WinGetHResult.NoManifestFound] = new(nameof(WinGetHResult.NoManifestFound), "Nenhum manifesto encontrado para o pacote solicitado."),
    };

    /// <summary>Aceita decimal (<c>3010</c>) ou hexadecimal com prefixo (<c>0x8A150014</c>).</summary>
    public static bool TryParse(string raw, out uint value)
    {
        var text = raw.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(text[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);

        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    public static Entry? Find(uint code) => Known.TryGetValue(code, out var entry) ? entry : null;
}
