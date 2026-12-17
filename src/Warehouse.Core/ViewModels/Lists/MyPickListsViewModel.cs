using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Platform;
using Warehouse.Core.Products;

namespace Warehouse.Core.ViewModels.Lists;

/// <summary>
/// My pick lists (FLOWS.md › Picking, steps 1 and 2): the Mine and Unassigned tabs, refetched on every
/// visit and on pull to refresh, claiming from Unassigned, and opening a list of your own. It also offers
/// any action Suki never answered, e.g. a pick sent just before the app was killed (ARCHITECTURE.md › Local
/// storage): Retry sends it again with its saved key, and it is never sent without asking.
/// </summary>
public sealed partial class MyPickListsViewModel : ObservableObject
{
    private readonly IAuthService _auth;
    private readonly IPickListService _lists;
    private readonly INavigator _navigator;
    private readonly IDialogs _dialogs;
    private readonly Workplace _workplace;
    private readonly IdempotentAction _actions;
    private readonly AppLifecycle _lifecycle;
    private readonly ProductCache _products;

    public MyPickListsViewModel(
        IAuthService auth, IPickListService lists, INavigator navigator, IDialogs dialogs, Workplace workplace, IdempotentAction actions, AppLifecycle lifecycle,
        ProductCache products)
    {
        _products = products;
        _workplace = workplace;
        _actions = actions;
        _lifecycle = lifecycle;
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
    [NotifyPropertyChangedFor(nameof(ClaimRetryMessage), nameof(ClaimErrorMessage))]
    public partial string? ClaimError { get; set; }

    /// <summary>The claim that Retry sends again, with the same key.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClaimRetryText), nameof(ClaimRetryMessage), nameof(ClaimErrorMessage))]
    public partial PickListRow? PendingClaim { get; set; }

    public string? ClaimRetryText => PendingClaim is null ? null : "Retry";

    /// <summary>The retry banner (warning colours): the claim's key is kept, Retry is safe.</summary>
    public string? ClaimRetryMessage => PendingClaim is null ? null : ClaimError;

    /// <summary>The error banner: a definite no.</summary>
    public string? ClaimErrorMessage => PendingClaim is null ? ClaimError : null;

    /// <summary>The oldest action Suki never answered, offered again until it is sent or discarded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnconfirmedText), nameof(UnconfirmedRetryText), nameof(UnconfirmedDiscardText))]
    public partial PendingAction? Unconfirmed { get; set; }

    /// <summary>Set when Retry on an unconfirmed action found no connection again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnconfirmedText))]
    public partial bool UnconfirmedStillOffline { get; set; }

    public string? UnconfirmedText => Unconfirmed is { } action
        ? (UnconfirmedStillOffline ? "Still no connection. " : "") + $"Suki hasn't confirmed {action.Label}. Tap Retry; it won't double-count."
        : null;

    public string? UnconfirmedRetryText => Unconfirmed is null ? null : "Retry";

    public string? UnconfirmedDiscardText => Unconfirmed is null ? null : "Discard";

    /// <summary>Suki's definite no to an unconfirmed action sent again: it's over, and here's why.</summary>
    [ObservableProperty]
    public partial string? UnconfirmedError { get; set; }

    /// <summary>Each time the screen appears: who is signed in (once) and the current tab, fresh.</summary>
    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        _workplace.Visit(Place.Lists);
        _lifecycle.Resumed -= OnResumed;
        _lifecycle.Resumed += OnResumed;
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

        // The product cache, once after each launch or sign-in, in the background: the lists don't wait for it.
        _ = _products.RefreshIfStaleAsync(CancellationToken.None);

        await LoadUnconfirmedAsync(cancellationToken);
        await Current.RefreshAsync(cancellationToken);
    }

    /// <summary>A cycle count, from the toolbar.</summary>
    [RelayCommand]
    private Task ShowCycleCountAsync() => _navigator.GoToAsync(Routes.CycleCount);

    /// <summary>The shift's scans, from the toolbar.</summary>
    [RelayCommand]
    private Task ShowScanHistoryAsync() => _navigator.GoToAsync(Routes.ScanHistory);

    [RelayCommand]
    private void Disappear() => _lifecycle.Resumed -= OnResumed;

    /// <summary>Sends the unconfirmed action again with its saved key, then reopens its pick list.</summary>
    [RelayCommand]
    private async Task RetryUnconfirmedAsync()
    {
        if (Unconfirmed is not { } action)
        {
            return;
        }

        Notice = null;
        UnconfirmedError = null;
        var result = await _lists.ResendAsync(action);
        if (result.Succeeded)
        {
            UnconfirmedStillOffline = false;
            Notice = $"Suki has confirmed {action.Label}.";
            await LoadUnconfirmedAsync(CancellationToken.None);
            if (result.Value is { ListId: { } listId })
            {
                await _navigator.GoToAsync(Routes.PickList(listId));
            }
            else
            {
                await SelectAsync(Mine, CancellationToken.None);
            }

            return;
        }

        var problem = result.Problem!;
        if (problem.Class == ErrorClass.Transient)
        {
            UnconfirmedStillOffline = true;
            return;
        }

        if (problem.Class == ErrorClass.Auth)
        {
            return; // login, then back here; the action keeps its key
        }

        // A definite no: the action is over (IdempotentAction dropped it). Say why, offer the next.
        UnconfirmedError = problem.Class == ErrorClass.Gone
            ? $"Suki didn't take {action.Label}: the list was reassigned or cancelled."
            : $"Suki didn't take {action.Label}: {problem.UserMessage}";
        await LoadUnconfirmedAsync(CancellationToken.None);
        await Current.RefreshAsync(CancellationToken.None);
    }

    /// <summary>Asks first: discarding doesn't undo anything Suki already recorded.</summary>
    [RelayCommand]
    private async Task DiscardUnconfirmedAsync()
    {
        if (Unconfirmed is not { } action)
        {
            return;
        }

        if (!await _dialogs.ConfirmAsync(
            "Discard it?",
            $"The app stops offering {action.Label}. If Suki recorded it before the connection dropped, it stays recorded; open the list to check.",
            "Discard",
            "Keep it"))
        {
            return;
        }

        await _actions.DiscardAsync(action.Scope);
        UnconfirmedError = null;
        await LoadUnconfirmedAsync(CancellationToken.None);
    }

    /// <summary>Back from the background: the current tab, fresh (RELIABILITY.md › Stale data).</summary>
    private async void OnResumed(object? sender, EventArgs e)
    {
        if (!Current.IsLoading)
        {
            await Current.RefreshAsync(CancellationToken.None);
        }
    }

    private async Task LoadUnconfirmedAsync(CancellationToken cancellationToken)
    {
        var waiting = await _actions.UnconfirmedAsync(cancellationToken);

        // A claim that just failed on this screen has its own Retry; don't offer it twice.
        var next = waiting.FirstOrDefault(a => PendingClaim is not { } claim || a.Scope != $"claim:{claim.List.Id}");
        if (next?.Scope != Unconfirmed?.Scope)
        {
            UnconfirmedStillOffline = false;
        }

        Unconfirmed = next;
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
        var result = await _lists.ClaimAsync(row.List.Id, $"your claim on {order}");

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
