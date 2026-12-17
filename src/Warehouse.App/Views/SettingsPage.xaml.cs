using Warehouse.Core.ViewModels.Settings;

namespace Warehouse.App.Views;

/// <summary>Settings, at <c>//lists/settings</c>.</summary>
public partial class SettingsPage : ContentPage
{
    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
