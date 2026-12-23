using Stanley.Editing.Abstractions;

namespace Stanley.Editors;

public sealed partial class PageEditorViewModel
{
    /// <summary>
    /// Shows <paramref name="message"/> where a refused edit's reason goes: the status bar's red
    /// line (<see cref="EditorFramework.EditorViewModel{T}.LastError"/>), until the next edit. For
    /// what went wrong outside an edit - a dropped file that couldn't be read
    /// (<see cref="EditorFramework.Guarded"/>).
    /// </summary>
    public void ShowProblem(string message) => Apply(EditResult<PageDocument>.Failure(message));
}
