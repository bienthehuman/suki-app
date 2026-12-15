using Warehouse.Core.ViewModels.Picking;

namespace Warehouse.App.Views;

/// <summary>The pick list, at <c>//lists/pick?id=</c>.</summary>
public partial class PickListPage : ContentPage, IQueryAttributable
{
    private readonly PickListViewModel _viewModel;

    public PickListPage(PickListViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _viewModel.Flashed += (_, flash) => Flash.Show(flash);
    }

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
