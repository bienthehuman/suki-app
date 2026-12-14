using Warehouse.Core.Navigation;
using Warehouse.Core.ViewModels.Auth;

namespace Warehouse.App.Views;

public partial class LoginPage : ContentPage
{
    private readonly LoginViewModel _viewModel;

    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        EmailEntry.Completed += (_, _) => PasswordEntry.Focus();
        PasswordEntry.Completed += (_, _) => ServerEntry.Focus();
#if DEBUG
        StyleGuideButton.IsVisible = true;
#endif
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.Load();
    }

    private async void OnStyleGuide(object? sender, EventArgs e) => await Shell.Current.GoToAsync(Routes.StyleGuide);
}
