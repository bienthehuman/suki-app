using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Settings;

namespace Warehouse.Core.ViewModels.Auth;

/// <summary>
/// The login screen (docs/FLOWS.md › Screens, test 1). It remembers the email and the server, never the
/// password, and stores the token only when Suki issues one.
/// </summary>
public sealed partial class LoginViewModel(IAuthService auth, IAppSettings settings, IPlatformInfo platform, INavigator navigator, Workplace workplace)
    : ObservableObject
{
    [ObservableProperty]
    public partial string Email { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    [ObservableProperty]
    public partial string Server { get; set; } = "";

    [ObservableProperty]
    public partial bool IsPasswordHidden { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial string? EmailError { get; set; }

    [ObservableProperty]
    public partial string? PasswordError { get; set; }

    [ObservableProperty]
    public partial string? ServerError { get; set; }

    public bool HasError => Error is not null;

    public string PasswordToggleText => IsPasswordHidden ? "Show" : "Hide";

    public string PasswordToggleDescription => IsPasswordHidden ? "Show password" : "Hide password";

    /// <summary>Fills in the remembered email and server. Called each time the screen appears.</summary>
    public void Load()
    {
        Email = settings.LastEmail ?? Email;
        Server = settings.ServerAddress ?? platform.DefaultServerAddress ?? "";
        Password = "";
    }

    [RelayCommand]
    private void TogglePassword()
    {
        IsPasswordHidden = !IsPasswordHidden;
        OnPropertyChanged(nameof(PasswordToggleText));
        OnPropertyChanged(nameof(PasswordToggleDescription));
    }

    [RelayCommand]
    private async Task LoginAsync(CancellationToken cancellationToken)
    {
        Error = null;
        EmailError = string.IsNullOrWhiteSpace(Email) ? "Enter your email." : null;
        PasswordError = Password.Length == 0 ? "Enter your password." : null;
        ServerError = ServerAddress.TryParse(Server, out var address, out var serverError) ? null : serverError;
        if (EmailError is not null || PasswordError is not null || ServerError is not null)
        {
            return;
        }

        settings.ServerAddress = address!.ToString().TrimEnd('/');
        Server = settings.ServerAddress;

        try
        {
            await auth.LoginAsync(Email, Password, cancellationToken);
        }
        catch (ApiProblemException e)
        {
            Error = Explain(e, Server);
            return;
        }

        settings.LastEmail = Email.Trim();
        Password = "";

        // After a 401, back to the same list and line, each fetched again by its screen (test 5).
        foreach (var route in workplace.TakeResume(settings.LastEmail).Routes)
        {
            await navigator.GoToAsync(route);
        }
    }

    private static string Explain(ApiProblemException e, string server) => e.Class switch
    {
        ErrorClass.Rejected => e.Problem.FieldErrors("email").Concat(e.Problem.FieldErrors("password")).FirstOrDefault()
            ?? e.UserMessage,
        ErrorClass.Gone => "This account can't sign in on a device. Only warehouse staff can; use the Suki web app instead.",
        ErrorClass.Transient when e.Status == 429 => "Too many sign-in attempts. Wait a minute, then try again.",
        ErrorClass.Transient => $"Can't reach Suki at {server}. Check the address and your connection, then try again.",
        _ => e.UserMessage,
    };
}
