using System.Globalization;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// The pages an export takes, as typed: "1-3,7" the way a print dialog reads it (docs/export.md).
/// Numbers are the page navigator's - 1 is the first page shown, the title page if the comic
/// opens with one.
/// </summary>
public static class PageRanges
{
    /// <summary>
    /// Reads <paramref name="text"/> against a comic of <paramref name="pageCount"/> pages:
    /// single pages and ranges separated by commas (or semicolons or spaces) - "2", "1-3",
    /// "5-" (page 5 to the end), "-3" (up to page 3) - into 0-based indexes in page order, each
    /// once. Nothing typed means every page. False with <paramref name="error"/> saying what's
    /// wrong, in words for the person who typed it.
    /// </summary>
    public static bool TryParse(string? text, int pageCount, out IReadOnlyList<int> pages, out string error)
    {
        pages = [];
        error = "";
        if (pageCount < 1)
        {
            error = T("There are no pages.");
            return false;
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            pages = Enumerable.Range(0, pageCount).ToList();
            return true;
        }

        var chosen = new SortedSet<int>();
        // An en or em dash is a hyphen someone's keyboard or phone improved.
        foreach (var part in text.Replace('–', '-').Replace('—', '-').Split([',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = part.IndexOf('-', StringComparison.Ordinal);
            int from, to;
            if (dash < 0)
            {
                if (!TryNumber(part, out from))
                    return Fail(T("\"{0}\" isn't a page number. Write pages like 1-3,7.", part), out error);
                to = from;
            }
            else
            {
                var (first, last) = (part[..dash], part[(dash + 1)..]);
                from = 1;
                to = pageCount;
                if ((first.Length == 0 && last.Length == 0) || (first.Length > 0 && !TryNumber(first, out from)) || (last.Length > 0 && !TryNumber(last, out to)))
                    return Fail(T("\"{0}\" isn't a range of pages. Write pages like 1-3,7.", part), out error);
                if (from > to)
                    (from, to) = (to, from);
            }

            if (from < 1)
                return Fail(T("Pages are numbered from 1."), out error);
            if (to > pageCount)
                return Fail(Tn(pageCount, "There's no page {1}: the comic has one page.", "There's no page {1}: the comic has {0} pages.", to), out error);
            for (var page = from; page <= to; page++)
                chosen.Add(page - 1);
        }

        if (chosen.Count == 0)
            return Fail(T("No pages were given. Write pages like 1-3,7."), out error);
        pages = [.. chosen];
        return true;
    }

    /// <summary>The shortest way to write <paramref name="pages"/> (0-based indexes) back: "1-3, 7".</summary>
    public static string Describe(IEnumerable<int> pages)
    {
        var parts = new List<string>();
        int? start = null, last = null;
        foreach (var page in pages.Distinct().Order())
        {
            if (last is { } previous && page == previous + 1)
            {
                last = page;
                continue;
            }
            Flush();
            start = last = page;
        }
        Flush();
        return string.Join(", ", parts);

        void Flush()
        {
            if (start is { } a && last is { } b)
                parts.Add(a == b ? Number(a) : $"{Number(a)}-{Number(b)}");
        }

        static string Number(int index) => (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static bool Fail(string message, out string error)
    {
        error = message;
        return false;
    }
}
