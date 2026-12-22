namespace Stanley.App.Tests;

/// <summary>What opens the window and what goes to the CLI (docs/asset-packs.md §10.4).</summary>
public sealed class LaunchArgumentsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stanley-launch-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string FileNamed(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, "");
        return path;
    }

    [Theory]
    [InlineData("crew.stpack")]
    [InlineData("Space Cats crew (2).STPACK")]
    public void One_shared_file_opens_in_the_window(string name)
    {
        var path = FileNamed(name);
        Assert.Equal(path, LaunchArguments.SharedFile([path]));
        Assert.Equal(path, LaunchArguments.SharedFile([Path.GetRelativePath(Environment.CurrentDirectory, path)]));
    }

    [Fact]
    public void Anything_else_goes_to_the_CLI()
    {
        var file = FileNamed("crew.stpack");
        var folder = Directory.CreateDirectory(Path.Combine(_folder, "folder.stpack")).FullName;
        string[][] others =
        [
            [], ["init"], ["init", "./MyComic"], ["issue", "list", "."], ["--help"], ["--version"], [""],
            [file, file], ["init", file], [file, "--help"],
            [folder], [Path.Combine(_folder, "missing.stpack")], [FileNamed("crew.zip")], [FileNamed("stpack")]
        ];
        Assert.All(others, args => Assert.Null(LaunchArguments.SharedFile(args)));
    }
}
