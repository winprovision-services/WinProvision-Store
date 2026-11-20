using System.Text.Json.Serialization;

namespace WinProvision.Packages.Contracts;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(PackageOperationRequest))]
[JsonSerializable(typeof(PackageOperationResult))]
[JsonSerializable(typeof(PackageModuleDescriptor))]
[JsonSerializable(typeof(PackageApiRequest))]
[JsonSerializable(typeof(PackageApiResult))]
public partial class PackageJsonContext : JsonSerializerContext;
