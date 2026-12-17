using WinProvision.Gui.Features.Shortcuts;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class StartMenuFolderRulesTests : IDisposable
{
    private const string Key = "winget\\Mozilla.Firefox";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-startmenu-" + Guid.NewGuid().ToString("N"));
    private readonly string _programs;
    private readonly StartMenuFolderStore _store;
    private readonly StartMenuRelocator _relocator;

    public StartMenuFolderRulesTests()
    {
        _programs = Path.Combine(_root, "Programs");
        Directory.CreateDirectory(_programs);
        _store = new StartMenuFolderStore(Path.Combine(_root, "folders.json"));
        _relocator = new StartMenuRelocator(_store, _programs, () => [.. Directory.EnumerateFiles(_programs, "*.lnk", SearchOption.AllDirectories)]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string Lnk(string relative)
    {
        var path = Path.Combine(_programs, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Theory]
    [InlineData("Navegadores", true)]
    [InlineData("A/B", true)]
    [InlineData("..\\Fora", false)]
    [InlineData("C:\\Windows", false)]
    [InlineData("A\\..\\B", false)]
    [InlineData("", false)]
    public void OnlySimpleSubfoldersOfProgramsResolve(string folder, bool valid)
    {
        var target = _relocator.ResolveTargetDirectory(folder);
        Assert.Equal(valid, target is not null);
        if (target is not null)
            Assert.StartsWith(_programs, target, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RulesAndRelocationsSurviveRestart()
    {
        _store.SetRule(Key, "Navegadores");
        _store.AddRelocation(Key, "a.lnk", "b.lnk");

        var reloaded = new StartMenuFolderStore(Path.Combine(_root, "folders.json"));
        Assert.Equal("Navegadores", reloaded.GetRule(Key.ToUpperInvariant()));
        Assert.Equal([("a.lnk", "b.lnk")], reloaded.RelocationsFor(Key));

        reloaded.SetRule(Key, "");
        Assert.Null(new StartMenuFolderStore(Path.Combine(_root, "folders.json")).GetRule(Key));
    }

    [Fact]
    public void NewShortcutOfThePackageMovesToTheRuleFolder()
    {
        _store.SetRule(Key, "Navegadores");
        var before = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var created = Lnk("Mozilla Firefox.lnk");

        Assert.Equal(1, _relocator.HandleNewShortcuts(Key, Key, "", before));

        Assert.False(File.Exists(created));
        Assert.True(File.Exists(Path.Combine(_programs, "Navegadores", "Mozilla Firefox.lnk")));
        Assert.Single(_store.RelocationsFor(Key));
    }

    [Fact]
    public void UnrelatedOrPreexistingShortcutsStay()
    {
        _store.SetRule(Key, "Navegadores");
        var other = Lnk("Notepad Plus.lnk");
        var old = Lnk("Firefox.lnk");

        Assert.Equal(0, _relocator.HandleNewShortcuts(Key, Key, "", new HashSet<string>([old], StringComparer.OrdinalIgnoreCase)));

        Assert.True(File.Exists(other));
        Assert.True(File.Exists(old));
    }

    [Fact]
    public void InvalidRuleMovesNothing()
    {
        _store.SetRule(Key, "..\\Fora");
        var created = Lnk("Firefox.lnk");

        Assert.Equal(0, _relocator.HandleNewShortcuts(Key, Key, "", new HashSet<string>()));
        Assert.True(File.Exists(created));
    }

    [Fact]
    public void ShortcutClaimedByAnotherPackageIsNotTaken()
    {
        _store.SetRule(Key, "Navegadores");
        var created = Lnk("Firefox.lnk");
        _store.AddRelocation("winget\\Other.App", created, Path.Combine(_programs, "X", "Firefox.lnk"));

        Assert.Equal(0, _relocator.HandleNewShortcuts(Key, Key, "", new HashSet<string>()));
        Assert.True(File.Exists(created));
    }

    [Fact]
    public void NameClashGetsASuffixInsteadOfOverwriting()
    {
        _store.SetRule(Key, "Navegadores");
        var existing = Lnk("Navegadores\\Firefox.lnk");
        File.WriteAllText(existing, "keep");
        Lnk("Firefox.lnk");

        Assert.Equal(1, _relocator.HandleNewShortcuts(Key, Key, "", new HashSet<string>()));

        Assert.Equal("keep", File.ReadAllText(existing));
        Assert.True(File.Exists(Path.Combine(_programs, "Navegadores", "Firefox (2).lnk")));
    }

    [Fact]
    public void UninstallRemovesRelocatedShortcutsAndEmptyFolder()
    {
        _store.SetRule(Key, "Navegadores");
        Lnk("Firefox.lnk");
        _relocator.HandleNewShortcuts(Key, Key, "", new HashSet<string>());

        Assert.Equal(1, _relocator.CleanupForPackage(Key));

        Assert.False(Directory.Exists(Path.Combine(_programs, "Navegadores")));
        Assert.Empty(_store.RelocationsFor(Key));
    }

    [Fact]
    public void ApplyNowMovesLooseShortcutsThatLookLikeThePackage()
    {
        _store.SetRule(Key, "Navegadores");
        var loose = Lnk("Mozilla Firefox.lnk");
        Lnk("Outro Programa.lnk");

        var found = _relocator.FindRelocatable(Key, "Mozilla.Firefox");
        Assert.Equal([loose], found);
        Assert.Equal(1, _relocator.ApplyRule(Key, found));
        Assert.True(File.Exists(Path.Combine(_programs, "Navegadores", "Mozilla Firefox.lnk")));
    }

    [Fact]
    public void BuildFileNameKeepsExtensionAndRejectsPathParts()
    {
        Assert.Equal("Novo.lnk", StartMenuRelocator.BuildFileName("C:\\x\\Velho.lnk", "Novo"));
        Assert.Equal("Velho.lnk", StartMenuRelocator.BuildFileName("C:\\x\\Velho.lnk", "  "));
        Assert.Equal("a.lnk", StartMenuRelocator.BuildFileName("C:\\x\\Velho.lnk", "../a"));
    }
}
