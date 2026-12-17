using Warehouse.Core.Navigation;

namespace Warehouse.App.Adapters;

/// <summary>Shell routes for Core's <see cref="Routes"/>, always on the UI thread.</summary>
/// <remarks>A 401 comes here through Core's SessionResume, which keeps the screen to return to first.</remarks>
public sealed class ShellNavigator : INavigator
{
    public Task GoToAsync(string route) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            // Several requests can fail with a 401 at once: go to login once.
            if (route == Routes.Login && Shell.Current?.CurrentState.Location.OriginalString.StartsWith(Routes.Login, StringComparison.Ordinal) == true)
            {
                return;
            }

            await Shell.Current!.GoToAsync(route);
        });
}
