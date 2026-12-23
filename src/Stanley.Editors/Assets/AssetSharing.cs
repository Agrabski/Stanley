using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using SkiaSharp;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Sharing;
using Stanley.Rendering;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Making and opening <c>.stpack</c> files (docs/asset-packs.md §10.3): <see cref="AssetShareFile"/>
/// checks everything that can be told from the file, and here everything in it is tried out -
/// its pictures looked at, each thing drawn once - before any of it is shown or kept. Slow for a
/// big file, and nothing in it needs the UI thread.
/// </summary>
public static class AssetSharing
{
    /// <summary>A picture this big takes 400 MB of memory to show.</summary>
    private const long MaxPicturePixels = 100_000_000;
    private const long MaxTotalPixels = 400_000_000;

    /// <summary>The <c>.stpack</c> file among what's being dragged - the first, if there are more - or null.</summary>
    public static string? DroppedFile(IDataTransfer data) =>
        data.Contains(DataFormat.File) ? data.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null && AssetShareFile.HasExtension(p)) : null;

    /// <summary>The <c>.stpack</c> file the system asked to open - macOS says so with an event - or null.</summary>
    public static string? OpenedFile(ActivatedEventArgs activation) =>
        (activation as FileActivatedEventArgs)?.Files.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => p != null && AssetShareFile.HasExtension(p));

    /// <summary>Reads a shared file. A <see cref="ShareFileException"/> if there's anything wrong with it; what file reading throws if it can't be read at all.</summary>
    public static SharedAssets Read(string path) => Open(AssetShareFile.ReadFile(path));

    /// <summary>
    /// Writes <paramref name="assets"/> to <paramref name="path"/> - after opening the result the
    /// way whoever gets it will, so a file that couldn't be opened is never handed out.
    /// </summary>
    public static void Write(string path, SharedAssets assets, string stanley)
    {
        var file = AssetShareFile.Pack(assets, stanley);
        try
        {
            Open(file);
        }
        catch (ShareFileException e)
        {
            throw new ShareFileException(assets.Count == 1 || Culprit(assets, stanley) is not { } culprit
                ? T("This can't be shared: something in it can't be read, or it's too big.")
                : T("{0} can't be shared: something in it can't be read, or it's too big.", culprit), e.Reason, e);
        }
        AssetShareFile.WriteFile(path, file);
    }

    private static string? Culprit(SharedAssets assets, string stanley)
    {
        bool Opens(AssetPreview one)
        {
            try
            {
                Open(AssetShareFile.Pack(AssetPreview.Gather([one]), stanley));
                return true;
            }
            catch (ShareFileException)
            {
                return false;
            }
        }
        return AssetPreview.Of(assets).FirstOrDefault(one => !Opens(one))?.Name;
    }

    private static SharedAssets Open(byte[] file)
    {
        var assets = AssetShareFile.Unpack(file);
        try
        {
            var pixels = 0L;
            foreach (var art in assets.Characters.SelectMany(c => c.Wardrobe.Tiles.Values)
                         .Concat(assets.Characters.SelectMany(c => c.Wardrobe.Stickers.Values).Concat(assets.Stickers).SelectMany(s => s.Files.Values))
                         .Concat(assets.Patterns.Select(p => p.Tile))
                         .Concat(assets.Groups.SelectMany(g => g.ArtFiles.Values)).Concat(assets.Backgrounds.SelectMany(b => b.ArtFiles.Values)))
                CheckArt(art, ref pixels);
            using var bitmap = new SKBitmap(120, 160);
            using var canvas = new SKCanvas(bitmap);
            foreach (var character in assets.Characters)
                TryDrawing(canvas, character);
            foreach (var sticker in assets.Stickers)
                TryDrawing(canvas, sticker);
            foreach (var pattern in assets.Patterns)
                TryDrawing(canvas, pattern);
            foreach (var background in assets.Backgrounds)
                PageRenderer.DrawBackground(canvas, background.Background, new Rect2D(0, 0, 120, 160)); // without its picture, which was looked at already
            foreach (var pose in assets.Poses)
                TryDrawing(canvas, pose);
            foreach (var group in assets.Groups)
                TryDrawing(canvas, group);
        }
        catch (Exception e) when (e is not (ShareFileException or OutOfMemoryException))
        {
            // Whatever it throws, a thing Stanley can't draw isn't let in to throw it again on every page.
            throw ShareFileException.Damaged("can't be drawn: " + e.Message, e);
        }
        return assets;
    }

    private static void CheckArt(ArtFile art, ref long pixels)
    {
        if (art.IsSvg)
        {
            // Safe to read by now (SharedSvg.Problem).
            if (StickerSvg.Parse(art) is not { ViewBox: { Width: > 0 and <= 1_000_000, Height: > 0 and <= 1_000_000 } box } || Math.Abs(box.Left) > 1_000_000 || Math.Abs(box.Top) > 1_000_000)
                throw ShareFileException.Damaged("drawing that can't be read");
            return;
        }
        // Only its header: a few bytes can claim to be a picture that fills the memory.
        using var data = SKData.CreateCopy(art.Bytes ?? []);
        using var codec = SKCodec.Create(data) ?? throw ShareFileException.Damaged("picture that can't be read");
        var size = (long)codec.Info.Width * codec.Info.Height;
        pixels += size;
        if (size is <= 0 or > MaxPicturePixels || pixels > MaxTotalPixels)
            throw ShareFileException.Damaged("picture too big");
    }

    private static void TryDrawing(SKCanvas canvas, CharacterDefinition character)
    {
        foreach (var angle in new[] { ViewAngle.Front, ViewAngle.Profile })
        {
            foreach (var look in character.Revisions.Keys.Select(id => (ProjectModel.Ids.CharacterRevisionId?)id).Prepend(null))
            {
                var extent = CharacterRenderers.Default.Extent(character, angle, revision: look);
                CheckBox(extent);
                CharacterRenderers.Default.Draw(canvas, character, new CharacterPlacement(new Point2D(60, 150), 140 / Math.Max(extent.Height, 0.1), Mirrored: false), 1, angle, revision: look);
            }
        }
    }

    /// <summary>Worn each way it can be: another character may put on any of them.</summary>
    private static void TryDrawing(SKCanvas canvas, StickerAsset sticker)
    {
        var worn = new AssetPreview(Sticker: sticker).Figure!;
        foreach (var variant in sticker.Sticker.Variants.Distinct())
            TryDrawing(canvas, worn with { StickerVariants = new() { [sticker.Id] = variant } });
    }

    private static void TryDrawing(SKCanvas canvas, Pose kept)
    {
        var preview = new AssetPreview(Pose: kept);
        var (character, pose) = (preview.Figure!, preview.FigurePose!);
        var extent = CharacterRenderers.Default.Extent(character, pose.ViewAngle, pose);
        CheckBox(extent);
        CharacterRenderers.Default.Draw(canvas, character, new CharacterPlacement(new Point2D(60, 150), 140 / Math.Max(extent.Height, 0.1), Mirrored: false), 1, pose.ViewAngle, pose);
    }

    private static void TryDrawing(SKCanvas canvas, PatternAsset pattern)
    {
        using var outline = new SKPathBuilder();
        outline.AddRect(new SKRect(0, 0, 120, 160));
        using var path = outline.Detach();
        FabricShaders.Fill(canvas, path, SKColors.Gray, KeptPatterns.AsFabric(pattern), SKMatrix.Identity, 400, name => name == pattern.TileFileName ? pattern.Tile : null);
    }

    private static void TryDrawing(SKCanvas canvas, ObjectGroup group)
    {
        var box = PanelElements.Bounds(ObjectGroupLibrary.ToElement(group));
        CheckBox(box);
        canvas.Save();
        canvas.Scale((float)(120 / Math.Max(Math.Max(box.Width, box.Height), 1)));
        canvas.Translate((float)-box.X, (float)-box.Y);
        foreach (var child in group.Children)
            ElementRenderer.Draw(canvas, child); // without its pictures, which were looked at already
        canvas.Restore();
    }

    private static void CheckBox(Rect2D box)
    {
        if (!double.IsFinite(box.X) || !double.IsFinite(box.Y) || !double.IsFinite(box.Width) || !double.IsFinite(box.Height))
            throw ShareFileException.Damaged("something without a size");
    }
}
