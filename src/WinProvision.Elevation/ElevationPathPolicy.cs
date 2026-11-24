using System.Diagnostics.CodeAnalysis;

namespace WinProvision.Elevation;

/// <summary>Evaluates executable paths against the injected category profile.</summary>
public sealed class ElevationPathPolicy : IElevationPolicy
{
    private readonly Action<string> _log;
    private readonly ElevationPolicyMode _mode;
    private readonly IExecutablePathResolver _pathResolver;
    private readonly Func<ElevationCategory, ElevationPathRule?> _rules;
    private readonly Func<ElevatedCommand, string?>? _validate;

    public ElevationPathPolicy(Action<string> log, ElevationPolicyMode mode,
        Func<ElevationCategory, ElevationPathRule?> rules, Func<ElevatedCommand, string?>? validate = null)
        : this(log, mode, new ExecutablePathResolver(), rules, validate)
    {
    }

    internal ElevationPathPolicy(Action<string> log, ElevationPolicyMode mode,
        IExecutablePathResolver pathResolver, Func<ElevationCategory, IEnumerable<string>> approvedRoots)
        : this(log, mode, pathResolver, category => new ElevationPathRule(
            approvedRoots(category).ToArray(), true, "within-approved-root", "outside-approved-roots"))
    {
    }

    internal ElevationPathPolicy(Action<string> log, ElevationPolicyMode mode,
        IExecutablePathResolver pathResolver, Func<ElevationCategory, ElevationPathRule?> rules,
        Func<ElevatedCommand, string?>? validate = null)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _mode = mode;
        _pathResolver = pathResolver;
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _validate = validate;
    }

    public async ValueTask<ElevationPolicyResult> EvaluateAsync(ElevatedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        bool resolved = _pathResolver.TryResolve(command.ExecutablePath, out string? executable, out string resolutionReason);
        ElevationPathRule? rule = _rules(command.Category);
        bool approved = false;
        string reason = resolved ? rule?.NoMatchReason ?? "no-category-rule" : resolutionReason;
        if (resolved && rule is not null)
        {
            foreach (string root in rule.Roots)
            {
                if (!_pathResolver.TryResolveDirectory(root, out string? canonicalRoot)) continue;
                if (!IsWithinDirectory(executable!, canonicalRoot!)) continue;
                approved = rule.AllowOnMatch;
                reason = rule.MatchReason;
                break;
            }
        }

        if (approved)
        {
            string? rejection = _validate?.Invoke(command.WithExecutablePath(executable!));
            if (rejection is null && command.ExpectedSha256 is { } hash)
            {
                try
                {
                    if (!await ElevationIntegrityVerifier.VerifyAsync(executable!, hash, cancellationToken).ConfigureAwait(false))
                        rejection = "sha256-mismatch";
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    rejection = "sha256-unreadable";
                }
            }

            if (rejection is not null)
            {
                approved = false;
                reason = rejection;
            }
        }

        // Do not include command arguments: they can contain credentials, paths or user data.
        string decision = approved ? "allowed" : _mode == ElevationPolicyMode.LogOnly ? "would-reject" : "rejected";
        string integrity = command.ExpectedSha256 is null ? "sha256-not-provided" : "sha256-provided";
        try { _log($"ElevationPolicy category={command.Category} decision={decision} mode={_mode} reason={reason} integrity={integrity} executable=\"{executable ?? command.ExecutablePath}\""); }
        catch { /* Log-only evaluation must not prevent a command from being dispatched. */ }

        bool allowed = _mode == ElevationPolicyMode.LogOnly || approved;
        return new ElevationPolicyResult(allowed, reason)
        {
            CanonicalExecutable = approved && _mode == ElevationPolicyMode.Enforce ? executable : null
        };
    }

    public static bool IsExecutableUnderRoots(string executablePath, IEnumerable<string> roots)
    {
        var resolver = new ExecutablePathResolver();
        return resolver.TryResolve(executablePath, out string? executable, out _)
            && roots.Any(root => resolver.TryResolveDirectory(root, out string? canonicalRoot)
                && IsWithinDirectory(executable, canonicalRoot));
    }

    public static bool IsSameExecutable(string canonicalPath, string expectedPath) =>
        new ExecutablePathResolver().TryResolve(expectedPath, out string? resolved, out _)
            && string.Equals(canonicalPath, resolved, StringComparison.OrdinalIgnoreCase);

    internal static bool IsWithinDirectory(string path, string directory)
    {
        string canonicalPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string canonicalDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (string.Equals(canonicalPath, canonicalDirectory, StringComparison.OrdinalIgnoreCase)) return true;
        string prefix = Path.EndsInDirectorySeparator(canonicalDirectory)
            ? canonicalDirectory : canonicalDirectory + Path.DirectorySeparatorChar;
        return canonicalPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}

internal interface IExecutablePathResolver
{
    bool TryResolve(string executablePath, [NotNullWhen(true)] out string? resolvedPath, out string reason);
    bool TryResolveDirectory(string directoryPath, [NotNullWhen(true)] out string? resolvedPath);
}

internal sealed class ExecutablePathResolver : IExecutablePathResolver
{
    public bool TryResolve(string executablePath, [NotNullWhen(true)] out string? resolvedPath, out string reason)
    {
        resolvedPath = null;
        if (string.IsNullOrWhiteSpace(executablePath)) { reason = "empty-path"; return false; }

        try
        {
            string? candidate = ResolveExecutableCandidate(executablePath);
            if (candidate is null) { reason = "executable-not-found"; return false; }
            if (!TryResolveExistingPath(candidate, out resolvedPath)) { reason = "path-resolution-failed"; return false; }
            reason = "resolved";
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                                           or ArgumentException or NotSupportedException)
        {
            reason = "path-resolution-failed";
            return false;
        }
    }

    public bool TryResolveDirectory(string directoryPath, [NotNullWhen(true)] out string? resolvedPath)
    {
        resolvedPath = null;
        try
        {
            return Directory.Exists(directoryPath) && TryResolveExistingPath(directoryPath, out resolvedPath, requireFile: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                                           or ArgumentException or NotSupportedException)
        { return false; }
    }

    private static string? ResolveExecutableCandidate(string executablePath)
    {
        if (Path.IsPathFullyQualified(executablePath) || executablePath.Contains(Path.DirectorySeparatorChar)
            || executablePath.Contains(Path.AltDirectorySeparatorChar))
        {
            string fullPath = Path.GetFullPath(executablePath);
            return File.Exists(fullPath) ? fullPath : null;
        }

        string[] extensions = Path.HasExtension(executablePath)
            ? [string.Empty]
            : (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<string> searchDirectories = new[]
        {
            AppContext.BaseDirectory,
            Environment.CurrentDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        }.Concat((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        foreach (string directory in searchDirectories.Where(Directory.Exists))
        foreach (string extension in extensions)
        {
            string candidate = Path.GetFullPath(Path.Combine(directory, executablePath + extension));
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static bool TryResolveExistingPath(string path, [NotNullWhen(true)] out string? resolvedPath,
        bool requireFile = true)
    {
        resolvedPath = null;
        string fullPath = Path.GetFullPath(path);
        if (requireFile ? !File.Exists(fullPath) : !Directory.Exists(fullPath)) return false;

        string? root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root)) return false;
        string current = root;
        string relative = Path.GetRelativePath(root, fullPath);
        foreach (string segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) == 0) continue;

            FileSystemInfo item = (attributes & FileAttributes.Directory) != 0
                ? new DirectoryInfo(current)
                : new FileInfo(current);
            FileSystemInfo? target = item.ResolveLinkTarget(returnFinalTarget: true);
            if (target is null) return false;
            current = Path.GetFullPath(target.FullName);
        }

        resolvedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(current));
        return true;
    }
}
