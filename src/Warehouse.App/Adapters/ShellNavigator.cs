using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;

namespace Warehouse.App.Adapters;

/// <summary>Shell routes for Core's <see cref="Routes"/>, always on the UI thread.</summary>
public sealed class ShellNavigator : INavigator, ISessionExpiry
{
    public Task GoToAsync(string route) =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.GoToAsync(route));

    /// <summary>A 401: back to login. Returning to the same screen afterwards is slice 1.4.</summary>
    public Task SessionExpiredAsync() =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Shell.Current?.CurrentState.Location.OriginalString.StartsWith(Routes.Login, StringComparison.Ordinal) == false)
            {
                await Shell.Current.GoToAsync(Routes.Login);
            }
        });
}
