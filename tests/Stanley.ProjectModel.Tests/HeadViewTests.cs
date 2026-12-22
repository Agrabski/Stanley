using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;

namespace Stanley.ProjectModel.Tests;

/// <summary>A head seen from another side than its body (<see cref="PoseData.HeadView"/>, docs/turned-view.md §7): the figure and the file.</summary>
public class HeadViewTests
{
    private static readonly ModuleShape Block = new(PanelShapes.Rectangle(new Rect2D(0, 0, 1, 1)).Anchors);
    private static readonly ModuleShape Wedge = new(PanelShapes.Rectangle(new Rect2D(0, 0, 1, 1)).Anchors.Take(3).ToList());

    private static readonly ModularBody Creature = new(new ShapeModule(Wedge, 0.25, 0.25), new ShapeModule(Block, 0.3, 0.35), new LimbModule(LimbStyle.Tube, 0.3, 0.07), new LimbModule(LimbStyle.Tube, 0.3, 0.08));

    private static CharacterDefinition Person => CharacterDefinition.Create("A");

    private static BodyFigure Figure(CharacterDefinition character, ViewAngle body, HeadView? head) =>
        CharacterRig.Build(character, body, new PoseData(body, [], [], HeadView: head));

    /// <summary>Every outline point of a figure, in order.</summary>
    private static List<Point2D> Points(BodyFigure figure) => figure.Layers.SelectMany(layer =>
        (layer.Torso ?? []).Concat((layer.Shapes ?? []).SelectMany(s => s.Anchors).Select(a => a.Point))
        .Concat(layer.Capsules.SelectMany(c => new[] { c.From, c.To, new Point2D(c.FromRadius, c.ToRadius) }))
        .Concat(layer.Ellipses.SelectMany(e => new[] { e.Center, new Point2D(e.RadiusX, e.RadiusY) }))).ToList();

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.ThreeQuarter)]
    [InlineData(ViewAngle.Profile)]
    public void A_head_told_to_look_where_the_body_does_is_the_head_it_had(ViewAngle view)
    {
        foreach (var character in new[] { Person, Person with { Modules = Creature } })
            Assert.Equal(Points(Figure(character, view, null)), Points(Figure(character, view, new HeadView(view))));
    }

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.ThreeQuarter)]
    [InlineData(ViewAngle.Profile)]
    public void The_heads_view_changes_the_head_and_leaves_the_body_and_its_joints_alone(ViewAngle body)
    {
        var with = Figure(Person, body, null);
        foreach (var head in Enum.GetValues<ViewAngle>())
        foreach (var flipped in new bool?[] { null, true })
        {
            var own = Figure(Person, body, new HeadView(head, flipped));
            Assert.Equal(with.Layout.Bones, own.Layout.Bones);
            Assert.Equal(with.Regions.Head.Center.Y, own.Regions.Head.Center.Y, 3);
            Assert.Equal(body, own.AngleOf(BodyRegion.Torso));
            Assert.Equal(head, own.AngleOf(BodyRegion.Head));
            Assert.False(own.IsMirrored(BodyRegion.Torso));
            Assert.Equal(flipped == true && head != ViewAngle.Front, own.IsMirrored(BodyRegion.Head));
        }
    }

    [Fact]
    public void A_head_side_on_has_its_nose_on_the_side_it_looks_to()
    {
        double Nose(HeadView head)
        {
            var figure = Figure(Person, ViewAngle.Front, head);
            var centre = figure.Regions.Head.Center.X;
            var points = figure.Layers.SelectMany(l => l.Ellipses).Where(e => e.Center.Y < figure.Regions.Head.Center.Y + figure.Regions.Head.RadiusY);
            var right = points.Max(e => e.Center.X + e.RadiusX) - centre;
            var left = centre - points.Min(e => e.Center.X - e.RadiusX);
            return right - left;
        }

        Assert.True(Nose(new HeadView(ViewAngle.Profile)) > 0.001);
        Assert.True(Nose(new HeadView(ViewAngle.Profile, true)) < -0.001);
        Assert.Equal(0, Nose(new HeadView(ViewAngle.Front)), 6);
    }

    [Fact]
    public void A_head_built_from_a_shape_turns_round_only_when_it_looks_back_side_on()
    {
        var character = Person with { Modules = Creature };
        Assert.True(CharacterRig.CanTurnHead(character));
        var rest = Points(Figure(character, ViewAngle.Profile, null));

        Assert.Equal(rest, Points(Figure(character, ViewAngle.Profile, new HeadView(ViewAngle.Front))));
        Assert.NotEqual(rest, Points(Figure(character, ViewAngle.Profile, new HeadView(ViewAngle.Profile, true))));
    }

    [Fact]
    public void All_head_or_no_head_there_is_nothing_to_turn_so_nothing_does()
    {
        foreach (var body in new[] { Creature with { Head = null }, Creature with { Torso = null } })
        {
            var character = Person with { Modules = body };
            Assert.False(CharacterRig.CanTurnHead(character));
            var figure = Figure(character, ViewAngle.Profile, new HeadView(ViewAngle.Profile, true));
            Assert.Equal(Points(Figure(character, ViewAngle.Profile, null)), Points(figure));
            Assert.Equal(ViewAngle.Profile, figure.AngleOf(BodyRegion.Head));
            Assert.False(figure.IsMirrored(BodyRegion.Head));
        }
    }

    [Fact]
    public void The_file_mentions_a_head_view_only_when_there_is_one_and_it_round_trips()
    {
        var root = Directory.CreateTempSubdirectory("stanley-head").FullName;
        try
        {
            var repository = Storage.ProjectRepository.Initialize(root, "C", new PageTrim(new PageSize(210, 297), 3));
            var issue = new Issue(IssueId.New(), "1", "", [], new SortedDictionary<CharacterId, CharacterRevisionId>());
            repository.SaveIssue(issue);
            var page = new Page(PageId.New(), "p", null, []);
            repository.SavePage(issue.Id, page);
            CharacterInstance Instance(HeadView? head) => new(CharacterId.New(), new CharacterPlacement(new Point2D(1, 2), 3, false), null, new PoseData(ViewAngle.Profile, [], [], HeadView: head), null);
            HeadView?[] heads = [null, new HeadView(ViewAngle.Front), new HeadView(ViewAngle.ThreeQuarter, true)];
            var panel = new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 50, 50)), null, heads.Select(Instance).ToList(), []);
            repository.SavePanel(issue.Id, page.Id, panel);

            Assert.Equal(heads, repository.LoadPanel(issue.Id, page.Id, panel.Id).CharacterInstances.Select(c => c.Pose.HeadView));
            var file = File.ReadAllText(Directory.GetFiles(root, $"{panel.Id.Value}.json", SearchOption.AllDirectories).Single());
            Assert.Equal(2, file.Split("\"headView\"").Length - 1);
            Assert.Equal(1, file.Split("\"flipped\"").Length - 1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
