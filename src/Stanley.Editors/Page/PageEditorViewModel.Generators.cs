using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Scenery Stanley draws by itself (docs/generators.md): picking one from the gallery, and changing
/// the settings of one on the page, which draws it again in place.
/// </summary>
public sealed partial class PageEditorViewModel
{
    private IReadOnlyList<GeneratorChoice>? _plantChoices;
    private IReadOnlyList<GeneratorChoice>? _buildingChoices;
    private GeneratorRecipe? _shownRecipe;
    private bool _movingSliders;

    private void InitializeGeneratorCommands()
    {
        InsertGeneratedCommand = new RelayCommand<GeneratorChoice>(choice => { if (choice != null) InsertGenerated(choice); }, _ => Working.PanelOrder.Count > 0);
        SetGeneratorKindCommand = new RelayCommand<GeneratorChoice>(choice => { if (choice != null) SetRecipe(choice.Recipe, fitPanel: true); });
        SetBuildingPartCommand = new RelayCommand<GeneratorChoice>(choice => { if (choice != null) SetRecipe(choice.Recipe); });
        SetGeneratorColorCommand = new RelayCommand<PaletteColor>(c => { if (c != null && SelectedRecipe is { } recipe) SetRecipe(recipe with { Color = c.Color }); });
        SetGeneratorAccentCommand = new RelayCommand<PaletteColor>(c => { if (c != null && SelectedRecipe is { } recipe) SetRecipe(recipe with { Accent = c.Color }); });
        ShuffleGeneratedCommand = new RelayCommand(() => { if (SelectedRecipe is { } recipe) SetRecipe(Generators.Shuffle(recipe)); }, () => IsGeneratedContext);
    }

    /// <summary>Insert › Scenery: draws a gallery tile's plant or building into the selected (or first) panel.</summary>
    public IRelayCommand<GeneratorChoice> InsertGeneratedCommand { get; private set; } = null!;

    /// <summary>Makes the selected one another kind of the same thing - a pine instead of a palm.</summary>
    public IRelayCommand<GeneratorChoice> SetGeneratorKindCommand { get; private set; } = null!;

    /// <summary>Gives the selected building the roof, walls or windows of a tile that shows it with them.</summary>
    public IRelayCommand<GeneratorChoice> SetBuildingPartCommand { get; private set; } = null!;

    /// <summary>Its main colour; "Automatic" (no colour) leaves it to the shuffle.</summary>
    public IRelayCommand<PaletteColor> SetGeneratorColorCommand { get; private set; } = null!;

    /// <summary>Its second colour, likewise.</summary>
    public IRelayCommand<PaletteColor> SetGeneratorAccentCommand { get; private set; } = null!;

    /// <summary>Another one like it: same settings, same place, drawn differently.</summary>
    public IRelayCommand ShuffleGeneratedCommand { get; private set; } = null!;

    /// <summary>The gallery's plants. What a tile shows is what a click puts on the page; the tile then moves on, so a few clicks make a wood of different trees.</summary>
    public IReadOnlyList<GeneratorChoice> PlantChoices => _plantChoices ??= Enum.GetValues<PlantKind>()
        .Select(kind => new GeneratorChoice(new PlantRecipe(kind, Random.Shared.Next(1, 100_000)))).ToList();

    /// <summary>The gallery's buildings, likewise: each click's is another height, roof and make of wall.</summary>
    public IReadOnlyList<GeneratorChoice> BuildingChoices => _buildingChoices ??= Enum.GetValues<BuildingKind>()
        .Select(kind => new GeneratorChoice(Generators.Building(kind, Random.Shared.Next(1, 100_000)))).ToList();

    /// <summary>What the selected group was generated from; null for anything else.</summary>
    public GeneratorRecipe? SelectedRecipe => (SelectedElement as GroupElement)?.Recipe;

    /// <summary>A generated plant or building is selected: the inspector shows its settings.</summary>
    public bool IsGeneratedContext => SelectedRecipe is not null;

    public bool IsPlantContext => SelectedRecipe is PlantRecipe;

    public bool IsBuildingContext => SelectedRecipe is BuildingRecipe;

    public string GeneratorName => SelectedRecipe is { } recipe ? T(GeneratorNames.Of(recipe)) : "";

    /// <summary>The selected one as every other kind it could be.</summary>
    public IReadOnlyList<GeneratorChoice> GeneratorKindChoices => SelectedRecipe switch
    {
        PlantRecipe plant => Enum.GetValues<PlantKind>().Select(kind => AsKind(plant, plant with { Kind = kind })).ToList(),
        BuildingRecipe building => Enum.GetValues<BuildingKind>().Select(kind => AsKind(building, OfKind(building, kind))).ToList(),
        _ => []
    };

    public string GeneratorColorLabel => SelectedRecipe is { } recipe ? T(GeneratorNames.Color(recipe)) : "";
    public string GeneratorAccentLabel => SelectedRecipe is { } recipe ? T(GeneratorNames.Accent(recipe) ?? "") : "";
    public bool HasGeneratorAccent => GeneratorAccentLabel.Length > 0;
    public ColorValue? GeneratorColor => SelectedRecipe?.Color;
    public ColorValue? GeneratorAccent => SelectedRecipe?.Accent;

    /// <summary>The colours it's drawn in now, "Automatic" ones too - what its colour buttons show until one is picked.</summary>
    public string GeneratorColorHex => SelectedRecipe is { } recipe ? Generators.ColorsOf(recipe).Main.Hex : "#000000";
    public string GeneratorAccentHex => SelectedRecipe is { } recipe ? Generators.ColorsOf(recipe).Accent.Hex : "#000000";

    /// <summary>A plant from sparse to lush, in percent - a drag gesture, so dragging the slider is one undo step.</summary>
    public double PlantFullness
    {
        get => (SelectedRecipe as PlantRecipe)?.Fullness * 100 ?? 50;
        set
        {
            if (SelectedRecipe is PlantRecipe plant)
                SetRecipe(plant with { Fullness = Math.Round(Math.Clamp(value, 0, 100)) / 100 });
        }
    }

    /// <summary>How many storeys the selected building has - whole ones, and a drag of the slider is one undo step.</summary>
    public double BuildingFloors
    {
        get => (SelectedRecipe as BuildingRecipe)?.Floors ?? 1;
        set => SetBuilding(building => building with { Floors = (int)Math.Round(value) });
    }

    /// <summary>How many windows wide the selected building is.</summary>
    public double BuildingBays
    {
        get => (SelectedRecipe as BuildingRecipe)?.Bays ?? 1;
        set => SetBuilding(building => building with { Bays = (int)Math.Round(value) });
    }

    /// <summary>The sliders' ends, for the selected kind of building; as far apart as any kind's while the sliders move over to another building (<see cref="ShowBuildingSize"/>).</summary>
    public double MinBuildingFloors => FloorsRange.Low;
    public double MaxBuildingFloors => FloorsRange.High;
    public double MinBuildingBays => BaysRange.Low;
    public double MaxBuildingBays => BaysRange.High;

    private (int Low, int High) FloorsRange => SelectedRecipe is BuildingRecipe building && !_movingSliders ? Generators.FloorsOf(building.Kind) : (1, 40);
    private (int Low, int High) BaysRange => SelectedRecipe is BuildingRecipe building && !_movingSliders ? Generators.BaysOf(building.Kind) : (1, 8);

    /// <summary>The selected building under each roof it could have.</summary>
    public IReadOnlyList<GeneratorChoice> BuildingRoofChoices => SelectedRecipe is BuildingRecipe building
        ? Generators.RoofsOf(building.Kind).Select(roof => new GeneratorChoice(building with { Roof = roof }, T(GeneratorNames.Of(roof)))).ToList()
        : [];

    /// <summary>The selected building with each make of wall.</summary>
    public IReadOnlyList<GeneratorChoice> BuildingWallChoices => SelectedRecipe is BuildingRecipe building
        ? Enum.GetValues<BuildingWalls>().Select(walls => new GeneratorChoice(building with { Walls = walls }, NameOf(walls))).ToList()
        : [];

    private static string NameOf(BuildingWalls walls) => walls switch
    {
        BuildingWalls.Plain => Tc("walls", "Plain"),
        BuildingWalls.Brick => T("Brick"),
        BuildingWalls.Stone => T("Stone"),
        BuildingWalls.Timber => T("Timber"),
        _ => walls.ToString()
    };

    private static string NameOf(BuildingWindows windows) => windows switch
    {
        BuildingWindows.Paned => T("Paned"),
        BuildingWindows.Arched => T("Arched"),
        BuildingWindows.Shuttered => T("Shuttered"),
        BuildingWindows.Wide => T("Wide"),
        _ => windows.ToString()
    };

    /// <summary>The selected building with each kind of window.</summary>
    public IReadOnlyList<GeneratorChoice> BuildingWindowChoices => SelectedRecipe is BuildingRecipe building
        ? Enum.GetValues<BuildingWindows>().Select(windows => new GeneratorChoice(building with { Windows = windows }, NameOf(windows))).ToList()
        : [];

    /// <summary>A building with walls and windows to choose - a skyscraper is all glass.</summary>
    public bool HasBuildingWalls => SelectedRecipe is BuildingRecipe { Kind: not BuildingKind.Skyscraper };

    /// <summary>
    /// Draws <paramref name="choice"/> into the selected (or first) panel, behind the characters,
    /// beside any scenery already there, and selects it; one undo step. Returns its index in the
    /// panel, or -1 if there's no panel to put it in.
    /// </summary>
    public int InsertGenerated(GeneratorChoice choice)
    {
        var target = _selectedPanelId is { } selected && Working.Panels.ContainsKey(selected) ? selected
            : Working.PanelOrder.Count > 0 ? Working.PanelOrder[0]
            : (PanelId?)null;
        if (target is not { } panelId)
            return -1;

        var panel = Working.Panels[panelId];
        var taken = panel.Elements.Where(e => e is GroupElement { Recipe: not null }).Select(PanelElements.VisualBounds).ToList();
        var drawn = Generators.Place(choice.Recipe, Bounds(panel), taken);
        Apply(EditPanel(Working, panelId, p => EditResult<Panel>.Success(p with { Elements = [.. p.Elements, drawn] })));
        var index = IndexOfElement(panelId, drawn.Id);
        if (index < 0)
            return -1;
        SelectElement(panelId, index);

        GeneratorChoice Next(GeneratorChoice c) => !ReferenceEquals(c, choice) ? c : new GeneratorChoice(c.Recipe is BuildingRecipe building
            ? Generators.Building(building.Kind, building.Seed + 1)
            : Generators.Shuffle(c.Recipe));
        _plantChoices = _plantChoices?.Select(Next).ToList();
        _buildingChoices = _buildingChoices?.Select(Next).ToList();
        OnPropertyChanged(nameof(PlantChoices));
        OnPropertyChanged(nameof(BuildingChoices));
        return index;
    }

    /// <summary>The same settings on another kind. A colour is kept where it means the same thing: leaves stay red from a tree to a bush, but don't turn into petals.</summary>
    private static GeneratorChoice AsKind(GeneratorRecipe from, GeneratorRecipe to) => new(to with
    {
        Color = GeneratorNames.Color(from) == GeneratorNames.Color(to) ? from.Color : null,
        Accent = GeneratorNames.Accent(from) == GeneratorNames.Accent(to) ? from.Accent : null
    });

    /// <summary>A building as another kind: what that kind can have too is kept, the rest is as such a building comes.</summary>
    private static BuildingRecipe OfKind(BuildingRecipe building, BuildingKind kind)
    {
        if (kind == building.Kind)
            return building;
        var typical = Generators.Building(kind, building.Seed);
        var kept = Generators.Fitting(building with { Kind = kind });
        return kept with
        {
            Floors = kept.Floors == building.Floors ? kept.Floors : typical.Floors,
            Bays = kept.Bays == building.Bays ? kept.Bays : typical.Bays,
            Roof = kept.Roof == building.Roof ? kept.Roof : typical.Roof
        };
    }

    private void SetBuilding(Func<BuildingRecipe, BuildingRecipe> change)
    {
        if (SelectedRecipe is BuildingRecipe building)
            SetRecipe(Generators.Fitting(change(building)));
    }

    /// <summary>Draws the selected one again to <paramref name="recipe"/>, in place: live while a slider is dragged, one undo step either way. <paramref name="fitPanel"/> keeps something much bigger than it was inside its panel.</summary>
    private void SetRecipe(GeneratorRecipe recipe, bool fitPanel = false)
    {
        if (SelectedRecipe is not { } was || was == recipe)
            return;
        Rect2D? within = fitPanel ? Bounds(Working.Panels[_selectedPanelId!.Value]) : null;
        var result = EditElementInPanel(Working, _selectedPanelId!.Value, _selectedElementIndex, e => e is GroupElement { Recipe: not null } group
            ? EditResult<PanelElement>.Success(Generators.Change(group, recipe, within))
            : EditResult<PanelElement>.Failure(T("That has no settings to change.")));
        if (IsGestureActive)
            UpdateGesture(result);
        else
            Apply(result);
        RaiseGeneratorChanged();
    }

    /// <summary>
    /// Tells the floors and width sliders about another building: their ends go wide apart, then
    /// the value moves, then the ends close in. A slider whose ends pass its old value squeezes it
    /// between them and writes that back - a skyscraper would come out of being clicked with a
    /// cottage's floors.
    /// </summary>
    private void ShowBuildingSize()
    {
        string[] ends = [nameof(MinBuildingFloors), nameof(MaxBuildingFloors), nameof(MinBuildingBays), nameof(MaxBuildingBays)];
        _movingSliders = true;
        foreach (var name in ends)
            OnPropertyChanged(name);
        OnPropertyChanged(nameof(BuildingFloors));
        OnPropertyChanged(nameof(BuildingBays));
        _movingSliders = false;
        foreach (var name in ends)
            OnPropertyChanged(name);
    }

    /// <summary>Everything shown about the selected plant or building, when it's another one or has other settings.</summary>
    private void RaiseGeneratorChanged()
    {
        var recipe = SelectedRecipe;
        if (Equals(recipe, _shownRecipe))
            return;
        _shownRecipe = recipe;
        OnPropertyChanged(nameof(SelectedRecipe));
        OnPropertyChanged(nameof(GeneratorName));
        OnPropertyChanged(nameof(GeneratorKindChoices));
        OnPropertyChanged(nameof(GeneratorColorLabel));
        OnPropertyChanged(nameof(GeneratorAccentLabel));
        OnPropertyChanged(nameof(HasGeneratorAccent));
        OnPropertyChanged(nameof(GeneratorColor));
        OnPropertyChanged(nameof(GeneratorAccent));
        OnPropertyChanged(nameof(GeneratorColorHex));
        OnPropertyChanged(nameof(GeneratorAccentHex));
        OnPropertyChanged(nameof(PlantFullness));
        ShowBuildingSize();
        OnPropertyChanged(nameof(BuildingRoofChoices));
        OnPropertyChanged(nameof(BuildingWallChoices));
        OnPropertyChanged(nameof(BuildingWindowChoices));
        OnPropertyChanged(nameof(HasBuildingWalls));
        OnPropertyChanged(nameof(IsBuildingContext));
        OnPropertyChanged(nameof(IsPlantContext));
        OnPropertyChanged(nameof(IsGeneratedContext)); // last: the inspector's title follows it
        ShuffleGeneratedCommand.NotifyCanExecuteChanged();
    }
}
