namespace WinProvision.Contracts.Operations;

/// <summary>
/// HRESULT codes emitted by the Windows Package Manager (WinGet), in the 0x8A1500XX range.
/// Only codes already validated by real usage are listed here; the full table must be completed
/// from winget-cli's AppInstallerErrors.h (MIT, Microsoft Corporation) when the Installer/Catalog specialists are ported.
/// </summary>
public enum WinGetHResult : uint
{
    /// <summary>No manifest matched the requested package (APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND).</summary>
    NoManifestFound = 0x8A150014
}
