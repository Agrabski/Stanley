using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Storage;

namespace Stanley.Editors;

/// <summary>What My Assets does the same with every simple kind, whatever is in it.</summary>
internal interface IKeptKind
{
    bool Has(string id);
    void Rename(string id, string name);
    void Remove(string id);

    /// <summary>What was read is out of date.</summary>
    void Forget();
}

/// <summary>
/// The kept things of one simple kind (docs/asset-packs.md §10.5) - a shape, sticker, pattern,
/// background or pose. A comic takes a plain copy, so keeping one always makes another.
/// </summary>
public sealed class KeptKind<TId, T> : IKeptKind where TId : struct, IStrongId<TId> where T : class
{
    private readonly Func<AssetStore<TId, T>> _store;
    private readonly Func<T, TId> _id;
    private readonly Func<T, string> _name;
    private readonly Func<T, string, T> _renamed;
    private readonly Action _changed;

    // Read once and kept until something is written (or the folder changes): galleries list
    // them, and those are rebuilt on every step of a slider's drag.
    private IReadOnlyList<T>? _all;

    internal KeptKind(Func<AssetStore<TId, T>> store, Func<T, TId> id, Func<T, string> name, Func<T, string, T> renamed, Action changed) =>
        (_store, _id, _name, _renamed, _changed) = (store, id, name, renamed, changed);

    /// <summary>Every one, by name; one that can't be read is left out. Throws if My Assets can't be read at all.</summary>
    public IReadOnlyList<T> All() => _all ??= _store().List();

    /// <summary><see cref="All"/>, or none if My Assets can't be read - for a gallery, which then is as if nothing were kept.</summary>
    public IReadOnlyList<T> Quietly() => _all ??= MyAssetsLibrary.Quietly(_store().List);

    public T? Find(TId id) => Quietly().FirstOrDefault(t => _id(t).Value == id.Value);

    /// <summary>Saves a new one.</summary>
    /// <param name="undo">Takes it out again.</param>
    public T Keep(T asset, out Action undo)
    {
        _store().Save(asset);
        _changed();
        undo = () => Remove(_id(asset));
        return asset;
    }

    public void Rename(TId id, string name)
    {
        if (Find(id) is not { } asset || string.IsNullOrWhiteSpace(name) || _name(asset) == name.Trim())
            return;
        _store().Save(_renamed(asset, name.Trim()));
        _changed();
    }

    /// <summary>Takes one out of My Assets (and out of every pack). Comics that use it keep their own copy.</summary>
    public void Remove(TId id)
    {
        _store().Remove(id);
        _changed();
    }

    /// <summary><paramref name="name"/>, or "<paramref name="name"/> 2", "... 3" - the first that none has yet.</summary>
    public string NextName(string name)
    {
        var taken = Quietly().Select(_name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var next = name;
        for (var n = 2; taken.Contains(next); n++)
            next = $"{name} {n}";
        return next;
    }

    bool IKeptKind.Has(string id) => Quietly().Any(t => _id(t).Value == id);
    void IKeptKind.Rename(string id, string name) => Rename(TId.FromValue(id), name);
    void IKeptKind.Remove(string id) => Remove(TId.FromValue(id));
    void IKeptKind.Forget() => _all = null;
}
