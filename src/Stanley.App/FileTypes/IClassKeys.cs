namespace Stanley.App.FileTypes;

/// <summary>
/// The part of the Windows registry that says which program opens which file
/// (<c>Software\Classes</c>), as little of it as <see cref="ShareFileAssociation"/> needs, so
/// that can be tested anywhere. Keys are paths below it; the value named "" is a key's default.
/// </summary>
internal interface IClassKeys
{
    /// <summary>A text value, or null if there's none (or it isn't text).</summary>
    string? Get(string key, string name = "");

    /// <summary>The names of a key's values; none if the key isn't there.</summary>
    IReadOnlyList<string> ValueNames(string key);

    /// <summary>Whether a key has neither values nor keys below it, or isn't there.</summary>
    bool IsEmpty(string key);

    /// <summary>Sets a text value, making the key if it isn't there.</summary>
    void Set(string key, string name, string value);

    void DeleteValue(string key, string name);

    /// <summary>Deletes a key and all below it; nothing if it isn't there.</summary>
    void DeleteTree(string key);
}
