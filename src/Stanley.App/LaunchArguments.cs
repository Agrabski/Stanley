using Stanley.ProjectModel.Sharing;

namespace Stanley.App;

/// <summary>What the command line asks for: the window, or the CLI.</summary>
internal static class LaunchArguments
{
    /// <summary>
    /// The shared file to open in the window (docs/asset-packs.md §10.4): what the system passes
    /// when a <c>.stpack</c> is double-clicked, so exactly one argument, naming a file that's
    /// there. Null for anything else, which is the CLI's.
    /// </summary>
    public static string? SharedFile(string[] args) =>
        args is [var path] && AssetShareFile.HasExtension(path) && File.Exists(path) ? Path.GetFullPath(path) : null;
}
