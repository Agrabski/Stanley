using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Poses;
using Xunit;

namespace Stanley.Editing.Tests;

/// <summary>Animal ears and tails that go with the face (#40) until a panel sets them by hand.</summary>
public class AnimalMoodsTests
{
    private static readonly PoseData Plain = new(ViewAngle.Front, [], new SortedDictionary<string, string>());

    private static string Shown(PoseData pose, string slot) =>
        new Sticker(StickerId.New(), "Cat", slot, [], [], slot == StickerSlots.Ears ? ["neutral", "up", "down", "back"] : ["neutral", "up", "down", "puffed"])
            .VariantFor(slot, pose.Expression);

    [Theory]
    [InlineData(ExpressionPreset.Neutral, "neutral", "neutral")]
    [InlineData(ExpressionPreset.Happy, "up", "up")]
    [InlineData(ExpressionPreset.Sad, "down", "down")]
    [InlineData(ExpressionPreset.Angry, "back", "puffed")]
    [InlineData(ExpressionPreset.Shouting, "back", "puffed")]
    [InlineData(ExpressionPreset.Surprised, "up", "puffed")]
    [InlineData(ExpressionPreset.Scared, "back", "down")]
    [InlineData(ExpressionPreset.Asleep, "neutral", "neutral")]
    public void Ears_and_tail_go_with_the_face(ExpressionPreset preset, string ears, string tail)
    {
        var pose = ExpressionPresets.Apply(Plain, ExpressionPresets.Get(preset));
        Assert.Equal((ears, tail), (Shown(pose, StickerSlots.Ears), Shown(pose, StickerSlots.Tail)));
        // Worked out when it's drawn: nothing about them is written with the face.
        Assert.DoesNotContain(StickerSlots.AnimalParts, pose.Expression.ContainsKey);
    }

    [Fact]
    public void Nothing_else_worn_goes_with_the_face()
    {
        var angry = ExpressionPresets.Apply(Plain, ExpressionPresets.Get(ExpressionPreset.Angry));
        Assert.All(StickerSlots.All.Where(s => !StickerSlots.AnimalParts.Contains(s.Name)), s => Assert.Null(AnimalMoods.For(s.Name, angry.Expression)));
    }

    [Fact]
    public void A_panel_can_set_them_by_hand_plain_neutral_included_and_hand_them_back_to_the_face()
    {
        var angry = ExpressionPresets.Apply(Plain, ExpressionPresets.Get(ExpressionPreset.Angry));
        Assert.Equal(ExpressionPresets.WithTheFace, ExpressionPresets.VariantOf(angry, StickerSlots.Ears));

        var calm = ExpressionPresets.SetVariant(angry, StickerSlots.Ears, ExpressionPresets.Neutral);
        Assert.Equal("neutral", calm.Expression[StickerSlots.Ears]);
        Assert.Equal(("neutral", "puffed"), (Shown(calm, StickerSlots.Ears), Shown(calm, StickerSlots.Tail)));
        Assert.Equal(ExpressionPreset.Angry, ExpressionPresets.Of(calm)?.Preset); // still an angry face

        // Another expression keeps what was set by hand, as it does a tipped hat.
        var sad = ExpressionPresets.Apply(calm, ExpressionPresets.Get(ExpressionPreset.Sad));
        Assert.Equal("neutral", Shown(sad, StickerSlots.Ears));
        var back = ExpressionPresets.SetVariant(sad, StickerSlots.Ears, ExpressionPresets.WithTheFace);
        Assert.DoesNotContain(StickerSlots.Ears, back.Expression.Keys);
        Assert.Equal("down", Shown(back, StickerSlots.Ears));
    }

    [Fact]
    public void Ears_without_the_variant_the_face_asks_for_stay_as_they_are()
    {
        var own = new Sticker(StickerId.New(), "Mine", StickerSlots.Ears, [], [], ["default"]);
        var angry = ExpressionPresets.Apply(Plain, ExpressionPresets.Get(ExpressionPreset.Angry));
        Assert.Equal("default", own.VariantFor(StickerSlots.Ears, angry.Expression));
        Assert.False(LookEditing.HasStyles(own with { Variants = ["neutral", "up"] }, StickerSlots.Ears)); // expressions, not styles
    }
}
