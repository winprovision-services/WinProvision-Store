namespace WinProvision.Copy.Composition;

public sealed record EmptyStateDescription(string Title, string? Subtitle);

public sealed class Describe(ICopyProvider copy)
{
    public EmptyStateDescription EmptyState(string area)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(area);
        string prefix = $"empty.{area}.";
        string title = copy.Get(new(prefix + "title"));
        string? subtitle;
        try { subtitle = copy.Get(new(prefix + "subtitle")); }
        catch (KeyNotFoundException) { subtitle = null; }
        return new(title, subtitle);
    }
}
