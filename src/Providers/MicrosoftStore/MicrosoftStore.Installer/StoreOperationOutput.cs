// Avaliação da saída do store.exe e códigos de autoatualização derivados de UniGetUI.PackageEngine.Managers.MicrosoftStore/MicrosoftStoreOutput.cs (EvaluateOperationOutput, IsErrorLine, MentionsPurchaseRequired) e MicrosoftStore.cs (StatusControlCExit, DbgTerminateProcess, ErrorProcessAborted).
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Parsing;

namespace WinProvision.Providers.MicrosoftStore.Installer;

/// <summary>
/// Pure interpretation of <c>store.exe</c> output and exit codes. The Store CLI can report failure with exit code 0,
/// so the text must be read as well as the code. No I/O, so every rule is testable.
/// </summary>
public static class StoreOperationOutput
{
    /// <summary>STATUS_CONTROL_C_EXIT (0xC000013A): the AppX deployment service terminates <c>store.exe</c> while it registers a new Store version.</summary>
    public const int StatusControlCExit = unchecked((int)0xC000013A);

    /// <summary>DBG_TERMINATE_PROCESS (0x40010004), seen with the same self-update termination.</summary>
    public const int DbgTerminateProcess = unchecked((int)0x40010004);

    /// <summary>ERROR_PROCESS_ABORTED (1067), the same self-update termination reported as a Win32 error.</summary>
    public const int ErrorProcessAborted = 1067;

    private static readonly string[] FailurePhrases =
    [
        "Product not found",
        "Unknown parameter",
        "No product found",
        "No matches found",
        "Cannot show selection prompt",
        "Installation failed",
        "Update failed",
        "Access is denied",
        "Access denied",
    ];

    private static readonly string[] NotFoundPhrases =
    [
        "Product not found",
        "No product found",
        "No matches found",
    ];

    /// <summary>True when the exit code is the Store's own termination during a self-update, which is a success for the Store package.</summary>
    public static bool IsSelfUpdateTerminationCode(int exitCode) =>
        exitCode is StatusControlCExit or DbgTerminateProcess or ErrorProcessAborted;

    /// <summary>True when the Store reports that the signed-in account does not own the product.</summary>
    public static bool MentionsPurchaseRequired(IEnumerable<string> lines) =>
        lines.Any(line => IsPurchaseRequiredLine(BoxDrawingTableParser.StripAnsi(line)));

    /// <summary>
    /// The failure the output reports, or null when none is reported. Purchase-required wins over the generic error lines,
    /// because the Store prints it as an <c>Error:</c> line with exit code 0.
    /// </summary>
    public static OperationResult? FindFailure(IEnumerable<string> lines, string packageId)
    {
        foreach (string raw in lines)
        {
            string line = BoxDrawingTableParser.StripAnsi(raw).Trim();
            if (line.Length == 0)
                continue;

            if (IsPurchaseRequiredLine(line))
                return OperationResult.Fail(
                    OperationErrorCode.PurchaseRequired,
                    $"'{packageId}' não está licenciado para esta conta. Compre-o no aplicativo Microsoft Store.");

            if (!IsErrorLine(line) && !IsFailureLine(line))
                continue;

            var code = NotFoundPhrases.Any(p => line.Contains(p, StringComparison.OrdinalIgnoreCase))
                ? OperationErrorCode.PackageNotFound
                : OperationErrorCode.ProcessNonZeroExit;
            return OperationResult.Fail(code, $"'{packageId}': {line}");
        }

        return null;
    }

    internal static bool IsErrorLine(string line) =>
        line.StartsWith("Error:", StringComparison.OrdinalIgnoreCase)
        || line.StartsWith("Error executing command", StringComparison.OrdinalIgnoreCase)
        || line.StartsWith("Installation error:", StringComparison.OrdinalIgnoreCase)
        || line.Contains('❌');

    private static bool IsFailureLine(string line) =>
        line.StartsWith("Failed to ", StringComparison.OrdinalIgnoreCase)
        || FailurePhrases.Any(p => line.Contains(p, StringComparison.OrdinalIgnoreCase));

    // The Store prints "You don't own this product" with a typographic apostrophe at times, so only the stable words are matched.
    private static bool IsPurchaseRequiredLine(string line) =>
        line.Contains("t own this product", StringComparison.OrdinalIgnoreCase)
        || line.Contains("do not own this product", StringComparison.OrdinalIgnoreCase)
        || line.Contains("requires purchase", StringComparison.OrdinalIgnoreCase)
        || line.Contains("purchase required", StringComparison.OrdinalIgnoreCase);
}
