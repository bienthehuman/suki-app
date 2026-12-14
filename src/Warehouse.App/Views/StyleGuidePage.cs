#if DEBUG
using Warehouse.App.Controls;

namespace Warehouse.App.Views;

/// <summary>
/// Debug only (DESIGN_SYSTEM.md › Style-guide page): every token, type style, component and UX state,
/// in light and dark. Built in code so it can walk the token list; it uses only the shared styles.
/// </summary>
public sealed class StyleGuidePage : ContentPage
{
    private static readonly string[] _tokens =
    [
        "Canvas", "Surface", "Surface2", "Border", "BorderStrong", "Fg", "FgMuted", "FgSubtle", "Accent", "OnAccent",
        "AccentSoft", "AccentText", "Danger", "DangerSoft", "DangerText", "WarningSoft", "WarningText", "InfoSoft", "InfoText",
    ];

    public StyleGuidePage()
    {
        Title = "Style guide";
        var page = new VerticalStackLayout { Spacing = 16 };
        page.SetDynamicResource(Microsoft.Maui.Controls.Layout.PaddingProperty, "PageGutter");

        page.Add(Heading("Theme"));
        page.Add(Row(
            new Button { Text = "Light", Command = new Command(() => Application.Current!.UserAppTheme = AppTheme.Light) },
            new Button { Text = "Dark", Command = new Command(() => Application.Current!.UserAppTheme = AppTheme.Dark) },
            new Button { Text = "System", Command = new Command(() => Application.Current!.UserAppTheme = AppTheme.Unspecified) }));

        page.Add(Heading("Colour tokens"));
        foreach (var token in _tokens)
        {
            page.Add(Swatch(token));
        }

        page.Add(Heading("Type"));
        page.Add(Styled("Caption", "Caption · Open · 2 min ago"));
        page.Add(Styled("Body", "Body · Pick 6 of RICE-205 from A-03-2."));
        page.Add(Styled("Title", "Title · Pick list PL-000123"));
        page.Add(Styled("Code", "SKU-101  0O 1lI 4900000000017"));
        page.Add(Styled("Quantity", "6"));

        page.Add(Heading("Buttons"));
        page.Add(Primary("Confirm pick"));
        page.Add(Busy("Sending…"));
        page.Add(new Button { Text = "Pack order SO-2026-000123", Style = Named("DangerButton") });
        page.Add(Row(new Button { Text = "Unpick" }, new Button { Text = "Show", Style = Named("LinkButton") }));

        page.Add(Heading("Tabs"));
        var tabs = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)] };
        tabs.Add(new Button { Text = "Mine", Style = Named("TabSelected") }, 0);
        tabs.Add(new Button { Text = "Unassigned", Style = Named("Tab") }, 1);
        page.Add(tabs);

        page.Add(Heading("Fields"));
        page.Add(Styled("FieldLabel", "Email"));
        page.Add(new Border { Style = Named("Field"), Content = new Entry { Text = "warehouse@suki.test" } });
        page.Add(Styled("FieldError", "Enter your password."));
        page.Add(Styled("Hint", "Your Suki address, for example https://suki.example.com."));

        page.Add(Heading("Banners"));
        page.Add(new Banner { Kind = BannerKind.Info, Text = "3 lists assigned to you." });
        page.Add(new Banner { Kind = BannerKind.Warning, Text = "Sending… Waiting for Suki to confirm." });
        page.Add(new Banner { Kind = BannerKind.Error, Text = "These credentials do not match an active account." });
        page.Add(new Banner { Kind = BannerKind.Success, Text = "Picked 6 of 6." });

        page.Add(Heading("UX states"));
        page.Add(State("Loading", Skeleton()));
        page.Add(State("Empty", Card("No pick lists assigned to you. Claim one from Unassigned.", "Show unassigned")));
        page.Add(State("Error", new Banner { Kind = BannerKind.Error, Text = "Something went wrong on our side. Error ID 01JF3Z8Q." }));
        page.Add(State("Offline", new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Banner { Kind = BannerKind.Warning, Text = "No connection. Tap Retry; it won't double-count.", ActionText = "Retry", ActionCommand = new Command(() => { }) },
                Styled("Caption", "Not current · last updated 10:42"),
            },
        }));
        page.Add(State("Gone", Card("This list was reassigned or cancelled.", "Back to my pick lists")));
        page.Add(State("Signed out", Styled("Muted", "Your shift's sign-in ended. Sign in again and you'll carry on where you left off.")));
        page.Add(State("Destructive confirm", new Button
        {
            Text = "Unpick SKU-101",
            Command = new Command(async () => await DisplayAlertAsync("Unpick SKU-101?", "This sets the line back to 0 of 6.", "Unpick", "Keep it")),
        }));

        Content = new ScrollView { Content = page };
    }

    private static Style Named(string key) => (Style)Application.Current!.Resources[key];

    private static Label Heading(string text)
    {
        var label = new Label { Text = text, Style = Named("Title"), Margin = new Thickness(0, 16, 0, 0) };
        SemanticProperties.SetHeadingLevel(label, SemanticHeadingLevel.Level2);
        return label;
    }

    private static Label Styled(string style, string text) => new() { Text = text, Style = Named(style) };

    private static HorizontalStackLayout Row(params View[] views)
    {
        var row = new HorizontalStackLayout { Spacing = 8 };
        foreach (var view in views)
        {
            row.Add(view);
        }

        return row;
    }

    private static Grid Swatch(string token)
    {
        var resources = Application.Current!.Resources;
        var light = (Color)resources[$"{token}Light"];
        var dark = (Color)resources[$"{token}Dark"];
        var box = new BoxView { WidthRequest = 48, HeightRequest = 48, CornerRadius = 8 };
        box.SetAppThemeColor(BoxView.ColorProperty, light, dark);

        var grid = new Grid { ColumnSpacing = 16, ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(new Border { Content = box, Style = Named("Card"), Padding = 0 }, 0);
        grid.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children = { Styled("Body", token), Styled("Caption", $"{light.ToArgbHex()[3..]} / {dark.ToArgbHex()[3..]}") },
        }, 1);
        return grid;
    }

    private static Button Primary(string text) => new() { Text = text, Style = Named("PrimaryButton") };

    private static Grid Busy(string text)
    {
        var onAccent = new Label { Text = text, VerticalOptions = LayoutOptions.Center, FontFamily = "AtkinsonSemiBold" };
        onAccent.SetAppThemeColor(Label.TextColorProperty, (Color)Application.Current!.Resources["OnAccentLight"], (Color)Application.Current.Resources["OnAccentDark"]);
        var spinner = new ActivityIndicator { IsRunning = true, HeightRequest = 24, WidthRequest = 24 };
        spinner.SetAppThemeColor(ActivityIndicator.ColorProperty, (Color)Application.Current.Resources["OnAccentLight"], (Color)Application.Current.Resources["OnAccentDark"]);

        var grid = new Grid();
        grid.Add(new Button { Text = "", IsEnabled = false, Style = Named("PrimaryButton") });
        grid.Add(new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 8, InputTransparent = true, Children = { spinner, onAccent } });
        return grid;
    }

    private static Border Card(string text, string action) => new()
    {
        Style = Named("Card"),
        Content = new VerticalStackLayout { Spacing = 8, Children = { Styled("Body", text), Primary(action) } },
    };

    private static VerticalStackLayout Skeleton()
    {
        var rows = new VerticalStackLayout { Spacing = 8 };
        for (var i = 0; i < 3; i++)
        {
            rows.Add(new BoxView { HeightRequest = 56, Style = Named("Skeleton") });
        }

        return rows;
    }

    private static VerticalStackLayout State(string name, View example) =>
        new() { Spacing = 8, Children = { Styled("Caption", name), example } };
}
#endif
