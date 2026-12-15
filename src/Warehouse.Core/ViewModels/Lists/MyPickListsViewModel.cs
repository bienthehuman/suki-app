using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;

namespace Warehouse.Core.ViewModels.Lists;

/// <summary>
/// My pick lists (FLOWS.md › Picking, steps 1 and 2): the Mine and Unassigned tabs, refetched on every
/// visit and on pull to refresh, claiming from Unassigned, and opening a list of your own.
/// </summary>
public sealed partial class MyPickListsViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly IPickListService _lists;
    private readonly INavigator _navigator;
    private readonly IDialogs _dialogs;
    private readonly Workplace _workplace;

    public MyPickListsViewModel(IAuthService auth, IPickListService lists, INavigator navigator, IDialogs dialogs, Workplace workplace)
    {
        _workplace = workplace;
        _auth = auth;
        _lists = lists;
        _navigator = navigator;
        _dialogs = dialogs;
        Mine = new PickListTabViewModel(lists, PickListFilter.Mine, l => new PickListRow(l, null, OpenAsync));
        Unassigned = new PickListTabViewModel(lists, PickListFilter.Unassigned, l => new PickListRow(l, ClaimAsync));
        Current = Mine;
    }

    public PickListTabViewModel Mine { get; }

    public PickListTabViewModel Unassigned { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMineSelected), nameof(IsUnassignedSelected))]
    public partial PickListTabViewModel Current { get; set; }

    public bool IsMineSelected => Current == Mine;

    public bool IsUnassignedSelected => Current == Unassigned;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SignedInAs))]
    public partial SignedInUser? User { get; set; }

    public string SignedInAs => User is null ? "" : $"Signed in as {User.Name}";

    /// <summary>A success to confirm, e.g. after a claim.</summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }

    /// <summary>Why the last claim didn't go through.</summary>
    [ObservableProperty]
    public partial string? ClaimError { get; set; }

    /// <summary>The claim that Retry sends again, with the same key.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClaimRetryText))]
    public partial PickListRow? PendingClaim { get; set; }

    public string? ClaimRetryText => PendingClaim is null ? null : "Retry";

    /// <summary>Each time the screen appears: who is signed in (once) and the current tab, fresh.</summary>
    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        _workplace.Visit(Place.Lists);
        if (User is null)
        {
            try
            {
                User = await _auth.GetCurrentUserAsync(cancellationToken);
            }
            catch (ApiProblemException)
            {
                // The tab's own load reports the problem; the name is a nicety.
            }
        }

        await Current.RefreshAsync(cancellationToken);
    }

    [RelayCommand]
    private Task ShowMineAsync(CancellationToken cancellationToken) => SelectAsync(Mine, cancellationToken);

    [RelayCommand]
    private Task ShowUnassignedAsync(CancellationToken cancellationToken) => SelectAsync(Unassigned, cancellationToken);

    [RelayCommand]
    private Task RefreshAsync(CancellationToken cancellationToken) => Current.RefreshAsync(cancellationToken);

    [RelayCommand]
    private Task LoadMoreAsync(CancellationToken cancellationToken) => Current.LoadMoreAsync(cancellationToken);

    [RelayCommand]
    private Task RetryClaimAsync() => PendingClaim is { } row ? ClaimAsync(row) : Task.CompletedTask;

    [RelayCommand]
    private async Task SignOutAsync(CancellationToken cancellationToken)
    {
        var who = User?.Email ?? "this account";
        if (!await _dialogs.ConfirmAsync("Sign out?", $"Sign {who} out of this device. You'll need the password to sign in again.", "Sign out", "Stay signed in"))
        {
            return;
        }

        await _auth.LogoutAsync(cancellationToken);
        _workplace.Clear();
        User = null;
        await _navigator.GoToAsync(Routes.Login);
    }

    private async Task SelectAsync(PickListTabViewModel tab, CancellationToken cancellationToken)
    {
        Current = tab;
        await tab.RefreshAsync(cancellationToken);
    }

    private Task OpenAsync(PickListRow row) => _navigator.GoToAsync(Routes.PickList(row.List.Id));

    private async Task ClaimAsync(PickListRow row)
    {
        Notice = null;
        ClaimError = null;
        var order = row.List.OrderNumber;
        var result = await _lists.ClaimAsync(row.List.Id);

        if (result.Succeeded)
        {
            PendingClaim = null;
            Unassigned.Remove(row.List.Id);
            Notice = $"{order} is yours. It's in Mine.";
            await SelectAsync(Mine, CancellationToken.None);
            return;
        }

        var problem = result.Problem!;
        PendingClaim = result.CanRetry && problem.Class == ErrorClass.Transient ? row : null;
        ClaimError = problem.Class switch
        {
            ErrorClass.Transient => $"No connection. Tap Retry to claim {order}; it can't be claimed twice.",
            ErrorClass.Rejected when problem.Slug == "already-claimed" => $"Someone else claimed {order} first.",
            ErrorClass.Gone => $"{order} is no longer available to you.",
            ErrorClass.Auth => null,
            _ => problem.UserMessage,
        };

        // A definite no means the list changed under us: show what's true now (RELIABILITY.md › Stale data).
        if (!result.CanRetry)
        {
            await Unassigned.RefreshAsync(CancellationToken.None);
        }
    }
}
