using Microsoft.Win32;
using WinProvision.Core.Storage;

namespace WinProvision.Providers.Provisioning.Office;

/// <summary>O Office Click-to-Run presente nesta máquina.</summary>
public sealed record OfficeInstallation(
    IReadOnlyList<string> ProductIds,
    string Version,
    string Architecture,
    string Language,
    string Channel,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ExcludedApps)
{
    /// <summary>Visio e Project são produtos próprios; os demais aplicativos vêm da suíte, menos os excluídos.</summary>
    public bool HasApp(string app) => app is "Visio" or "Project"
        ? ProductIds.Any(id => id.StartsWith(app, StringComparison.OrdinalIgnoreCase))
        : SuiteProductIds.Any(id => !(ExcludedApps.TryGetValue(id, out var excluded)
            && excluded.Contains(app, StringComparer.OrdinalIgnoreCase)));

    public IEnumerable<string> SuiteProductIds => ProductIds.Where(id =>
        !id.StartsWith("Visio", StringComparison.OrdinalIgnoreCase)
        && !id.StartsWith("Project", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Lê (sem alterar) a configuração do Click-to-Run no registro.</summary>
public sealed class OfficeInventory(IRegistryService registry)
{
    private const string Key = @"SOFTWARE\Microsoft\Office\ClickToRun\Configuration";

    private readonly IRegistryService _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    /// <summary><c>null</c> quando não há Office Click-to-Run.</summary>
    public OfficeInstallation? Read()
    {
        var products = Split(Value("ProductReleaseIds"));
        if (products.Count == 0)
            return null;

        return new OfficeInstallation(
            products,
            Value("VersionToReport"),
            Value("Platform").Equals("x86", StringComparison.OrdinalIgnoreCase) ? "32" : "64",
            Value("ClientCulture"),
            ChannelFrom(Value("UpdateChannel") is { Length: > 0 } channel ? channel : Value("CDNBaseUrl")),
            products.ToDictionary(id => id, id => Split(Value(id + ".ExcludedApps")), StringComparer.OrdinalIgnoreCase));
    }

    private string Value(string name) =>
        _registry.GetString(RegistryHive.LocalMachine, Key, name, RegistryView.Registry64) ?? "";

    private static IReadOnlyList<string> Split(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // O registro guarda o canal como URL da CDN terminada no GUID do canal.
    private static string ChannelFrom(string url) => url.TrimEnd('/').Split('/')[^1].ToLowerInvariant() switch
    {
        "492350f6-3a01-4f97-b9c0-c7c6ddf67d60" => "Current",
        "55336b82-a18d-4dd6-b5f6-9e5095c314a6" => "MonthlyEnterprise",
        "7ffbc6bf-bc32-4f92-8982-f9dd17fd3114" => "SemiAnnual",
        "7983bac0-e531-40cf-be00-fd24fe66619c" => "PerpetualVL2024",
        "5030841d-c919-4594-8d2d-84ae4f96e58e" => "PerpetualVL2021",
        _ => "",
    };
}
