using System.Net;
using System.Text;
using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.NuGet;
using Xunit;

namespace WinProvision.Engine.Tests;

public sealed class NuGetLiteClientTests : IDisposable
{
    private const string V3Index = "https://feed.test/v3/index.json";
    private const string V3Base = "https://feed.test/v3/flat/";
    private const string V2Base = "https://feed.test/v2";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "winprovision-engine-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); }
        catch (IOException) { /* best effort cleanup of test artifacts */ }
    }

    private sealed class RoutingHandler(IReadOnlyDictionary<string, (HttpStatusCode Status, string Body)> routes)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            if (!routes.TryGetValue(url, out var route))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

            var response = new HttpResponseMessage(route.Status)
            {
                Content = new StringContent(route.Body, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }

    private static NuGetLiteClient ClientFor(IReadOnlyDictionary<string, (HttpStatusCode Status, string Body)> routes) =>
        new(new HttpClient(new RoutingHandler(routes)));

    [Theory]
    [InlineData("Git.Git", true)]
    [InlineData("Newtonsoft.Json", true)]
    [InlineData("", false)]
    [InlineData("bad id", false)]
    [InlineData("../evil", false)]
    [InlineData("a'b", false)]
    public void ValidatesPackageIds(string id, bool expected)
    {
        Assert.Equal(expected, NuGetLiteClient.IsValidPackageId(id));
    }

    [Fact]
    public async Task RejectsMalformedIdBeforeAnyRequest()
    {
        var result = await ClientFor(new Dictionary<string, (HttpStatusCode, string)>())
            .GetVersionsAsync(new NuGetFeed("https://feed.test", NuGetFeedKind.V3), "bad id");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task LocalFolderListsOnlyVersionsOfTheExactIdHighestFirst()
    {
        Directory.CreateDirectory(_folder);
        foreach (var name in new[] { "Foo.1.0.0.nupkg", "Foo.2.10.0.nupkg", "Foo.2.9.0.nupkg", "Foo.Bar.5.0.0.nupkg", "Foo.Bar.nupkg" })
            File.WriteAllText(Path.Combine(_folder, name), string.Empty);

        var result = await new NuGetLiteClient(new HttpClient())
            .GetVersionsAsync(new NuGetFeed(_folder, NuGetFeedKind.LocalFolder), "Foo");

        Assert.Equal(OperationStatus.Success, result.Status);
        Assert.Equal(["2.10.0", "2.9.0", "1.0.0"], result.Value);
    }

    [Fact]
    public async Task LocalFolderMissingFailsCleanly()
    {
        var result = await new NuGetLiteClient(new HttpClient())
            .GetVersionsAsync(new NuGetFeed(_folder, NuGetFeedKind.LocalFolder), "Foo");

        Assert.Equal(OperationStatus.Failed, result.Status);
    }

    [Fact]
    public async Task V3ResolvesFlatContainerThenListsVersions()
    {
        var routes = new Dictionary<string, (HttpStatusCode, string)>
        {
            [V3Index] = (HttpStatusCode.OK, """
                {"version":"3.0.0","resources":[
                  {"@id":"https://feed.test/v3/search","@type":"SearchQueryService"},
                  {"@id":"https://feed.test/v3/flat/","@type":"PackageBaseAddress/3.0.0"}
                ]}
                """),
            [V3Base + "git.git/index.json"] = (HttpStatusCode.OK, """{"versions":["2.45.0","2.46.0-rc.1","2.44.0"]}"""),
        };

        var result = await ClientFor(routes).GetVersionsAsync(new NuGetFeed(V3Index, NuGetFeedKind.V3), "Git.Git");

        Assert.Equal(OperationStatus.Success, result.Status);
        Assert.Equal(["2.46.0-rc.1", "2.45.0", "2.44.0"], result.Value);
    }

    [Fact]
    public async Task V3WithoutPackageBaseAddressReturnsEmptyList()
    {
        var routes = new Dictionary<string, (HttpStatusCode, string)>
        {
            [V3Index] = (HttpStatusCode.OK, """{"version":"3.0.0","resources":[]}"""),
        };

        var result = await ClientFor(routes).GetVersionsAsync(new NuGetFeed(V3Index, NuGetFeedKind.V3), "Git.Git");

        Assert.Equal(OperationStatus.Success, result.Status);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task V2ReadsVersionElementsFromTheFeedStream()
    {
        const string feed = """
            <?xml version="1.0" encoding="utf-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom"
                  xmlns:d="http://schemas.microsoft.com/ado/2007/08/dataservices"
                  xmlns:m="http://schemas.microsoft.com/ado/2007/08/dataservices/metadata">
              <entry><m:properties><d:Id>Git.Git</d:Id><d:Version>1.0.0</d:Version></m:properties></entry>
              <entry><m:properties><d:Id>Git.Git</d:Id><d:Version>2.0.0</d:Version></m:properties></entry>
            </feed>
            """;

        var routes = new Dictionary<string, (HttpStatusCode, string)>
        {
            [V2Base + "/FindPackagesById()?id='Git.Git'"] = (HttpStatusCode.OK, feed),
        };

        var result = await ClientFor(routes).GetVersionsAsync(new NuGetFeed(V2Base, NuGetFeedKind.V2), "Git.Git");

        Assert.Equal(OperationStatus.Success, result.Status);
        Assert.Equal(["2.0.0", "1.0.0"], result.Value);
    }

    [Fact]
    public async Task HttpErrorBecomesNetworkFailureNotAnException()
    {
        var routes = new Dictionary<string, (HttpStatusCode, string)>
        {
            [V3Index] = (HttpStatusCode.InternalServerError, "{}"),
        };

        var result = await ClientFor(routes).GetVersionsAsync(new NuGetFeed(V3Index, NuGetFeedKind.V3), "Git.Git");

        Assert.Equal(OperationStatus.Failed, result.Status);
        Assert.Equal(OperationErrorCode.NetworkUnavailable, result.ErrorCode);
    }

    [Fact]
    public async Task MalformedJsonBecomesCatalogErrorNotAnException()
    {
        var routes = new Dictionary<string, (HttpStatusCode, string)>
        {
            [V3Index] = (HttpStatusCode.OK, "{not json"),
        };

        var result = await ClientFor(routes).GetVersionsAsync(new NuGetFeed(V3Index, NuGetFeedKind.V3), "Git.Git");

        Assert.Equal(OperationErrorCode.CatalogError, result.ErrorCode);
    }
}
