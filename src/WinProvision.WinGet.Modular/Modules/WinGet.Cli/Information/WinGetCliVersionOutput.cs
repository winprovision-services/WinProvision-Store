using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Cli;

// RootCommand::ExecuteInternal writes the v prefix. Runtime::GetClientVersion
// appends the build channel suffix when present.
// https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerCLICore/Commands/RootCommand.cpp
// https://github.com/microsoft/winget-cli/blob/v1.29.380/src/AppInstallerSharedLib/Runtime.cpp
internal static class WinGetCliVersionOutput
{
    // RootCommand::ExecuteInternal calls Command::OutputIntroHeader first.
    // The header ends with the invariant client version; the product label is localized.
    public static PackageEngineInformation? ReadInfo(string output)
    {
        ReadOnlySpan<char> header = output.AsSpan().TrimStart();
        int end = header.IndexOfAny('\r', '\n');
        if (end >= 0) header = header[..end].TrimEnd();
        int boundary = header.LastIndexOf(' ');
        return Read(header[(boundary + 1)..].ToString());
    }

    public static PackageEngineInformation? Read(string output)
    {
        ReadOnlySpan<char> text = output.AsSpan().Trim();
        if (text.IsEmpty || text[0] != 'v')
            return null;

        text = text[1..];
        int separator = text.IndexOf('-');
        ReadOnlySpan<char> versionText = separator < 0 ? text : text[..separator];
        if (!Version.TryParse(versionText, out Version? version))
            return null;

        return new(version, separator < 0 ? null : text[(separator + 1)..].ToString());
    }
}
