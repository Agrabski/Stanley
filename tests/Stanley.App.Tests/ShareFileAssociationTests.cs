using Stanley.App.FileTypes;

namespace Stanley.App.Tests;

/// <summary>What Stanley writes to the Windows registry so that a double-clicked .stpack opens it, and what it leaves alone (docs/asset-packs.md §10.4).</summary>
public class ShareFileAssociationTests
{
    private const string Exe = @"C:\Users\Zoë Q\AppData\Local\Stanley\current\stanley.exe";

    private readonly FakeClassKeys _user = new();
    private readonly FakeClassKeys _machine = new();

    private ShareFileAssociation Association(string exe = Exe) => new(_user, _machine, exe);

    [Fact]
    public void Installing_opens_the_files_with_Stanley_and_uninstalling_leaves_nothing()
    {
        Association().Register();

        Assert.Equal("Stanley.ComicEditor.AssetPack", _user.Get(".stpack"));
        Assert.Equal(["Stanley.ComicEditor.AssetPack"], _user.ValueNames(@".stpack\OpenWithProgids"));
        Assert.Equal($"\"{Exe}\" \"%1\"", _user.Get(@"Stanley.ComicEditor.AssetPack\shell\open\command"));
        Assert.Equal($"\"{Exe}\",0", _user.Get(@"Stanley.ComicEditor.AssetPack\DefaultIcon"));

        Association().Unregister();
        Assert.Empty(_user.Dump());
        Assert.Empty(_machine.Dump());
    }

    [Fact]
    public void An_update_changes_nothing()
    {
        Association().Register();
        var before = _user.Dump();
        Association().Register();
        Assert.Equal(before, _user.Dump());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Another_programs_claim_stays_and_Stanley_is_only_listed(bool everyones, bool onlyListed)
    {
        var claimed = everyones ? _machine : _user;
        if (onlyListed)
            claimed.Set(@".stpack\OpenWithProgids", "Other.Pack", "");
        else
            claimed.Set(".stpack", "", "Other.Pack");
        var userBefore = _user.Dump();
        var machineBefore = _machine.Dump();

        Association().Register();
        Assert.Equal(!everyones && !onlyListed ? "Other.Pack" : null, _user.Get(".stpack"));
        Assert.Contains(ShareFileAssociation.TypeId, _user.ValueNames(@".stpack\OpenWithProgids"));
        Assert.Equal(machineBefore, _machine.Dump());

        Association().Unregister();
        Assert.Equal(userBefore, _user.Dump());
        Assert.Equal(machineBefore, _machine.Dump());
    }

    [Fact]
    public void What_another_program_added_since_survives_the_uninstall()
    {
        Association().Register();
        _user.Set(".stpack", "", "Other.Pack");
        _user.Set(".stpack", "PerceivedType", "compressed");
        _user.Set(@".stpack\OpenWithProgids", "Other.Pack", "");

        Association().Unregister();

        Assert.Equal([@".stpack|=Other.Pack", @".stpack|PerceivedType=compressed", @".stpack\OpenWithProgids|Other.Pack="], _user.Dump());
    }

    [Fact]
    public void Uninstalling_one_Stanley_leaves_the_one_installed_elsewhere_since()
    {
        Association().Register();
        Association(@"D:\Stanley\current\stanley.exe").Register();
        var before = _user.Dump();

        Association().Unregister();
        Assert.Equal(before, _user.Dump());
        Association(@"d:\stanley\current\Stanley.exe").Unregister();
        Assert.Empty(_user.Dump());
    }

    [Fact]
    public void Uninstalling_what_was_never_registered_touches_nothing()
    {
        _user.Set(".stpack", "", "Other.Pack");
        var before = _user.Dump();
        Association().Unregister();
        Assert.Equal(before, _user.Dump());
    }

    /// <summary>The registry in memory: keys and value names in any letter case, and a key's parents made with it.</summary>
    private sealed class FakeClassKeys : IClassKeys
    {
        private readonly SortedDictionary<string, SortedDictionary<string, string>> _keys = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every value, as key|name=text; and keys holding nothing at all, as key.</summary>
        public List<string> Dump() =>
            [.. _keys.SelectMany(k => IsEmpty(k.Key) ? [k.Key] : k.Value.Select(v => $"{k.Key}|{v.Key}={v.Value}"))];

        public string? Get(string key, string name = "") => _keys.GetValueOrDefault(key)?.GetValueOrDefault(name);

        public IReadOnlyList<string> ValueNames(string key) => _keys.TryGetValue(key, out var values) ? [.. values.Keys] : [];

        public bool IsEmpty(string key) => ValueNames(key).Count == 0 && !_keys.Keys.Any(k => IsBelow(k, key));

        public void Set(string key, string name, string value)
        {
            for (var end = key.IndexOf('\\'); end >= 0; end = key.IndexOf('\\', end + 1))
                Key(key[..end]);
            Key(key)[name] = value;
        }

        public void DeleteValue(string key, string name) => _keys.GetValueOrDefault(key)?.Remove(name);

        public void DeleteTree(string key)
        {
            foreach (var gone in _keys.Keys.Where(k => k.Equals(key, StringComparison.OrdinalIgnoreCase) || IsBelow(k, key)).ToList())
                _keys.Remove(gone);
        }

        private SortedDictionary<string, string> Key(string key) =>
            _keys.TryGetValue(key, out var values) ? values : _keys[key] = new(StringComparer.OrdinalIgnoreCase);

        private static bool IsBelow(string key, string parent) => key.StartsWith(parent + @"\", StringComparison.OrdinalIgnoreCase);
    }
}
