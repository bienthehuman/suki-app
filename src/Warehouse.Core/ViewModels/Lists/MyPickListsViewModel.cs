using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;

namespace Warehouse.Core.ViewModels.Lists;

/// <summary>
/// Where login lands. In 0.5 it shows who is signed in and signs out; slice 1.1 fills it with the
/// Mine and Unassigned tabs.
/// </summary>
public sealed partial class MyPickListsViewModel(IAuthService auth, INavigator navigator, IDialogs dialogs) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SignedInAs))]
    public partial SignedInUser? User { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    public string SignedInAs => User is null ? "" : $"Signed in as {User.Name} ({User.Email})";

    public bool HasError => Error is not null;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Error = null;
        try
        {
            User = await auth.GetCurrentUserAsync(cancellationToken);
        }
        catch (ApiProblemException e) when (e.Class != ErrorClass.Auth)
        {
            // Auth is handled once, by ISessionExpiry: the app is already on its way to login.
            Error = e.UserMessage;
        }
        catch (ApiProblemException)
        {
        }
    }

    [RelayCommand]
    private async Task SignOutAsync(CancellationToken cancellationToken)
    {
        var who = User?.Email ?? "this account";
        if (!await dialogs.ConfirmAsync("Sign out?", $"Sign {who} out of this device. You'll need the password to sign in again.", "Sign out", "Stay signed in"))
        {
            return;
        }

        await auth.LogoutAsync(cancellationToken);
        User = null;
        await navigator.GoToAsync(Routes.Login);
    }
}
