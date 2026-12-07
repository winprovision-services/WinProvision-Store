using WinProvision.Copy;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class CopyProviderArgumentTests
{
    [Fact]
    public void PluralRejectsDuplicateImplicitCountWithClearMessage()
    {
        var copy = new CopyProvider();

        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            copy.Plural(new("settings.cache.usage"), 1, CopyArgument.Number("count", 1)));

        Assert.Contains("count", exception.Message, StringComparison.Ordinal);
        Assert.Contains("more than once", exception.Message, StringComparison.Ordinal);
    }
}
