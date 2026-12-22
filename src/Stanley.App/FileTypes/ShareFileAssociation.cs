using Stanley.ProjectModel.Sharing;

namespace Stanley.App.FileTypes;

/// <summary>
/// Double-clicking a <c>.stpack</c> on Windows opens Stanley (docs/asset-packs.md §10.4).
/// Written for this user only. Stanley always lists itself among the programs that can open the
/// file, but is only the one that does if no other program has claimed the extension; and it
/// takes back only what it wrote.
/// </summary>
/// <param name="user">The user's own classes (<c>HKCU</c>), which are written.</param>
/// <param name="machine">Everyone's (<c>HKLM</c>), only looked at: the user's hide them, so a claim there has to be respected here.</param>
/// <param name="executable">The Stanley to open files with.</param>
internal sealed class ShareFileAssociation(IClassKeys user, IClassKeys machine, string executable)
{
    /// <summary>Stanley's name for the file type. Long, because "Stanley" alone could be anyone's.</summary>
    public const string TypeId = "Stanley.ComicEditor.AssetPack";

    public const string ExtensionKey = "." + AssetShareFile.Extension;
    public const string OpenWithKey = ExtensionKey + @"\OpenWithProgids";
    public const string CommandKey = TypeId + @"\shell\open\command";

    /// <summary>Quoted, both: either path may have spaces, and unquoted they'd be several arguments (or another program).</summary>
    private string Command => $"\"{executable}\" \"%1\"";

    /// <summary>After an install or an update; doing it again changes nothing.</summary>
    public void Register()
    {
        user.Set(TypeId, "", "Stanley assets");
        user.Set(TypeId + @"\DefaultIcon", "", $"\"{executable}\",0");
        user.Set(CommandKey, "", Command);
        user.Set(OpenWithKey, TypeId, "");
        if (!IsClaimedByAnother(user) && !IsClaimedByAnother(machine))
            user.Set(ExtensionKey, "", TypeId);
    }

    /// <summary>Before an uninstall.</summary>
    public void Unregister()
    {
        // A second Stanley, installed elsewhere since, still needs it all.
        if (user.Get(CommandKey) is { } command && !string.Equals(command, Command, StringComparison.OrdinalIgnoreCase))
            return;

        if (user.Get(ExtensionKey) == TypeId)
            user.DeleteValue(ExtensionKey, "");
        if (user.ValueNames(OpenWithKey).Contains(TypeId))
        {
            user.DeleteValue(OpenWithKey, TypeId);
            foreach (var key in new[] { OpenWithKey, ExtensionKey })
            {
                if (user.IsEmpty(key))
                    user.DeleteTree(key);
            }
        }
        user.DeleteTree(TypeId);
    }

    private static bool IsClaimedByAnother(IClassKeys keys) =>
        keys.Get(ExtensionKey) is { Length: > 0 } type && type != TypeId
        || keys.ValueNames(OpenWithKey).Any(name => name is not ("" or TypeId));
}
