using WinProvision.Core.Services;
using WinProvision.Copy;

namespace WinProvision.Store.Services;

public sealed class NoticeCatalogService
{
    private const string CatalogResourceName = "WinProvision.Store.Assets.notices.json";
    private readonly ICopyProvider _copy;

    public NoticeCatalogService(ICopyProvider? copy = null)
    {
        _copy = copy ?? new CopyProvider();
        Catalog = LoadCatalog();
    }

    public NoticeCatalog Catalog { get; }

    public string ResolveText(string key) => _copy.Get(new(key));

    private static NoticeCatalog LoadCatalog()
    {
        try
        {
            using Stream stream = typeof(NoticeCatalogService).Assembly.GetManifestResourceStream(CatalogResourceName)
                ?? throw new FileNotFoundException("Catálogo de avisos embedded não encontrado.");
            using var reader = new StreamReader(stream);
            return NoticeCatalog.Load(reader.ReadToEnd(),
                message => CoreLog.Information("NoticeCatalog", message));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            CoreLog.Warning(exception, "NoticeCatalog.LoadEmbedded");
            return NoticeCatalog.Default;
        }
    }
}
