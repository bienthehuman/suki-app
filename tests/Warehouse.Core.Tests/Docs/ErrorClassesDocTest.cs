using System.Text.RegularExpressions;
using Warehouse.Core.Api;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Docs;

/// <summary>The error-classes table in docs/RELIABILITY.md and ApiErrorClassifier.Rules say the same thing.</summary>
public sealed partial class ErrorClassesDocTest
{
    [Fact]
    public void Every_status_in_the_doc_is_a_rule_and_every_rule_is_in_the_doc()
    {
        var documented = DocumentedRules().OrderBy(r => r.ToString()).ToList();
        var coded = ApiErrorClassifier.Rules.OrderBy(r => r.ToString()).ToList();

        Assert.NotEmpty(documented);
        Assert.Equal(documented, coded);
    }

    [Fact]
    public void Every_class_has_exactly_one_row()
    {
        var rows = TableRows().Select(r => r.Class).ToList();

        Assert.Equal(Enum.GetValues<ErrorClass>().Order(), rows.Order());
    }

    private static IEnumerable<ErrorRule> DocumentedRules() =>
        from row in TableRows()
        from Match m in StatusPattern().Matches(row.Responses)
        select new ErrorRule(int.Parse(m.Groups["status"].Value, System.Globalization.CultureInfo.InvariantCulture),
            m.Groups["slug"].Success ? m.Groups["slug"].Value : null, row.Class);

    private static IEnumerable<(ErrorClass Class, string Responses)> TableRows()
    {
        var doc = File.ReadAllText(RepoRoot.File("docs/RELIABILITY.md"));
        var table = doc[doc.IndexOf("<!-- error-classes:start -->", StringComparison.Ordinal)..doc.IndexOf("<!-- error-classes:end -->", StringComparison.Ordinal)];

        foreach (var line in table.Split('\n').Where(l => l.StartsWith('|')).Skip(2))
        {
            var cells = line.Split('|', StringSplitOptions.TrimEntries);
            yield return (Enum.Parse<ErrorClass>(cells[1]), cells[2]);
        }
    }

    // "409 `already-claimed`" or a bare "503". Three digits on their own, so "1 to 4" never matches.
    [GeneratedRegex(@"\b(?<status>[1-5]\d\d)\b(?: `(?<slug>[a-z-]+)`)?")]
    private static partial Regex StatusPattern();
}
