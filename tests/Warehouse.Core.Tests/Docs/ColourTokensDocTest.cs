using System.Globalization;
using System.Xml.Linq;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Docs;

/// <summary>
/// The colour-token table in docs/DESIGN_SYSTEM.md and the app's Colors.xaml hold the same values, and
/// the pairs that carry text keep their contrast (WCAG AA: 4.5 for text, 3 for outlines and fills).
/// </summary>
public sealed class ColourTokensDocTest
{
    [Fact]
    public void Every_token_in_the_doc_is_in_Colors_xaml_with_the_same_values_and_nothing_else_is()
    {
        var documented = DocumentedTokens();
        var coded = CodedTokens();

        Assert.NotEmpty(documented);
        Assert.Equal(documented.OrderBy(t => t.Key), coded.OrderBy(t => t.Key));
    }

    [Theory]
    [InlineData("Fg", "Canvas", 4.5)]
    [InlineData("Fg", "Surface", 4.5)]
    [InlineData("Fg", "Surface2", 4.5)]
    [InlineData("FgMuted", "Canvas", 4.5)]
    [InlineData("FgMuted", "Surface", 4.5)]
    [InlineData("FgSubtle", "Canvas", 4.5)]
    [InlineData("FgSubtle", "Surface", 4.5)]
    [InlineData("OnAccent", "Accent", 4.5)]
    [InlineData("OnAccent", "Danger", 4.5)]
    [InlineData("Accent", "Surface", 4.5)]
    [InlineData("Danger", "Surface", 4.5)]
    [InlineData("AccentText", "AccentSoft", 4.5)]
    [InlineData("DangerText", "DangerSoft", 4.5)]
    [InlineData("WarningText", "WarningSoft", 4.5)]
    [InlineData("InfoText", "InfoSoft", 4.5)]
    [InlineData("BorderStrong", "Surface", 3)]
    public void Text_and_outlines_keep_their_contrast_in_both_themes(string fore, string back, double minimum)
    {
        var tokens = CodedTokens();

        foreach (var theme in new[] { 0, 1 })
        {
            var ratio = Contrast(tokens[fore][theme], tokens[back][theme]);
            Assert.True(ratio >= minimum, $"{fore} on {back} ({(theme == 0 ? "light" : "dark")}) is {ratio:F2}, under {minimum}.");
        }
    }

    private static Dictionary<string, string[]> DocumentedTokens()
    {
        var doc = File.ReadAllText(RepoRoot.File("docs/DESIGN_SYSTEM.md"));
        var table = doc[doc.IndexOf("<!-- colour-tokens:start -->", StringComparison.Ordinal)..doc.IndexOf("<!-- colour-tokens:end -->", StringComparison.Ordinal)];
        var tokens = new Dictionary<string, string[]>();

        // A row may hold a pair: "`AccentSoft` / `AccentText` | `#e2efe7` / `#175736` | …".
        foreach (var line in table.Split('\n').Where(l => l.StartsWith('|')).Skip(2))
        {
            var cells = line.Split('|', StringSplitOptions.TrimEntries);
            var names = Split(cells[1]);
            var light = Split(cells[2]);
            var dark = Split(cells[3]);
            for (var i = 0; i < names.Length; i++)
            {
                tokens.Add(names[i], [light[i].ToLowerInvariant(), dark[i].ToLowerInvariant()]);
            }
        }

        return tokens;
    }

    private static Dictionary<string, string[]> CodedTokens()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2009/xaml";
        var colours = XDocument.Load(RepoRoot.File("src/Warehouse.App/Resources/Styles/Colors.xaml")).Root!.Elements()
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e.Value.Trim().ToLowerInvariant());

        Assert.All(colours.Keys, key => Assert.True(key.EndsWith("Light", StringComparison.Ordinal) || key.EndsWith("Dark", StringComparison.Ordinal), $"{key} isn't a Light/Dark pair."));

        return colours.Keys.Where(k => k.EndsWith("Light", StringComparison.Ordinal)).Select(k => k[..^"Light".Length])
            .ToDictionary(name => name, name => new[] { colours[name + "Light"], colours[name + "Dark"] });
    }

    private static string[] Split(string cell) =>
        [.. cell.Split('/', StringSplitOptions.TrimEntries).Select(s => s.Trim('`'))];

    private static double Contrast(string a, string b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int i)
        {
            var c = int.Parse(hex.AsSpan(1 + (i * 2), 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(0)) + (0.7152 * Channel(1)) + (0.0722 * Channel(2));
    }
}
