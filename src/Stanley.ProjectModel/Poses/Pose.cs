using Stanley.ProjectModel.Ids;

namespace Stanley.ProjectModel.Poses;

/// <summary>
/// <c>poses/&lt;id&gt;-slug.json</c> - a named, project-level pose library entry ("apply
/// with one click, then adjust"). Shares its data shape with the pose a panel's
/// character instance embeds inline for an unsaved, ad hoc pose.
/// </summary>
/// <param name="Lift">In My Assets (docs/asset-packs.md §10.5): how far the lowest foot is off the floor, as a fraction of the height of whoever was posed - so the pose lands, or jumps, right on another body. Null (absent from the file) = on the floor.</param>
public sealed record Pose(PoseId Id, string Name, PoseData Data, double? Lift = null);
