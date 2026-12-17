using WinProvision.Contracts.Settings;
using WinProvision.Platform.InstallOptions;
using Xunit;

namespace WinProvision.Platform.Tests;

using InstallOptions = WinProvision.Contracts.Packages.InstallOptions;

public sealed class EnvironmentVariableExpanderTests
{
    private static string? Lookup(string name) => name switch { "WP_DIR" => @"C:\Dados", "WP_FLAG" => "a & b", _ => null };

    [Theory]
    [InlineData("<WP_DIR>\\app", false, @"C:\Dados\app")]
    [InlineData("%WP_DIR%\\app", false, @"%WP_DIR%\app")]
    [InlineData("%WP_DIR%\\app", true, @"C:\Dados\app")]
    [InlineData("<WP_DIR>\\app", true, @"<WP_DIR>\app")]
    [InlineData("<DESCONHECIDA>\\x", false, @"<DESCONHECIDA>\x")]
    [InlineData("100%\\x", true, @"100%\x")]
    [InlineData("<>", false, "<>")]
    [InlineData("a <b", false, "a <b")]
    public void ExpandsOnlyTheChosenSyntax(string value, bool percent, string expected) =>
        Assert.Equal(expected, EnvironmentVariableExpander.Expand(value, percent, Lookup));

    [Fact]
    public void EmptyValueIsReturnedAsIs()
    {
        Assert.Equal(string.Empty, EnvironmentVariableExpander.Expand(null, false));
        Assert.Equal(string.Empty, EnvironmentVariableExpander.Expand("", true));
    }

    [Fact]
    public void LocationUsesChosenSyntaxAndKeepsPackagePlaceholders()
    {
        Environment.SetEnvironmentVariable("WP_TEST_ROOT", @"D:\Raiz");
        try
        {
            Assert.Equal(@"D:\Raiz\App\x", InstallOptionsPipeline.ExpandLocation("<WP_TEST_ROOT>/%NAME%/%PACKAGE%", "x", "App"));
            Assert.Equal(@"%WP_TEST_ROOT%\App\x", InstallOptionsPipeline.ExpandLocation("%WP_TEST_ROOT%/%NAME%/%PACKAGE%", "x", "App"));
            Assert.Equal(@"D:\Raiz\App\x", InstallOptionsPipeline.ExpandLocation("%WP_TEST_ROOT%/%NAME%/%PACKAGE%", "x", "App", percentSyntax: true));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WP_TEST_ROOT", null);
        }
    }

    [Fact]
    public void SecureExpandsArgumentsThenStripsShellOperators()
    {
        Environment.SetEnvironmentVariable("WP_TEST_FLAG", "safe & rm");
        try
        {
            var options = new InstallOptions { InstallParameters = "--flag=<WP_TEST_FLAG> --dir=%WP_TEST_FLAG%" };

            var angle = InstallOptionsPipeline.Secure(options, new InstallOptionsSettings { AllowCustomArguments = true });
            Assert.Equal("--flag=safe  rm --dir=%WP_TEST_FLAG%", angle.InstallParameters);

            var percent = InstallOptionsPipeline.Secure(options,
                new InstallOptionsSettings { AllowCustomArguments = true, ExpandEnvVarsWithPercentSyntax = true });
            Assert.Equal("--flag=WP_TEST_FLAG --dir=safe  rm", percent.InstallParameters);
        }
        finally
        {
            Environment.SetEnvironmentVariable("WP_TEST_FLAG", null);
        }
    }
}
