namespace WinProvision.Providers.Chocolatey.Interop;

/// <summary>Shared identity facts of the Chocolatey provider.</summary>
public static class ChocolateyIdentity
{
    public const string ProviderId = "chocolatey";

    /// <summary>Organização do certificado que assina o <c>choco.exe</c> oficial.</summary>
    public const string Publisher = "Chocolatey Software, Inc";

    /// <summary>True for a value that can be passed to <c>choco</c> as a package id, version or argument (not an option).</summary>
    public static bool IsValidArgument(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Trim().StartsWith('-');
}
