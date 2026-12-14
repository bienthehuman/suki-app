using System.Text.RegularExpressions;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Architecture;

/// <summary>
/// CONVENTIONS.md: views use only the design tokens. No hex colours or font sizes in XAML or view code
/// outside Resources/Styles; those live in Colors.xaml and Styles.xaml.
/// </summary>
public sealed partial class ViewTokenTests
{
    [Fact]
    public void Views_set_no_colours_or_font_sizes_of_their_own()
    {
        var app = RepoRoot.File("src/Warehouse.App");
        var offenders =
            from file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories)
            where file.EndsWith(".xaml", StringComparison.Ordinal) || file.EndsWith(".cs", StringComparison.Ordinal)
            let relative = Path.GetRelativePath(app, file).Replace('\\', '/')
            where !relative.StartsWith("Resources/", StringComparison.Ordinal)
                && !relative.StartsWith("Platforms/", StringComparison.Ordinal)
                && !relative.StartsWith("obj/", StringComparison.Ordinal)
                && !relative.StartsWith("bin/", StringComparison.Ordinal)
            from Match m in Forbidden().Matches(File.ReadAllText(file))
            select $"{relative}: {m.Value}";

        Assert.Empty(offenders);
    }

    // "#1d6a43", "FontSize=", "FontSize =", "Color.FromArgb".
    [GeneratedRegex(@"""#[0-9A-Fa-f]{3,8}""|FontSize\s*=|Color\.From\w+|\bColors\.[A-Z]\w+\b(?!\.xaml)")]
    private static partial Regex Forbidden();
}
