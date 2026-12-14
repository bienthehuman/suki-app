namespace Warehouse.App.Controls;

public enum BannerKind
{
    Info,
    Warning,
    Error,
    Success,
}

/// <summary>
/// The inline banner at the top of a screen (DESIGN_SYSTEM.md › Components): a message and, for the
/// retry banner, one action. Hidden while it has no text. Its colours come from the Banner* styles.
/// </summary>
public sealed class Banner : ContentView
{
    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(nameof(Text), typeof(string), typeof(Banner), null, propertyChanged: (b, _, _) => ((Banner)b).Update());

    public static readonly BindableProperty KindProperty =
        BindableProperty.Create(nameof(Kind), typeof(BannerKind), typeof(Banner), BannerKind.Info, propertyChanged: (b, _, _) => ((Banner)b).Update());

    public static readonly BindableProperty ActionTextProperty =
        BindableProperty.Create(nameof(ActionText), typeof(string), typeof(Banner), null, propertyChanged: (b, _, _) => ((Banner)b).Update());

    public static readonly BindableProperty ActionCommandProperty =
        BindableProperty.Create(nameof(ActionCommand), typeof(System.Windows.Input.ICommand), typeof(Banner), null, propertyChanged: (b, _, _) => ((Banner)b).Update());

    private readonly Border _border = new();
    private readonly Label _label = new() { VerticalOptions = LayoutOptions.Center };
    private readonly Button _action = new() { VerticalOptions = LayoutOptions.Center };

    public Banner()
    {
        var grid = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        grid.Add(_label, 0);
        grid.Add(_action, 1);
        _border.Content = grid;
        Content = _border;
        Update();
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public BannerKind Kind
    {
        get => (BannerKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string? ActionText
    {
        get => (string?)GetValue(ActionTextProperty);
        set => SetValue(ActionTextProperty, value);
    }

    public System.Windows.Input.ICommand? ActionCommand
    {
        get => (System.Windows.Input.ICommand?)GetValue(ActionCommandProperty);
        set => SetValue(ActionCommandProperty, value);
    }

    private void Update()
    {
        IsVisible = !string.IsNullOrEmpty(Text);
        _label.Text = Text;
        _border.SetDynamicResource(StyleProperty, $"Banner{Kind}");
        _label.SetDynamicResource(StyleProperty, $"Banner{Kind}Text");
        _action.Text = ActionText;
        _action.Command = ActionCommand;
        _action.IsVisible = ActionText is not null;
        SemanticProperties.SetDescription(_border, $"{Kind}: {Text}");
    }
}
