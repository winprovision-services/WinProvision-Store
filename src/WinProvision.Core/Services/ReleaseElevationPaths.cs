using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;

namespace WinProvision.Core.Services;

internal static class ReleaseElevationPaths
{
    private const FileSystemRights ModifyPath = FileSystemRights.Delete
        | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
    private const FileSystemRights WriteContent = FileSystemRights.Write | ModifyPath
        | (FileSystemRights)0x50000000; // GENERIC_ALL and GENERIC_WRITE.

    public static IEnumerable<string> InstallationRoots() =>
        new[] { ApplicationElevationProfile.ResolveRoot("ProgramFiles"), ApplicationElevationProfile.ResolveRoot("ProgramFilesX86") }
            .OfType<string>();

    public static bool IsProtected(string executable, bool installationOnly = false,
        SystemManagedExecutable? systemManaged = null, Func<FileSystemInfo, FileSystemSecurity>? readAcl = null)
    {
        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            var getAcl = readAcl ?? ReadAcl;
            string? opaqueRoot = systemManaged is null ? null : GetManagedRoot(executable, systemManaged);
            IEnumerable<string> roots = InstallationRoots();
            if (!installationOnly)
                roots = roots.Concat(new[] { ApplicationElevationProfile.ResolveRoot("System"),
                    ApplicationElevationProfile.ResolveRoot("CommonApplicationData") }.OfType<string>());

            string? anchor = roots.Where(root => Contains(root, executable)).MaxBy(root => root.Length);
            if (anchor is null) return false;

            var file = new FileInfo(executable);
            if (!HasTrustedWriters(getAcl(file), WriteContent))
                return false;

            for (DirectoryInfo? directory = file.Directory; directory is not null; directory = directory.Parent)
            {
                bool isAnchor = string.Equals(directory.FullName, Path.TrimEndingDirectorySeparator(anchor),
                    StringComparison.OrdinalIgnoreCase);
                // ProgramData itself may allow creating unrelated folders. Its children are checked separately.
                FileSystemRights rights = isAnchor && string.Equals(anchor, ApplicationElevationProfile.ResolveRoot("CommonApplicationData"),
                    StringComparison.OrdinalIgnoreCase) ? ModifyPath : WriteContent;
                try
                {
                    if (!HasTrustedWriters(getAcl(directory), rights)) return false;
                }
                catch (UnauthorizedAccessException) when (string.Equals(directory.FullName, opaqueRoot, StringComparison.OrdinalIgnoreCase))
                {
                    // The OS-managed container may hide its DACL from a standard token.
                    // The executable, package directory and Program Files still require readable, trusted ACLs.
                }
                if (isAnchor) return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                           or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }

        return false;
    }

    private static string? GetManagedRoot(string executable, SystemManagedExecutable managed)
    {
        if (!string.Equals(Path.GetFileName(executable), managed.FileName, StringComparison.OrdinalIgnoreCase))
            return null;
        DirectoryInfo? package = new FileInfo(executable).Directory;
        string? root = ApplicationElevationProfile.ResolveRoot(managed.Root);
        if (root is null || package?.Parent is null
            || !string.Equals(package.Parent.FullName, root, StringComparison.OrdinalIgnoreCase)
            || !package.Name.StartsWith(managed.PackagePrefix, StringComparison.OrdinalIgnoreCase)
            || !package.Name.EndsWith(managed.PublisherSuffix, StringComparison.OrdinalIgnoreCase))
            return null;
        return root;
    }

    [SupportedOSPlatform("windows")]
    private static FileSystemSecurity ReadAcl(FileSystemInfo path) => path is DirectoryInfo directory
        ? directory.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner)
        : ((FileInfo)path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);

    private static bool Contains(string directory, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    [SupportedOSPlatform("windows")]
    internal static bool HasTrustedWriters(FileSystemSecurity security, FileSystemRights relevantRights)
    {
        if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !IsTrusted(owner))
            return false;

        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);
        if (descriptor.DiscretionaryAcl is null) return false;

        foreach (GenericAce entry in descriptor.DiscretionaryAcl)
        {
            if ((entry.AceFlags & AceFlags.InheritOnly) != 0) continue;
            if (entry is not QualifiedAce ace) return false;
            if (ace.AceQualifier == AceQualifier.AccessAllowed
                && ((FileSystemRights)ace.AccessMask & relevantRights) != 0 && !IsTrusted(ace.SecurityIdentifier))
                return false;
        }
        return true;
    }

    [SupportedOSPlatform("windows")]
    private static bool IsTrusted(SecurityIdentifier sid) =>
        sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
        || sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"; // TrustedInstaller.
}
