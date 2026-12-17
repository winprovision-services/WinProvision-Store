namespace WinProvision.Contracts.Providers;

/// <summary>Quanto um provedor informa a data de lançamento dos seus pacotes.</summary>
public enum ReleaseDateSupport
{
    /// <summary>O provedor não informa; a idade mínima das atualizações não age sobre ele.</summary>
    No = 0,

    /// <summary>Só alguns pacotes trazem a data; a idade mínima age apenas sobre esses.</summary>
    Partial = 1,

    /// <summary>Todos os pacotes trazem a data.</summary>
    Yes = 2,
}

/// <summary>
/// Optional capability: declares whether the provider reports release dates. A provider without it is treated as
/// <see cref="ReleaseDateSupport.No"/>.
/// </summary>
public interface IPackageReleaseDateSupport
{
    ReleaseDateSupport ReleaseDateSupport { get; }
}
