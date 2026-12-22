using Avalonia.Controls;
using Avalonia.Threading;
using Stanley.ProjectModel.Characters;
using Stanley.Rendering;

namespace Stanley.Editors;

/// <summary>For what draws small previews of files nobody has read yet - My Assets, a gallery - without holding up the window for one that takes long (docs/sticker-system.md §6.5).</summary>
internal static class ArtReading
{
    /// <summary>How long a preview waits for its files: nearly all are read by then, and never show up late.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(200);

    private static int _late;

    /// <summary>
    /// Whether <paramref name="preview"/> can draw these files now, from its Render. If not, it's drawn again once
    /// they're read. Only one preview at a time is waited for, so a page full of slow ones isn't slow itself.
    /// </summary>
    public static bool Ready(Control preview, IEnumerable<ArtFile> pictures, IEnumerable<ArtFile>? stickers = null)
    {
        var reading = PictureRenderer.ReadAhead(pictures, stickers);
        if (reading.IsCompleted || _late == 0 && reading.Wait(Patience))
            return true;
        _late++;
        reading.ContinueWith(_ => Dispatcher.UIThread.Post(() =>
        {
            _late--;
            preview.InvalidateVisual();
        }), TaskScheduler.Default);
        return false;
    }

    /// <summary>Everything a character's look may draw from.</summary>
    public static IEnumerable<ArtFile> FilesOf(CharacterDefinition character) =>
        character.Wardrobe.Stickers.Values.SelectMany(s => s.Files.Values).Concat(character.Wardrobe.Tiles.Values);
}
