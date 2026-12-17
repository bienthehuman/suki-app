using Warehouse.Core.ViewModels.Picking;

namespace Warehouse.App.Views;

/// <summary>
/// The pick list, at <c>//lists/pick?id=</c>. From 900 wide (a Windows packing station) it shows two panes:
/// the list, 360 wide on Surface2, and the open line beside it (ADR 0002, DESIGN_SYSTEM.md › Size and touch).
/// </summary>
public partial class PickListPage : ContentPage, IQueryAttributable
{
    public const double TwoPaneWidth = 900;
    public const double ListPaneWidth = 360;

    private readonly PickListViewModel _viewModel;
    private bool? _twoPane;

    public PickListPage(PickListViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _viewModel.Flashed += (_, flash) => Flash.Show(flash);
        SizeChanged += (_, _) => Layout(Width >= TwoPaneWidth);
    }

    private void Layout(bool twoPane)
    {
        if (Width <= 0 || _twoPane == twoPane)
        {
            return;
        }

        _twoPane = twoPane;
        Panes.ColumnDefinitions[0].Width = twoPane ? new GridLength(ListPaneWidth) : GridLength.Star;
        Panes.ColumnDefinitions[1].Width = twoPane ? GridLength.Star : new GridLength(0);
        if (twoPane)
        {
            ListPane.SetAppThemeColor(BackgroundColorProperty, Colour("Surface2Light"), Colour("Surface2Dark"));
        }
        else
        {
            ListPane.ClearValue(BackgroundColorProperty);
        }

        _viewModel.IsTwoPane = twoPane;
    }

    private static Color Colour(string key) => (Color)Application.Current!.Resources[key];

    public void ApplyQueryAttributes(IDictionary<string, object> query) => _viewModel.ListId = RouteQuery.Int(query, "id");

    /// <summary>Fetched on every visit, including the return from a line (FLOWS.md › Stale data).</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.AppearCommand.ExecuteAsync(null);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.DisappearCommand.Execute(null);
    }
}
