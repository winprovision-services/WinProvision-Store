using System.Text.Json;
using WinProvision.Core.Models;

namespace WinProvision.Store.Services;

internal static class UpdateInventory
{
    internal sealed record Row(UpgradablePackage Package, bool HasUpdate, bool HasApplicableInstaller);

    internal static int Count(JsonElement? data) => data is { ValueKind: JsonValueKind.Array } rows ? rows.GetArrayLength() : 0;

    internal static string Sample(JsonElement? data) => data is { ValueKind: JsonValueKind.Array } rows
        ? string.Join(", ", rows.EnumerateArray().Take(3).Select(row => Text(row, "Id"))) : "";

    internal static string Sample(IEnumerable<UpgradablePackage> packages) =>
        string.Join(", ", packages.Take(3).Select(package => $"{package.Id}@{package.Source}"));

    internal static List<Row> Parse(JsonElement data) => data.EnumerateArray().Select(row => new Row(
        new UpgradablePackage
        {
            Id = Text(row, "Id"), Name = Text(row, "Name"), Source = Text(row, "Source"),
            CurrentVersion = Text(row, "Version"), AvailableVersion = Text(row, "AvailableVersion"),
            Publisher = Text(row, "Publisher")
        }, IsTrue(row, "IsUpdateAvailable"), IsTrue(row, "HasApplicableInstaller"))).ToList();

    internal static List<UpgradablePackage> Select(IEnumerable<Row> rows, bool updates) => rows
        .Where(row => row.Package.CurrentVersion.Length != 0 && (!updates
            || (row.HasUpdate && row.HasApplicableInstaller && row.Package.AvailableVersion.Length != 0)))
        .Select(row => row.Package).ToList();

    private static bool IsTrue(JsonElement row, string field) =>
        row.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static string Text(JsonElement row, string field) =>
        row.TryGetProperty(field, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
