using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Warehouse.Core.Api;
using Warehouse.Core.PickLists;

namespace Warehouse.Core.ViewModels.Lists;

/// <summary>
/// One tab: its lists, a page at a time, and the UX states (DESIGN_SYSTEM.md › UX states). A failed
/// refresh keeps the last good lists on screen, marked not current, rather than blanking them.
/// </summary>
public sealed partial class PickListTabViewModel(IPickListService lists, PickListFilter filter, Func<PickListSummary, PickListRow> row)
    : ObservableObject
{
    private string? _next;

    public PickListFilter Filter { get; } = filter;

    public ObservableCollection<PickListRow> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSkeleton), nameof(IsEmpty), nameof(ShowList))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(ShowList), nameof(HasError), nameof(BlockingError), nameof(StaleError))]
    public partial string? Error { get; set; }

    /// <summary>The refresh failed but the last good lists are still shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BlockingError), nameof(StaleError))]
    public partial bool IsStale { get; set; }

    /// <summary>The error when there's nothing to show: in place of the list.</summary>
    public string? BlockingError => IsStale ? null : Error;

    /// <summary>The error when the last good lists are still on screen: above them, marked not current.</summary>
    public string? StaleError => IsStale ? Error : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(ShowList))]
    public partial bool HasLoaded { get; set; }

    [ObservableProperty]
    public partial bool HasMore { get; set; }

    public bool HasError => Error is not null;

    /// <summary>First load: rows in the shape of the content, no spinner over it.</summary>
    public bool ShowSkeleton => IsLoading && Items.Count == 0;

    public bool IsEmpty => HasLoaded && !IsLoading && Error is null && Items.Count == 0;

    public bool ShowList => Items.Count > 0;

    public string EmptyText => Filter == PickListFilter.Mine
        ? "No pick lists assigned to you. Claim one from Unassigned."
        : "No unassigned pick lists. New ones appear when an order is approved.";

    /// <summary>Fetches the first page again. Called on every visit, pull to refresh and Retry.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        IsLoading = true;
        try
        {
            var page = await lists.ListAsync(Filter, null, cancellationToken);
            Items.Clear();
            foreach (var list in page.Lists)
            {
                Items.Add(row(list));
            }

            _next = page.NextCursor;
            HasMore = _next is not null;
            Error = null;
            IsStale = false;
            HasLoaded = true;
        }
        catch (ApiProblemException e) when (e.Class != ErrorClass.Auth)
        {
            Error = Explain(e);
            IsStale = Items.Count > 0;
        }
        catch (ApiProblemException)
        {
            // Auth: ISessionExpiry is already taking the user to login.
        }
        finally
        {
            IsLoading = false;
            IsRefreshing = false;
            OnPropertyChanged(nameof(ShowSkeleton));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(ShowList));
        }
    }

    /// <summary>The next page, when the list scrolls near its end.</summary>
    public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
    {
        if (_next is null || IsLoading)
        {
            return;
        }

        IsLoading = true;
        try
        {
            var page = await lists.ListAsync(Filter, _next, cancellationToken);
            foreach (var list in page.Lists.Where(l => Items.All(i => i.List.Id != l.Id)))
            {
                Items.Add(row(list));
            }

            _next = page.NextCursor;
            HasMore = _next is not null;
        }
        catch (ApiProblemException e) when (e.Class != ErrorClass.Auth)
        {
            Error = Explain(e);
            IsStale = true;
        }
        catch (ApiProblemException)
        {
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Takes a list off this tab after a claim, without waiting for the refetch.</summary>
    public void Remove(int listId)
    {
        foreach (var item in Items.Where(i => i.List.Id == listId).ToList())
        {
            Items.Remove(item);
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowList));
    }

    private static string Explain(ApiProblemException e) => e.Class == ErrorClass.Transient
        ? "No connection. Pull down or tap Retry to load the lists again."
        : e.UserMessage;
}
