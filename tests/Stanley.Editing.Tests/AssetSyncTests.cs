using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;

namespace Stanley.Editing.Tests;

public class AssetSyncTests
{
    [Theory]
    [InlineData(true, false, false, false, KeptState.Kept)]
    [InlineData(true, true, true, true, KeptState.Kept)] // the same change made in both
    [InlineData(false, false, false, true, KeptState.Different)]
    [InlineData(false, true, true, false, KeptState.ChangedHere)]
    [InlineData(false, true, false, true, KeptState.ChangedInMyAssets)]
    [InlineData(false, true, true, true, KeptState.ChangedInBoth)]
    public void The_state_follows_from_which_copies_moved(bool same, bool linked, bool here, bool there, KeptState expected) =>
        Assert.Equal(expected, AssetSync.State(same, linked, here, there));

    [Fact]
    public void Differences_name_what_changed_and_nothing_else()
    {
        var alice = CharacterDefinition.Create("Alice");
        Assert.Empty(AssetSync.Differences(alice, alice with { MyAssetsVersion = "sha256:x" }));
        Assert.Equal(["name"], AssetSync.Differences(alice, alice with { Name = "Alicia" }));
        Assert.Equal(["colors"], AssetSync.Differences(alice, LookEditing.SetColor(alice, CharacterDefinition.SkinSlot, ColorValue.FromHex("#123456"))));
        Assert.Equal(["looks"], AssetSync.Differences(alice, LookEditing.NewLook(alice, "Winter").Character));
        Assert.Equal(["body"], AssetSync.Differences(alice, alice with { Modules = new ModularBody(null, null, null, null) }));
    }
}
