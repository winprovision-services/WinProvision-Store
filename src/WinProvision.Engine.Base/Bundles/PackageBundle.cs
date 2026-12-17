namespace WinProvision.Engine.Base.Bundles;

/// <summary>Formatos de bundle suportados para importação e exportação.</summary>
public enum BundleFormat
{
    /// <summary>JSON de <c>winget export</c> (schema 2.0). Só representa os provedores <c>winget</c> e <c>msstore</c>.</summary>
    Winget = 0,

    /// <summary>Arquivo <c>.ubundle</c> do UniGetUI (export_version 3). Representa todos os provedores.</summary>
    UniGetUI = 1
}

/// <summary>
/// Um pacote dentro de um bundle. <paramref name="ProviderId"/> usa os identificadores canônicos
/// (<c>winget</c>, <c>msstore</c>, <c>chocolatey</c>).
/// </summary>
public sealed record BundleEntry(
    string ProviderId,
    string PackageId,
    string? Name = null,
    string? Version = null,
    string? Source = null)
{
    /// <summary>Objeto <c>InstallationOptions</c> do .ubundle, em JSON; nulo quando a entrada não o traz.</summary>
    public string? InstallationOptions { get; init; }

    /// <summary>Objeto <c>Updates</c> do .ubundle, em JSON; preservado para não se perder ao salvar.</summary>
    public string? Updates { get; init; }
}

/// <summary>Pacote listado só para registro (origem local ou gerenciador que o motor não tem).</summary>
public sealed record IncompatibleBundleEntry(string PackageId, string Name, string Version, string Source);

/// <summary>Lista de pacotes independente de formato.</summary>
public sealed record PackageBundle(IReadOnlyList<BundleEntry> Entries)
{
    public IReadOnlyList<IncompatibleBundleEntry> Incompatible { get; init; } = [];
}
