namespace Stanley.Editors.Tests;

/// <summary>The pages an export takes, as typed (docs/export.md).</summary>
public sealed class PageRangesTests
{
    private static IReadOnlyList<int> Parse(string? text, int pageCount = 10)
    {
        Assert.True(PageRanges.TryParse(text, pageCount, out var pages, out var error), error);
        Assert.Equal("", error);
        return pages;
    }

    private static string Problem(string text, int pageCount = 10)
    {
        Assert.False(PageRanges.TryParse(text, pageCount, out var pages, out var error));
        Assert.Empty(pages);
        return error;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingTyped_IsEveryPage(string? text) => Assert.Equal([0, 1, 2], Parse(text, 3));

    [Fact]
    public void PagesAndRanges_BecomeIndexesInPageOrder_EachOnce()
    {
        Assert.Equal([0, 1, 2, 6], Parse("1-3,7"));
        Assert.Equal([0, 1, 2, 6], Parse(" 7 , 1-3, 2 "));
        Assert.Equal([0, 1, 2, 6], Parse("1-3;7"));
        Assert.Equal([0, 1, 2, 6], Parse("1-3 7"));
        Assert.Equal([4], Parse("5"));
    }

    [Fact]
    public void ARange_CanBeOpenAtEitherEnd_BackwardsOrTypedWithALongDash()
    {
        Assert.Equal([7, 8, 9], Parse("8-"));
        Assert.Equal([0, 1], Parse("-2"));
        Assert.Equal([1, 2, 3], Parse("4-2"));
        Assert.Equal([1, 2, 3], Parse("2–4"));
    }

    [Fact]
    public void WhatCantBeRead_SaysWhy()
    {
        Assert.Contains("no page 11", Problem("9-11"), StringComparison.Ordinal);
        Assert.Contains("has 10 pages", Problem("11"), StringComparison.Ordinal);
        Assert.Contains("has one page", Problem("2", pageCount: 1), StringComparison.Ordinal);
        Assert.Contains("numbered from 1", Problem("0-2"), StringComparison.Ordinal);
        Assert.Contains("\"two\" isn't a page number", Problem("1,two"), StringComparison.Ordinal);
        Assert.Contains("isn't a range", Problem("1-2-3"), StringComparison.Ordinal);
        Assert.Contains("isn't a range", Problem("-"), StringComparison.Ordinal);
        Assert.Contains("No pages", Problem(",,"), StringComparison.Ordinal);
        Assert.Contains("isn't a page number", Problem("99999999999999999999"), StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_WritesIndexesBackTheShortWay()
    {
        Assert.Equal("1-3, 7", PageRanges.Describe([0, 1, 2, 6]));
        Assert.Equal("2", PageRanges.Describe([1]));
        Assert.Equal("1, 3, 5-6", PageRanges.Describe([5, 0, 2, 4, 4]));
        Assert.Equal("", PageRanges.Describe([]));
    }
}
