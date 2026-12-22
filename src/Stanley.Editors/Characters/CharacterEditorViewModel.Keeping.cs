using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;

namespace Stanley.Editors;

/// <summary>
/// The character editor's side of My Assets (docs/asset-packs.md §10.5): *Keep in My Assets* for
/// what the user drew or imported - a sticker here - and the kept ones in the galleries they're
/// picked in. A character takes a plain copy: how it's worn from then on is that character's.
/// </summary>
public sealed partial class CharacterEditorViewModel
{
    public IRelayCommand KeepStickerInMyAssetsCommand { get; private set; } = null!;

    private void InitializeMyAssets() =>
        KeepStickerInMyAssetsCommand = new RelayCommand(() => KeepStickerInMyAssets(), () => CanKeepSticker);

    // ---------------------------------------------------------------- stickers

    private bool IsOwnSticker => Library?.MyAssets is not null && SelectedSticker is { Sticker.Source: null } asset
        && !Stanley.StickerLibrary.StickerLibrary.ForSlot(asset.Sticker.Slot).Any(l => KeptStickers.SameDesign(l.Asset, asset));

    private StickerAsset? KeptSticker => SelectedSticker is { } asset ? Library?.MyAssets?.Stickers.Quietly().FirstOrDefault(k => KeptStickers.SameDesign(k, asset)) : null;

    /// <summary>Whether the selected sticker's Keep in My Assets is there at all: it's the user's own - every comic has the starter library's anyway, wherever one is moved to.</summary>
    public bool ShowsKeepSticker => IsOwnSticker;

    public bool CanKeepSticker => IsOwnSticker && KeptSticker is null;

    public string KeepStickerText => KeptSticker is null ? "Keep in My Assets" : "Kept in My Assets";

    public string KeepStickerTip => KeptSticker is { } kept
        ? $"Kept as {kept.Sticker.Name} - any character can put it on, from {StickerSlots.Get(kept.Sticker.Slot).Label}"
        : "Keep it in My Assets - then any character, in any comic, can put it on";

    /// <summary>Keeps the selected sticker, in the colours it has in the look shown. The character isn't changed. False, with the reason, if it can't.</summary>
    public bool KeepStickerInMyAssets()
    {
        if (Library?.MyAssets is not { } myAssets || SelectedSticker is not { } asset || !CanKeepSticker)
            return false;
        return KeepQuietly(() =>
        {
            var kept = myAssets.Stickers.Keep(KeptStickers.ToKeep(LookWorking, asset, StickerId.New(), myAssets.Stickers.NextName(asset.Sticker.Name)), out var undo);
            myAssets.Announce($"{kept.Sticker.Name} saved to My Assets", undo);
        });
    }

    private bool KeepQuietly(Action keep)
    {
        try
        {
            keep();
            return true;
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            ShowMessage($"Couldn't keep it in My Assets: {e.Message}");
            return false;
        }
    }

    /// <summary>The kept stickers a slot's gallery offers besides the character's own: not the designs it has already.</summary>
    private IEnumerable<StickerAsset> KeptFor(string slot, CharacterDefinition character)
    {
        var kept = Library?.MyAssets?.Stickers.Quietly().Where(k => k.Sticker.Slot == slot).ToList();
        if (kept is not { Count: > 0 })
            return [];
        var own = character.Wardrobe.Stickers.Values.Where(a => a.Sticker.Slot == slot).ToList();
        return kept.Where(k => !own.Any(a => KeptStickers.SameDesign(a, k)))
            // The character may have changed the copy it took before, and this is another one now.
            .Select(k => character.Wardrobe.Find(k.Id) is null ? k : k with { Sticker = k.Sticker with { Id = StickerId.New() } });
    }

    // ---------------------------------------------------------------- keeping up

    /// <summary>My Assets changed: the galleries and the Keep buttons follow.</summary>
    private void RaiseKeptThingsChanged()
    {
        OnPropertyChanged(nameof(FaceGalleries));
        OnPropertyChanged(nameof(ClothesGalleries));
        OnPropertyChanged(nameof(AccessoryGalleries));
        OnPropertyChanged(nameof(HairTabContent));
        RaiseKeepStickerChanged();
    }

    private void RaiseKeepStickerChanged()
    {
        OnPropertyChanged(nameof(ShowsKeepSticker));
        OnPropertyChanged(nameof(CanKeepSticker));
        OnPropertyChanged(nameof(KeepStickerText));
        OnPropertyChanged(nameof(KeepStickerTip));
        KeepStickerInMyAssetsCommand.NotifyCanExecuteChanged();
    }
}
