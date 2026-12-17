using System.Text.RegularExpressions;
using System.Xml.Linq;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Architecture;

/// <summary>
/// DESIGN_SYSTEM.md › Accessibility, the part a test can read from the XAML: every control a screen reader
/// lands on says what it is, and nothing that holds text has a fixed size, so layouts hold at 200% text.
/// The TalkBack and Accessibility Insights pass checks the rest by hand (the PR template's checklist).
/// </summary>
public sealed partial class AccessibilityTests
{
    private const string Maui = "http://schemas.microsoft.com/dotnet/2021/maui";
    private const string Description = "SemanticProperties.Description";

    /// <summary>Inputs have no text of their own to read, so each needs a description.</summary>
    private static readonly string[] _inputs = ["Entry", "Editor", "Switch", "CheckBox", "SearchBar", "Picker", "Stepper", "ImageButton", "Slider"];

    /// <summary>Read by their text, which must be a word or a binding: "−" or "✕" alone says nothing.</summary>
    private static readonly string[] _labelled = ["Button", "ToolbarItem", "RadioButton"];

    /// <summary>Hold text, so a fixed height or width would clip it when the system text size goes up.</summary>
    private static readonly string[] _textHolders = ["Button", "Label", "Entry", "Editor", "RadioButton"];

    private static readonly string[] _sizes = ["HeightRequest", "WidthRequest"];

    [Fact]
    public void Every_control_says_what_it_is()
    {
        var offenders =
            from view in Views()
            from element in view.Xaml.Descendants()
            let name = element.Name.LocalName
            where element.Name.NamespaceName == Maui
            let description = element.Attribute(Description)?.Value
            let text = element.Attribute("Text")?.Value ?? element.Attribute("Content")?.Value ?? ""
            where (_inputs.Contains(name) && description is null)
                || (_labelled.Contains(name) && description is null && !Word().IsMatch(text))
                || (name == "Image" && description is null && element.Attribute("SemanticProperties.IsInAccessibleTree") is null)
            select $"{view.Name}: <{name}> {text}";

        Assert.Empty(offenders);
    }

    [Fact]
    public void Nothing_that_holds_text_has_a_fixed_size()
    {
        var inViews =
            from view in Views()
            from element in view.Xaml.Descendants()
            where element.Name.NamespaceName == Maui && _textHolders.Contains(element.Name.LocalName)
            from attribute in _sizes
            where element.Attribute(attribute) is not null
            select $"{view.Name}: <{element.Name.LocalName}> {attribute}, use Minimum{attribute}";

        var styles = XDocument.Load(RepoRoot.File("src/Warehouse.App/Resources/Styles/Styles.xaml"));
        var inStyles =
            from style in styles.Descendants(XName.Get("Style", Maui))
            where _textHolders.Contains(style.Attribute("TargetType")?.Value)
            from setter in style.Elements(XName.Get("Setter", Maui))
            where setter.Attribute("Property")?.Value is "HeightRequest" or "WidthRequest"
            select $"Styles.xaml: {style.Attribute("x:Key")?.Value ?? style.Attribute("TargetType")!.Value} sets {setter.Attribute("Property")!.Value}";

        Assert.Empty(inViews.Concat(inStyles));
    }

    [Fact]
    public void Button_text_wraps_instead_of_being_cut_off()
    {
        var styles = XDocument.Load(RepoRoot.File("src/Warehouse.App/Resources/Styles/Styles.xaml"));
        var buttons =
            from style in styles.Descendants(XName.Get("Style", Maui))
            where style.Attribute("TargetType")?.Value == "Button" && style.Attribute("BasedOn") is null
            let key = style.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value ?? "(implicit)"
            where key is not "Tab" and not "TabSelected" // one word each, side by side
            where !style.Elements(XName.Get("Setter", Maui)).Any(s => s.Attribute("Property")?.Value == "LineBreakMode" && s.Attribute("Value")?.Value == "WordWrap")
            select key;

        Assert.Empty(buttons);
    }

    [Fact]
    public void The_rules_find_what_they_are_for()
    {
        var bad = XElement.Parse($"""<Grid xmlns="{Maui}"><Button Text="−" HeightRequest="56" /><Entry /></Grid>""");

        Assert.DoesNotMatch(Word(), "−");
        Assert.Matches(Word(), "{Binding ConfirmText}");
        Assert.Contains(bad.Elements(), e => e.Name.LocalName == "Entry" && e.Attribute(Description) is null);
        Assert.Contains(bad.Elements(), e => e.Attribute("HeightRequest") is not null);
    }

    private static IEnumerable<(string Name, XDocument Xaml)> Views() =>
        from file in Directory.EnumerateFiles(RepoRoot.File("src/Warehouse.App/Views"), "*.xaml")
        select (Path.GetFileName(file), XDocument.Load(file));

    /// <summary>A letter, or a binding (whose text the ViewModel words).</summary>
    [GeneratedRegex(@"\p{L}|\{Binding")]
    private static partial Regex Word();
}
