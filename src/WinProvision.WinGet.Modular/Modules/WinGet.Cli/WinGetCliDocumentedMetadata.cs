using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.LiteralPolicy;
using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Cli;

[DocumentedTable("https://github.com/microsoft/winget-cli/tree/000f6b55151cb0f1afd2933bb54c62a4724b9ca8")]
internal static partial class WinGetCliDocumentedMetadata
{
    public const string Revision = "000f6b55151cb0f1afd2933bb54c62a4724b9ca8";
    public const string GlobalDocs = "https://learn.microsoft.com/en-us/windows/package-manager/winget/";
    private const string ResourceName = "WinProvision.Modules.WinGet.Cli.Data.winget-cli-return-codes-v1.29.380.json";

    public static ReturnCodeCatalog LoadCodes()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException();
        return JsonSerializer.Deserialize(stream, ReturnCodeJsonContext.Default.ReturnCodeCatalog)
            ?? throw new InvalidDataException();
    }

    internal sealed record ReturnCodeCatalog(string Source, string Revision, IReadOnlyList<ReturnCodeEntry> Entries);
    internal sealed record ReturnCodeEntry(string Hex, long Decimal, string Symbol, string Description, string Category,
        PackageOperationStarted OperationStarted = PackageOperationStarted.Unknown,
        string? StageSource = null, string? StageSymbol = null, bool BeforeStartForSinglePackageInstallOrUpgrade = false);

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(ReturnCodeCatalog))]
    private sealed partial class ReturnCodeJsonContext : JsonSerializerContext;
}
