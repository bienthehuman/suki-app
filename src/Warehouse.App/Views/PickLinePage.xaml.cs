using Warehouse.Core.Navigation;
using Warehouse.Core.ViewModels.Picking;

namespace Warehouse.App.Views;

/// <summary>One line to pick, at <c>//lists/pick/line?id=&amp;line=</c>.</summary>
public partial class PickLinePage : ContentPage, IQueryAttributable
{
    private readonly PickLineViewModel _viewModel;

    public PickLinePage(PickLineViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _viewModel.Flashed += (_, flash) => Flash.Show(flash);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _viewModel.ListId = RouteQuery.Int(query, "id");
        _viewModel.LineId = RouteQuery.Int(query, "line");
        _viewModel.Scanned = Routes.ScanFrom(RouteQuery.Text(query, "code"), RouteQuery.Text(query, "source"));
    }

    /// <summary>Fetched on every visit (FLOWS.md › Stale data).</summary>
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
