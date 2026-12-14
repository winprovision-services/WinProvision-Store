namespace WinProvision.Providers.WinGet.Interop.WinRt;

/// <summary>Transport chosen for WinGet operations in the current context.</summary>
public enum WinGetTransport
{
    /// <summary>Manual WinRT activation through <c>winrtact.dll</c> is available.</summary>
    ComActivation = 0,

    /// <summary><c>winget.exe</c> / <c>pinget.exe</c> is the transport (the fallback path).</summary>
    CommandLine = 1,

    /// <summary>Neither transport is usable.</summary>
    Unavailable = 2
}

/// <summary>Selected transport with the reason, so the CLI can explain the choice.</summary>
public sealed record WinGetTransportChoice(WinGetTransport Transport, string Reason);

/// <summary>
/// Pure decision table: COM activation first, then the command-line client, otherwise unavailable.
/// Holds no I/O so every combination is unit-testable.
/// </summary>
public static class WinGetTransportSelector
{
    public static WinGetTransportChoice Select(bool comActivationAvailable, bool commandLineAvailable)
    {
        if (comActivationAvailable)
            return new WinGetTransportChoice(WinGetTransport.ComActivation, "Ativação COM nativa (winrtact.dll) disponível.");

        if (commandLineAvailable)
            return new WinGetTransportChoice(WinGetTransport.CommandLine, "Ativação COM indisponível; usando a CLI do WinGet.");

        return new WinGetTransportChoice(WinGetTransport.Unavailable, "Nem a ativação COM nem a CLI do WinGet estão disponíveis.");
    }
}
