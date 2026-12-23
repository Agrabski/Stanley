using System.Text.Json;
using static Stanley.Localization.Loc;

namespace Stanley.ProjectModel;

/// <summary>
/// The version of the project format - everything a comic's folder holds - this build of
/// Stanley reads and writes (docs/project-format.md). A comic says which one it needs in its
/// <c>stanley.json</c> (<see cref="SeriesManifest.FormatVersion"/>; left out for
/// <see cref="First"/>, so the comics from before there was a version are version 1 as they are).
/// A build that meets a later one than its own can look but never write: it would leave out
/// whatever it doesn't know when it saves.
/// </summary>
public static class ProjectFormat
{
    /// <summary>What a comic with no version in its manifest is.</summary>
    public const int First = 1;

    /// <summary>
    /// Every version so far and what it brought, the newest last. Add a line - which makes it
    /// <see cref="Current"/> - with any change to what's saved that an older Stanley would lose
    /// or misread on saving the comic again: a new property, a new value of an enum, a new kind
    /// of element, a new file or folder a save prunes.
    /// </summary>
    public static readonly IReadOnlyList<(int Version, string What)> Changes =
    [
        (1, "The format as it was when versions began; a comic that names none."),
        (2, "Bubble styles radio, caption, burst and wobbly with their tails, a bubble's fill and join, stressed words (emphasis), bent lettering, panel shapes (rounded, ellipse, diamond, hexagon, burst, slanted, custom) and the fonts/ folder."),
    ];

    /// <summary>The version this build writes, and the latest it can save over.</summary>
    public static int Current { get; } = Changes[^1].Version;

    /// <summary>What goes in a manifest this build writes: nothing while that says nothing new.</summary>
    public static int? Stamp => Current > First ? Current : null;

    /// <summary>Said wherever a comic can't be changed for being from a later version.</summary>
    public static string NewerMessage => T("This comic was made with a newer Stanley. Update Stanley to edit it.");

    /// <summary>Said when it can't even be read.</summary>
    public static string UnreadableNewerMessage => T("This comic was made with a newer Stanley, and this one can't read it. Update Stanley to open it.");

    public static bool IsNewer(int version) => version > Current;

    /// <summary>The version a manifest holds.</summary>
    public static int Of(SeriesManifest manifest) => manifest.FormatVersion ?? First;

    /// <summary>
    /// The version in a <c>stanley.json</c>, read without reading the rest of it - which a later
    /// version may have changed past what this one can read. Throws <see cref="JsonException"/>
    /// for a file that isn't a manifest or a version that isn't a number from 1 up.
    /// </summary>
    public static int ReadVersion(string manifestPath)
    {
        using var stream = File.OpenRead(manifestPath);
        using var document = JsonDocument.Parse(stream);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException($"'{manifestPath}' isn't a Stanley manifest.");
        if (!document.RootElement.TryGetProperty(VersionProperty, out var value) || value.ValueKind == JsonValueKind.Null)
            return First;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var version) || version < First)
            throw new JsonException($"'{manifestPath}' has a format version that isn't a number from {First} up.");
        return version;
    }

    internal const string VersionProperty = "formatVersion";
}

/// <summary>
/// A comic from a later version of the project format than this build knows
/// (<see cref="ProjectFormat"/>) was about to be written to, or couldn't be read. An
/// <see cref="IOException"/>, so it's shown wherever a file that can't be used is.
/// </summary>
public sealed class NewerProjectFormatException : IOException
{
    public NewerProjectFormatException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
