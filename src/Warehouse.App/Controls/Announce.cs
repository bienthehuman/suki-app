namespace Warehouse.App.Controls;

/// <summary>
/// Reads a label's text aloud when it appears or changes, while the label is on screen (DESIGN_SYSTEM.md ›
/// Accessibility). Set on the <c>FieldError</c> style, so a wrong scan or a form error is heard at once,
/// not only when the screen reader's focus reaches it. Text set before the page shows isn't announced:
/// the screen reader reads the page then.
/// </summary>
public static class Announce
{
    public static readonly BindableProperty ChangesProperty =
        BindableProperty.CreateAttached("Changes", typeof(bool), typeof(Announce), false, propertyChanged: OnChangesChanged);

    public static bool GetChanges(BindableObject view) => (bool)view.GetValue(ChangesProperty);

    public static void SetChanges(BindableObject view, bool value) => view.SetValue(ChangesProperty, value);

    /// <summary>Says <paramref name="text"/> if the element is on screen. Shared with <see cref="Banner"/>.</summary>
    public static void Say(VisualElement element, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text) && element.Handler is not null)
        {
            SemanticScreenReader.Default.Announce(text);
        }
    }

    private static void OnChangesChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not Label label)
        {
            return;
        }

        label.PropertyChanged -= OnLabelChanged;
        if ((bool)newValue)
        {
            label.PropertyChanged += OnLabelChanged;
        }
    }

    private static void OnLabelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == Label.TextProperty.PropertyName && sender is Label label)
        {
            Say(label, label.Text);
        }
    }
}
