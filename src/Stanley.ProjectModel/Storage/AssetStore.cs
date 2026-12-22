using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;

namespace Stanley.ProjectModel.Storage;

/// <summary>
/// One kind's folder in My Assets (docs/asset-packs.md §7.2): an <c>&lt;id&gt;-slug</c> folder or
/// <c>&lt;id&gt;-slug.json</c> file per asset, and no index. What such a folder or file holds is up
/// to the kind; finding, listing and removing them is the same for all.
/// </summary>
public sealed class AssetStore<TId, T> where TId : struct, IStrongId<TId> where T : class
{
    private readonly string _directory;
    private readonly string? _json;
    private readonly Func<string, T> _read;
    private readonly Action<string, T> _write;
    private readonly Func<T, TId> _id;
    private readonly Func<T, string> _name;
    private readonly Action<string> _removed;

    /// <param name="directory">The kind's folder.</param>
    /// <param name="json">The file that makes a folder one of these; null if each is just one file.</param>
    /// <param name="read">Reads one from its folder (or file).</param>
    /// <param name="write">Writes one there; the folder exists by then.</param>
    /// <param name="id">What one is known by.</param>
    /// <param name="name">What its folder is named after.</param>
    /// <param name="removed">Told the id of one that's gone, for the packs that list it.</param>
    internal AssetStore(string directory, string? json, Func<string, T> read, Action<string, T> write, Func<T, TId> id, Func<T, string> name, Action<string> removed) =>
        (_directory, _json, _read, _write, _id, _name, _removed) = (directory, json, read, write, id, name, removed);

    /// <summary>Every one of them, sorted by name; one that can't be read is left out rather than hiding the rest.</summary>
    public IReadOnlyList<T> List()
    {
        if (!Directory.Exists(_directory))
            return [];

        var paths = _json is null
            ? Directory.EnumerateFiles(_directory, "*." + ProjectPaths.JsonExtension)
            : Directory.EnumerateDirectories(_directory).Where(dir => File.Exists(Path.Combine(dir, _json)));
        return paths.Select(path => StoreReads.Read(path, _read, skipUnreadable: true))
            .OfType<T>()
            .OrderBy(_name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => _id(t).Value, StringComparer.Ordinal)
            .ToList();
    }

    public T Load(TId id) => _read(Find(id) ?? throw new FileNotFoundException($"Nothing with id '{id.Value}' was found in {Path.GetFileName(_directory)}."));

    public void Save(T asset) => _write(_json is null
        ? ProjectPaths.ResolveOrCreateEntityFilePath(_directory, _id(asset), _name(asset), ProjectPaths.JsonExtension)
        : ProjectPaths.ResolveOrCreateEntityDir(_directory, _id(asset), _name(asset)), asset);

    /// <summary>Removes one (comics that use it keep their own copy) and drops it from every pack that listed it. A no-op if it was never saved.</summary>
    public void Remove(TId id)
    {
        if (Find(id) is { } path)
        {
            if (_json is null)
                File.Delete(path);
            else
                Directory.Delete(path, recursive: true);
        }
        _removed(id.Value);
    }

    /// <summary>Its folder or file, readable or not; null if there's none.</summary>
    internal string? Find(TId id) => _json is null ? ProjectPaths.FindEntityFile(_directory, id, ProjectPaths.JsonExtension) : ProjectPaths.FindEntityDir(_directory, id);
}
