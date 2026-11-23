namespace WinProvision.LiteralPolicy;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class DocumentedTableAttribute(string source) : Attribute
{
    public string Source { get; } = source;
}

