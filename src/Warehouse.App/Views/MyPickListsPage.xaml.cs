using Warehouse.Core.ViewModels.Lists;

namespace Warehouse.App.Views;

public partial class MyPickListsPage : ContentPage
{
    private readonly MyPickListsViewModel _viewModel;

    public MyPickListsPage(MyPickListsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }
}
