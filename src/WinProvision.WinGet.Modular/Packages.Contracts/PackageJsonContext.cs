using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Packages.Contracts;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(PackageOperationRequest))]
[JsonSerializable(typeof(PackageOperationResult))]
[JsonSerializable(typeof(PackageModuleDescriptor))]
[JsonSerializable(typeof(PackageEngineInformation))]
[JsonSerializable(typeof(PackageActionDescriptor))]
[JsonSerializable(typeof(PackageApiRequest))]
[JsonSerializable(typeof(PackageApiResult))]
[JsonSerializable(typeof(StructuredJsonFile))]
[JsonSerializable(typeof(PackageInstallerDescriptor))]
[JsonSerializable(typeof(PackageExecutionRequest))]
[JsonSerializable(typeof(PackageExecutionRequest[]))]
[JsonSerializable(typeof(PackageExecutionProgress))]
[JsonSerializable(typeof(PackageExecutionResponse))]
[JsonSerializable(typeof(PackageExecutionCancellation))]
[JsonSerializable(typeof(JsonElement))]
public partial class PackageJsonContext : JsonSerializerContext;
