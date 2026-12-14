namespace WinProvision.Contracts.Operations;

/// <summary>
/// HRESULT codes emitted by the Windows Package Manager (WinGet), in the 0x8A1500XX range.
/// Valores conferidos contra a tabela oficial (winget-cli returnCodes.md, MIT, Microsoft Corporation).
/// The complete table lives in WinProvision.Providers.WinGet.Interop.WinGetReturnCodes.
/// </summary>
public enum WinGetHResult : uint
{
    /// <summary>No applications matched the query (APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND).</summary>
    NoApplicationsFound = 0x8A150014,

    /// <summary>No manifest matched the requested package (APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND).</summary>
    NoManifestFound = 0x8A150017
}
