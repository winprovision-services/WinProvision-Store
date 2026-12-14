using WinProvision.Contracts.Operations;

namespace WinProvision.Core.Tools;

/// <summary>
/// Resolves a verified external tool from <c>Tools/</c>. Provider specialists depend on this abstraction, never on <see cref="ToolRegistry"/> directly.
/// </summary>
public interface IToolLocator
{
    Task<OperationResult<ToolLocation>> ResolveAsync(string toolName, CancellationToken cancellationToken = default);
}
