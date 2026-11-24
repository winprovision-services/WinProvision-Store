using System.Text.Json;

namespace WinProvision.Core.Services;

internal static class WorkerElevationArguments
{
    public static string? Validate(IReadOnlyList<string> arguments, WorkerElevationProfile profile)
    {
        if (arguments.Count == 0) return "worker-argument-missing";
        if (profile.ReadArguments.TryGetValue(arguments[0], out int operands))
        {
            if (arguments.Count != operands + 1) return "worker-argument-count";
            return operands == 0 || (Path.IsPathFullyQualified(arguments[1]) && !HasShellCharacters(arguments[1]))
                ? null : "worker-argument-invalid";
        }

        if (arguments.Count != 1) return "worker-argument-count";
        string payload = arguments[0];
        if (payload.Length > 32768 || payload.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '=')))
            return "worker-argument-unknown";

        try
        {
            using JsonDocument document = JsonDocument.Parse(Convert.FromBase64String(payload));
            JsonElement envelope = document.RootElement;
            string? rejection = Inspect(envelope);
            if (rejection is not null) return rejection;

            if (!HasOnlyFields(envelope, profile.EnvelopeFields)
                || !envelope.TryGetProperty("RegistrationKey", out var registration)
                || registration.ValueKind != JsonValueKind.String || registration.GetString() != profile.Registration
                || !envelope.TryGetProperty("Operation", out var operation)
                || !HasOnlyFields(operation, profile.OperationFields)
                || !operation.TryGetProperty("Operation", out var code) || code.ValueKind != JsonValueKind.Number
                || !code.TryGetInt32(out int operationCode))
                return "worker-argument-unknown";

            WorkerElevationRoute? route = profile.MutationRoutes.FirstOrDefault(candidate => candidate.Operation == operationCode);
            if (route is null) return "worker-route-unknown";
            foreach (JsonProperty field in operation.EnumerateObject())
            {
                if (field.Value.ValueKind == JsonValueKind.Null || route.Fields.Contains(field.Name, StringComparer.Ordinal))
                    continue;
                return "worker-argument-unknown";
            }

            if (!operation.TryGetProperty("Options", out var options) || options.ValueKind == JsonValueKind.Null)
                return null;
            if (options.ValueKind != JsonValueKind.Array) return "worker-argument-invalid";

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement option in options.EnumerateArray())
            {
                if (!HasOnlyFields(option, profile.OptionFields)
                    || !option.TryGetProperty("Name", out var name) || name.ValueKind != JsonValueKind.String
                    || !option.TryGetProperty("Value", out var value) || value.ValueKind != JsonValueKind.String)
                    return "worker-argument-invalid";
                string key = name.GetString()!;
                if (!seen.Add(key)) return "worker-argument-duplicate";
                if (!route.Options.Contains(key, StringComparer.Ordinal)) return "worker-argument-unknown";
            }
            return null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return "worker-argument-unknown";
        }
    }

    private static bool HasOnlyFields(JsonElement element, string[] fields) =>
        element.ValueKind == JsonValueKind.Object && element.EnumerateObject().All(field => fields.Contains(field.Name, StringComparer.Ordinal));

    private static string? Inspect(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String && HasShellCharacters(element.GetString()!))
            return "worker-argument-shell-character";

        if (element.ValueKind == JsonValueKind.Object)
        {
            var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!fields.Add(property.Name)) return "worker-argument-duplicate";
                string? rejection = Inspect(property.Value);
                if (rejection is not null) return rejection;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                string? rejection = Inspect(item);
                if (rejection is not null) return rejection;
            }
        }
        return null;
    }

    private static bool HasShellCharacters(string value) =>
        value.Any(c => char.IsControl(c) || c is '&' or '|' or '<' or '>' or ';' or '`' or '$');
}
