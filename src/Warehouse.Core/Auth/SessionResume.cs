using Warehouse.Core.Navigation;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Auth;

/// <summary>
/// A 401 on a signed-in request (ARCHITECTURE.md › Authentication, step 4): keep the screen the worker was
/// on, then go to login. Signing in again as the same person returns there, refetched (test 5).
/// </summary>
public sealed class SessionResume(Workplace workplace, INavigator navigator, IAppSettings settings) : ISessionExpiry
{
    public Task SessionExpiredAsync()
    {
        workplace.Hold(settings.LastEmail);
        return navigator.GoToAsync(Routes.Login);
    }
}
