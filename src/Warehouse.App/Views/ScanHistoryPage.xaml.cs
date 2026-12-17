using Warehouse.Core.ViewModels.Scanning;

namespace Warehouse.App.Views;

/// <summary>The shift's scans, at <c>//lists/history</c>.</summary>
public partial class ScanHistoryPage : ContentPage
{
    private readonly ScanHistoryViewModel _viewModel;

    public ScanHistoryPage(ScanHistoryViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.AppearCommand.ExecuteAsync(null);
    }
}
