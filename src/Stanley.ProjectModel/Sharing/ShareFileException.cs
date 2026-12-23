using static Stanley.Localization.Loc;

namespace Stanley.ProjectModel.Sharing;

/// <summary>
/// A shared file that won't be opened (or can't be made). <see cref="Exception.Message"/> is
/// for the user: the same plain words whatever is wrong with the file, as nobody can do anything
/// with "duplicate entry". <see cref="Reason"/> says which rule it broke, for the log.
/// </summary>
public sealed class ShareFileException(string message, string reason, Exception? inner = null) : Exception(message, inner)
{
    public static string DamagedMessage => T("This isn't a file of Stanley assets, or it's damaged. Nothing was added.");
    public static string NewerMessage => T("This file was made with a newer version of Stanley. Update Stanley to open it.");

    public string Reason { get; } = reason;

    public static ShareFileException Damaged(string reason, Exception? inner = null) => new(DamagedMessage, reason, inner);

    public static ShareFileException Newer(string reason) => new(NewerMessage, reason);
}
