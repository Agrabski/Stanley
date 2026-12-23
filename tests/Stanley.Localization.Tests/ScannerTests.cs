namespace Stanley.Localization.Tests;

/// <summary>The scanner the guard-rail tests stand on: it has to see every key the way the code and the XAML compiler do.</summary>
public sealed class ScannerTests
{
    [Fact]
    public void CSharp_calls_give_their_keys()
    {
        const string source = """
            ShowNotice(T("Saved to {0}", saved));
            var a = Loc.T("Can't \"quote\" this\n");
            var b = Tc("verb", "Open");
            var c = Tn(pages.Count, "{0} page", "{0} pages");
            Guarded.Run(() => X(), N("share that"), Tell);
            var notOurs = Format("Skipped"); var alsoNot = other.T("Skipped too"); GetT("nor this");
            """;

        var found = SourceStrings.InCSharp(source, "a.cs").Select(s => (s.Key, s.IsPlural)).ToList();

        Assert.Equal(
            [("Saved to {0}", false), ("Can't \"quote\" this\n", false), ("share that", false), ("verb::Open", false), ("{0} page", true)],
            found);
    }

    [Fact]
    public void Xaml_extensions_give_their_keys_as_the_compiler_reads_them()
    {
        const string source = """
            <Button Content="{l:T 'Delete'}" ToolTip.Tip="{l:T 'Can\'t be undone: &quot;really&quot;&#x0a;second line'}" />
            <TextBlock Text="{Binding Count, StringFormat={l:T '\{0} pages'}}" />
            <MenuItem Header="{l:T 'Open', Context=verb}" />
            """;

        Assert.Equal(
            ["Delete", "Can't be undone: \"really\"\nsecond line", "{0} pages", "verb::Open"],
            SourceStrings.InXaml(source, "a.axaml").Select(s => s.Key));
        Assert.Equal(0, SourceStrings.UnreadableExtensions(source));
        Assert.Equal(1, SourceStrings.UnreadableExtensions("<Button Content=\"{l:T Text='Delete'}\" />"));
    }

    [Fact]
    public void Literal_texts_in_xaml_are_found_and_what_isnt_text_is_left()
    {
        const string source = """
            <!-- <Button Content="In a comment" /> -->
            <Button Name="DeleteButton" Classes="danger" Content="Delete" ToolTip.Tip="Remove it" Width="100" />
            <Button Content="+" /><TextBlock Text="100%" /><TextBlock Text="{Binding Title}" />
            <TextBlock Text="{Binding Count, StringFormat='{}{0} pages'}" /><TextBlock Text="{Binding Zoom, StringFormat='{}{0:0}%'}" />
            <Setter Property="ToolTip.Tip" Value="Click to type" /><Setter Property="Width" Value="Auto" />
            <Button>File</Button>
            <StreamGeometry x:Key="Icon">M9,3 V8 H14 A5,5 0 0 1 14,18 Z</StreamGeometry>
            <Button Content="{l:T 'Converted'}" />
            """;

        Assert.Equal(
            ["Content=\"Delete\"", "ToolTip.Tip=\"Remove it\"", "Setter ToolTip.Tip=\"Click to type\"", "StringFormat='{}{0} pages'", "File"],
            SourceStrings.LiteralsInXaml(source));
    }

    [Fact]
    public void A_static_that_translates_is_caught_and_a_computed_one_isnt()
    {
        Assert.Single(SourceStrings.TranslatedStatics("private static readonly string Name = T(\"Pages\");"));
        Assert.Single(SourceStrings.TranslatedStatics("public static IReadOnlyList<Choice> All { get; } =\n[\n    new(1, T(\"One\"))\n];"));
        Assert.Empty(SourceStrings.TranslatedStatics("public static string Name => T(\"Pages\");"));
        Assert.Empty(SourceStrings.TranslatedStatics("private static string Name() { return T(\"Pages\"); }"));
        Assert.Empty(SourceStrings.TranslatedStatics("private static readonly string Name = N(\"Pages\");\npublic string Shown => T(Name);"));
    }

    [Fact]
    public void A_file_belongs_to_the_area_with_the_longest_matching_prefix()
    {
        Assert.Equal("app", Areas.Of("src/Stanley.App/Backstage.axaml")?.Name);
        Assert.Equal("editors-page", Areas.Of("src/Stanley.Editors/Toolbar/PageToolbar.axaml")?.Name);
        Assert.Equal("editors-characters", Areas.Of("src/Stanley.Editors/Inspector/Character/BodySection.axaml")?.Name);
        Assert.Equal("editors-shared", Areas.Of("src/Stanley.Editors/RibbonStyles.axaml")?.Name);
        Assert.Equal("core", Areas.Of("src/Stanley.Editing/BubbleEditing.cs")?.Name);
    }
}
