using System.Text.RegularExpressions;

namespace WinProvision.Providers.MicrosoftStore.Interop;

/// <summary>Shared identity facts of the Microsoft Store provider (<c>msstore</c>).</summary>
public static partial class StoreIdentity
{
    public const string ProviderId = "msstore";

    /// <summary>Product ID of the Microsoft Store app itself (<c>Microsoft.WindowsStore_8wekyb3d8bbwe</c>).</summary>
    public const string StoreProductId = "9WZDNCRFJBMP";

    /// <summary>Package family name of the Microsoft Store app.</summary>
    public const string StorePackageFamilyName = "Microsoft.WindowsStore_8wekyb3d8bbwe";

    /// <summary>
    /// True for a Store product ID. The Store prints 12- or 14-character alphanumeric IDs
    /// (for example <c>9WZDNCRFJBMP</c> and <c>XP9KHM4BK9FZ7Q</c>).
    /// </summary>
    public static bool IsProductId(string? value) =>
        value is { Length: 12 or 14 } v && v.All(char.IsAsciiLetterOrDigit);

    /// <summary>True for a package family name such as <c>SpotifyAB.SpotifyMusic_zpdnekdrzrea0</c>.</summary>
    public static bool IsPackageFamilyName(string? value) =>
        value is { Length: > 0 } && PackageFamilyNameRegex().IsMatch(value.Trim());

    [GeneratedRegex(@"^[A-Za-z0-9.\-]{3,50}_[a-z0-9]{13}$")]
    private static partial Regex PackageFamilyNameRegex();
}

/// <summary>
/// Two-way cache between Store product IDs and package family names, learned from <c>store show</c>.
/// <c>store installed</c> reports apps only by display name, so the Inventory uses this map to recover the product ID.
/// Owned by the orchestrator and injected into the specialists, so they never reference each other.
/// </summary>
public sealed class StoreIdentityMap
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _productByFamily = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _familyByProduct = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Records that a package family belongs to a product. Invalid values are ignored.</summary>
    public void RememberFamily(string familyName, string productId)
    {
        if (!StoreIdentity.IsPackageFamilyName(familyName) || !StoreIdentity.IsProductId(productId))
            return;

        string family = familyName.Trim();
        string product = productId.Trim().ToUpperInvariant();
        lock (_lock)
        {
            _productByFamily[family] = product;
            _familyByProduct[product] = family;
        }
    }

    /// <summary>The product ID that owns a package family, or null when it is unknown.</summary>
    public string? ProductIdForFamily(string? familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName))
            return null;

        lock (_lock)
        {
            return _productByFamily.GetValueOrDefault(familyName.Trim());
        }
    }

    /// <summary>The package family of a product ID, or null when it is unknown.</summary>
    public string? FamilyForProductId(string? productId)
    {
        if (string.IsNullOrWhiteSpace(productId))
            return null;

        lock (_lock)
        {
            return _familyByProduct.GetValueOrDefault(productId.Trim().ToUpperInvariant());
        }
    }
}
