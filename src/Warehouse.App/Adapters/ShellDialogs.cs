using Warehouse.Core.Navigation;

namespace Warehouse.App.Adapters;

/// <summary>
/// The confirm sheet. A platform alert for now: it names the thing it acts on and both choices are
/// full words, which is what the design system asks of it.
/// </summary>
public sealed class ShellDialogs : IDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.DisplayAlertAsync(title, message, accept, cancel));
}
