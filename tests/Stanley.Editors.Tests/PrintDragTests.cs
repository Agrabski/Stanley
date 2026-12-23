using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.Rendering;
using Xunit;

namespace Stanley.Editors.Tests;

/// <summary>
/// Dragging a print across what a character wears (#190): each pointer move moves it on the stage and
/// nothing more - the galleries, each choice a picture of the whole character, are made again once, when
/// the drag is over - and the whole drag is one undo step.
/// </summary>
public sealed class PrintDragTests
{
    private static (EditorSession Session, CharacterEditorViewModel Editor) Dressed(bool shapes)
    {
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        if (shapes)
            session.Characters.NewShapeCharacterCommand.Execute(null);
        else
            session.Characters.CreateCharacter();
        var editor = session.Characters.Items.Single().Editor;
        var top = editor.Gallery(StickerSlots.Top);
        top.Wear.Execute(top.Choices.First(c => c.Label == "Hoodie"));
        var prints = editor.Gallery(StickerSlots.Print);
        prints.Wear.Execute(prints.Choices.First(c => c.Label == "Star"));
        editor.PreviewAngle = ViewAngle.ThreeQuarter;
        editor.SelectSticker(editor.Working.Stickers[StickerSlots.Print].Single());
        return (session, editor);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_move_of_the_drag_tells_the_stage_alone_and_the_galleries_hear_of_it_when_it_ends(bool shapes)
    {
        var (session, editor) = Dressed(shapes);
        var raised = new List<string?>();
        editor.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var start = editor.Working;

        Assert.True(editor.BeginArtDrag());
        for (var i = 1; i <= 20; i++)
        {
            var before = editor.LookWorking;
            editor.UpdateArtDrag(new Point2D(0.002 * i, 0.001 * i));
            Assert.NotSame(before, editor.LookWorking); // what the stage draws
        }

        Assert.Equal(20, raised.Count(n => n == nameof(CharacterEditorViewModel.LookWorking)));
        string[] pictures =
        [
            nameof(CharacterEditorViewModel.ClothesGalleries), nameof(CharacterEditorViewModel.FaceGalleries), nameof(CharacterEditorViewModel.AccessoryGalleries),
            nameof(CharacterEditorViewModel.WornStickers), nameof(CharacterEditorViewModel.Looks), nameof(CharacterEditorViewModel.Presets),
            nameof(CharacterEditorViewModel.ModuleShapeGallery), nameof(CharacterEditorViewModel.CreatureChoices), nameof(CharacterEditorViewModel.HairTabContent),
        ];
        Assert.DoesNotContain(raised, pictures.Contains);

        editor.EndArtDrag();

        Assert.Equal(1, raised.Count(n => n == nameof(CharacterEditorViewModel.ClothesGalleries)));
        Assert.Equal(1, raised.Count(n => n == nameof(CharacterEditorViewModel.Looks)));
        Assert.NotSame(start, editor.Working);
        session.Workspace.History.Undo(); // the whole drag
        Assert.Same(start, editor.Working);
    }

    [Fact]
    public void A_click_that_moves_nothing_refreshes_nothing_and_leaves_no_undo_step()
    {
        var (session, editor) = Dressed(shapes: true);
        var raised = new List<string?>();
        editor.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var start = editor.Working;

        Assert.True(editor.BeginArtDrag());
        editor.EndArtDrag();

        Assert.Empty(raised);
        Assert.Same(start, editor.Working);
        session.Workspace.History.Undo(); // putting the print on, then: there was no drag to undo
        Assert.False(editor.Working.Stickers.ContainsKey(StickerSlots.Print) && editor.Working.Stickers[StickerSlots.Print].Count > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_stage_is_drawn_from_its_last_drawing_on_every_move_not_built_again(bool shapes)
    {
        var (_, editor) = Dressed(shapes);
        var renderer = new FigureRenderer();
        renderer.Drawing(editor.LookWorking, editor.PreviewAngle, editor.StagePose);
        var builds = renderer.Builds;

        Assert.True(editor.BeginArtDrag());
        for (var i = 1; i <= 20; i++)
        {
            editor.UpdateArtDrag(new Point2D(0.002 * i, 0.001 * i));
            renderer.Drawing(editor.LookWorking, editor.PreviewAngle, editor.StagePose);
        }
        editor.EndArtDrag();
        renderer.Drawing(editor.LookWorking, editor.PreviewAngle, editor.StagePose);

        Assert.Equal(builds, renderer.Builds);
        Assert.Equal(20, renderer.Redraws);
    }
}
