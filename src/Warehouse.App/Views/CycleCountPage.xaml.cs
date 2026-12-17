using Warehouse.Core.ViewModels.Stock;

namespace Warehouse.App.Views;

/// <summary>A cycle count, at <c>//lists/count</c>.</summary>
public partial class CycleCountPage : ContentPage
{
    private readonly CycleCountViewModel _viewModel;

    public CycleCountPage(CycleCountViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _viewModel.Flashed += (_, flash) => Flash.Show(flash);
    }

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
