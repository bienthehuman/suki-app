using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Platform;

namespace Warehouse.Core.ViewModels.Picking;

/// <summary>
/// The pick list screen (FLOWS.md › Picking, step 3): its lines with <c>picked / to pick</c>, fetched on
/// every visit, with the display kept on while it is open. Tapping a line opens it. Pack is slice 1.4.
/// </summary>
public sealed partial class PickListViewModel(IPickListService lists, INavigator navigator, KeepAwake keepAwake) : ObservableObject
{
    private IDisposable? _awake;

    /// <summary>From the route: <c>pick?id=</c>.</summary>
    public int ListId { get; set; }

    public ObservableCollection<PickLineRow> Lines { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Progress), nameof(AllPicked), nameof(AllPickedText))]
    public partial PickList? List { get; set; }

    public string Title => List?.OrderNumber ?? "Pick list";

    public string? Progress => List?.Progress;

    public bool AllPicked => List?.AllPicked == true;

    /// <summary>Pack arrives in slice 1.4; until then the screen says the picking is done.</summary>
    public string? AllPickedText => AllPicked ? "Every line is picked." : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSkeleton))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BlockingError), nameof(StaleError))]
    public partial string? Error { get; set; }

    /// <summary>The refresh failed but the last good lines are still shown, marked not current.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BlockingError), nameof(StaleError))]
    public partial bool IsStale { get; set; }

    public string? BlockingError => IsStale ? null : Error;

    public string? StaleError => IsStale ? Error : null;

    /// <summary>The list was reassigned, voided or moved out of scope: say so, offer the way back.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGone), nameof(ShowLines))]
    public partial string? Gone { get; set; }

    public bool IsGone => Gone is not null;

    public bool ShowLines => !IsGone;

    public bool ShowSkeleton => IsLoading && Lines.Count == 0;

    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        _awake ??= keepAwake.Hold();
        await LoadAsync(cancellationToken);
    }

    [RelayCommand]
    private void Disappear()
    {
        _awake?.Dispose();
        _awake = null;
    }

    [RelayCommand]
    private Task RefreshAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    [RelayCommand]
    private Task BackToListsAsync() => navigator.GoToAsync(Routes.Lists);

    private Task OpenAsync(PickLine line) => navigator.GoToAsync(Routes.PickLine(ListId, line.Id));

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            var list = await lists.GetAsync(ListId, cancellationToken);
            List = list;
            Lines.Clear();
            foreach (var line in list.Lines)
            {
                Lines.Add(new PickLineRow(line, OpenAsync));
            }

            Error = null;
            IsStale = false;
            Gone = null;
        }
        catch (ApiProblemException e) when (e.Class == ErrorClass.Gone)
        {
            Gone = PickingText.Gone;
            Lines.Clear();
            List = null;
        }
        catch (ApiProblemException e) when (e.Class != ErrorClass.Auth)
        {
            Error = e.Class == ErrorClass.Transient ? "No connection. Pull down or tap Retry to load the list again." : e.UserMessage;
            IsStale = Lines.Count > 0;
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
        }
    }
}

/// <summary>One line on the pick list. The whole row is the tap target (DESIGN_SYSTEM.md › Components).</summary>
public sealed class PickLineRow
{
    public PickLineRow(PickLine line, Func<PickLine, Task> open)
    {
        Line = line;
        OpenCommand = new AsyncRelayCommand(() => open(line));
    }

    public PickLine Line { get; }

    public IAsyncRelayCommand OpenCommand { get; }

    public string Description => $"{Line.Sku}, {Line.Name}, {Line.QtyPicked} of {Line.QtyToPick} picked";
}

/// <summary>Sentences both picking screens use.</summary>
public static class PickingText
{
    /// <summary>DESIGN_SYSTEM.md › UX states › Gone.</summary>
    public const string Gone = "This list was reassigned or cancelled.";

    /// <summary>DESIGN_SYSTEM.md › Components › Retry banner.</summary>
    public const string NoConnection = "No connection. Tap Retry; it won't double-count.";
}
