using System.ComponentModel;
using Warehouse.Core.ViewModels.Lists;

namespace Warehouse.App.Views;

public partial class MyPickListsPage : ContentPage
{
    private readonly MyPickListsViewModel _viewModel;

    public MyPickListsPage(MyPickListsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _viewModel.PropertyChanged += OnViewModelChanged;
        ShowSelectedTab();
    }

    /// <summary>Every return to the screen fetches the current tab again (FLOWS.md › Picking, step 1).</summary>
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

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MyPickListsViewModel.Current))
        {
            ShowSelectedTab();
        }
    }

    private void ShowSelectedTab()
    {
        var mine = _viewModel.IsMineSelected;
        MineTab.Style = (Style)Application.Current!.Resources[mine ? "TabSelected" : "Tab"];
        UnassignedTab.Style = (Style)Application.Current.Resources[mine ? "Tab" : "TabSelected"];
        SemanticProperties.SetDescription(MineTab, mine ? "Mine, selected" : "Mine");
        SemanticProperties.SetDescription(UnassignedTab, mine ? "Unassigned" : "Unassigned, selected");
    }
}
