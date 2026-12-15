using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Platform;
using Warehouse.Core.Scanning;

namespace Warehouse.Core.ViewModels.Picking;

/// <summary>
/// The pick list screen (FLOWS.md › Picking, step 3): its lines with <c>picked / to pick</c>, fetched on
/// every visit, with the display kept on while it is open. Tapping a line opens it, and so does scanning
/// its barcode (step 4). Pack is slice 1.4.
/// </summary>
public sealed partial class PickListViewModel(
    IPickListService lists, INavigator navigator, KeepAwake keepAwake, IBarcodeSource scanner, IFeedback feedback) : ObservableObject
{
    private IDisposable? _awake;

    /// <summary>The page flashes the whole screen for each scan.</summary>
    public event EventHandler<ScanFlash>? Flashed;

    public bool CanScan => scanner.IsAvailable;

    /// <summary>What the last scan here found, when it didn't open a line.</summary>
    [ObservableProperty]
    public partial string? ScanMessage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraActionText))]
    public partial bool CameraDenied { get; set; }

    public string? CameraActionText => CameraDenied ? "Open settings" : null;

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

    [RelayCommand]
    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        if (!CanScan || List is null)
        {
            return;
        }

        ScanMessage = null;
        CameraDenied = false;
        var result = await scanner.ScanAsync(cancellationToken);
        switch (result.Status)
        {
            case ScanStatus.Scanned:
                await ReceiveAsync(new Scan(result.Code!, ScanSource.Camera));
                break;
            case ScanStatus.PermissionDenied:
                CameraDenied = true;
                ScanMessage = "Suki Warehouse needs the camera to scan barcodes. Allow it in Settings, or tap a line and type the barcode.";
                break;
            case ScanStatus.Unavailable:
                ScanMessage = "The camera couldn't start. Tap a line and type the barcode.";
                break;
            case ScanStatus.Cancelled:
            default:
                break;
        }
    }

    [RelayCommand]
    private void OpenCameraSettings() => scanner.OpenAppSettings();

    /// <summary>
    /// A code from any source opens the line it belongs to, ready to confirm (FLOWS.md › Picking, step 4).
    /// A code no line has, or only a line already picked, says so and opens nothing.
    /// </summary>
    public async Task ReceiveAsync(Scan scan)
    {
        ScanMessage = null;
        var lines = List?.Lines ?? [];
        var match = lines.FirstOrDefault(l => l.Matches(scan.Code) && !l.IsDone);
        if (match is null)
        {
            var done = lines.FirstOrDefault(l => l.Matches(scan.Code));
            ScanMessage = done is null
                ? "Wrong item: no line on this list has that barcode."
                : $"{done.Sku} is already picked.";
            feedback.Wrong();
            Flashed?.Invoke(this, ScanFlash.Wrong);
            return;
        }

        feedback.Match();
        Flashed?.Invoke(this, ScanFlash.Match);
        await navigator.GoToAsync(Routes.PickLine(ListId, match.Id, scan.Code.Trim()));
    }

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
