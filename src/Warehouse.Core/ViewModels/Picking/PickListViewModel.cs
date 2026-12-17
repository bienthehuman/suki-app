using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.PickLists;
using Warehouse.Core.Platform;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;

namespace Warehouse.Core.ViewModels.Picking;

/// <summary>
/// The pick list screen (FLOWS.md › Picking, step 3): its lines with <c>picked / to pick</c>, fetched on
/// every visit, with the display kept on while it is open. Tapping a line opens it, and so does scanning
/// its barcode (step 4). When every line is picked, Pack (step 7), with Unpack as its correction.
/// </summary>
public sealed partial class PickListViewModel(
    IPickListService lists,
    INavigator navigator,
    IDialogs dialogs,
    KeepAwake keepAwake,
    IBarcodeSource scanner,
    IFeedback feedback,
    Workplace workplace,
    AppLifecycle lifecycle,
    KeyboardWedge wedge,
    ProductCache products,
    ScanHistory history,
    Func<PickLineViewModel> newLine) : ObservableObject
{
    private IDisposable? _awake;
    private IDisposable? _wedge;
    private int _scans;
    private Func<Task>? _retry;

    /// <summary>Naming the last item scanned that isn't on this list, after the flash (as on the line screen).</summary>
    public Task Naming { get; private set; } = Task.CompletedTask;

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
    [NotifyPropertyChangedFor(nameof(Title), nameof(Progress), nameof(AllPicked), nameof(AllPickedText), nameof(CanPack), nameof(CanUnpack), nameof(IsPacked))]
    public partial PickList? List { get; set; }

    public string Title => List?.OrderNumber ?? "Pick list";

    public string? Progress => List?.Progress;

    public bool AllPicked => List?.AllPicked == true;

    public bool IsPacked => List?.Packed == true;

    /// <summary>The state of the whole list, above its lines.</summary>
    public string? AllPickedText => IsPacked
        ? "Packed. Shipping is done in the Suki web app."
        : AllPicked ? "Every line is picked. Pack the order when it's boxed." : null;

    /// <summary>The primary action once every line is picked (FLOWS.md › Picking, step 7).</summary>
    public bool CanPack => List is { ReadyToPack: true } && !IsSending;

    /// <summary>The correction for a pack, offered on this screen: a packed list leaves Mine.</summary>
    public bool CanUnpack => IsPacked && !IsSending;

    public string PackText => IsSending ? "Sending…" : "Pack order";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPack), nameof(CanUnpack), nameof(PackText))]
    public partial bool IsSending { get; set; }

    /// <summary>Why the last pack or unpack didn't go through.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionRetryMessage), nameof(ActionErrorMessage))]
    public partial string? ActionError { get; set; }

    /// <summary>"Retry" while a pack or unpack's key is kept after a dropped answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionRetryMessage), nameof(ActionErrorMessage))]
    public partial string? RetryText { get; set; }

    /// <summary>The retry banner (warning colours, DESIGN_SYSTEM.md › Components): the key is kept, Retry is safe.</summary>
    public string? ActionRetryMessage => RetryText is null ? null : ActionError;

    /// <summary>The error banner: a definite no, nothing to retry.</summary>
    public string? ActionErrorMessage => RetryText is null ? ActionError : null;

    [ObservableProperty]
    public partial string? Notice { get; set; }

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
    [NotifyPropertyChangedFor(nameof(IsGone), nameof(ShowLines), nameof(ShowDetailHint))]
    public partial string? Gone { get; set; }

    public bool IsGone => Gone is not null;

    public bool ShowLines => !IsGone;

    public bool ShowSkeleton => IsLoading && Lines.Count == 0;

    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        workplace.Visit(new Place(ListId));
        _awake ??= keepAwake.Hold();
        lifecycle.Resumed -= OnResumed;
        lifecycle.Resumed += OnResumed;
        _wedge ??= wedge.Listen(ReceiveWedgeAsync);
        await products.LoadAsync(cancellationToken);
        await LoadAsync(cancellationToken);
    }

    [RelayCommand]
    private void Disappear()
    {
        _awake?.Dispose();
        _awake = null;
        _wedge?.Dispose();
        _wedge = null;
        lifecycle.Resumed -= OnResumed;
        CloseDetail();
    }

    /// <summary>
    /// A wedge scan (test 8). With a line open beside the list, a code for that line is checked there, ready
    /// to confirm; any other code opens its own line, as a scan on the list does.
    /// </summary>
    private Task ReceiveWedgeAsync(Scan scan)
    {
        if (List is null || IsGone)
        {
            return Task.CompletedTask;
        }

        if (Detail is { Line: { IsDone: false } line } detail && line.Matches(scan.Code))
        {
            detail.Receive(scan);
            return Task.CompletedTask;
        }

        return ReceiveAsync(scan);
    }

    /// <summary>Back from the background: what's true now, unless an action is on its way.</summary>
    private async void OnResumed(object? sender, EventArgs e)
    {
        if (!IsSending && !IsLoading)
        {
            await LoadAsync(CancellationToken.None);
        }
    }

    [RelayCommand]
    private Task RefreshAsync(CancellationToken cancellationToken) => LoadAsync(cancellationToken);

    /// <summary>
    /// The window is wide enough for two panes (a Windows packing station, 900 wide or more, ADR 0002): the
    /// line opens in the detail pane beside the list instead of on its own screen. Set by the page.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDetailHint))]
    public partial bool IsTwoPane { get; set; }

    /// <summary>The line open in the detail pane: the same ViewModel the pick line screen uses.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDetailHint))]
    public partial PickLineViewModel? Detail { get; set; }

    /// <summary>Two panes and no line open yet: the detail pane says what to do.</summary>
    public bool ShowDetailHint => IsTwoPane && Detail is null && !IsGone;

    partial void OnIsTwoPaneChanged(bool value)
    {
        // Narrowed to one pane: the list alone, as on a phone. Tapping a line opens its screen again.
        if (!value)
        {
            CloseDetail();
        }
    }

    /// <summary>
    /// Opens a line: in the detail pane with two panes, else on its own screen. <paramref name="scan"/> is
    /// a code already scanned and matched on this screen, so the line opens ready to confirm.
    /// </summary>
    public async Task OpenLineAsync(int lineId, Scan? scan = null)
    {
        if (!IsTwoPane)
        {
            await navigator.GoToAsync(Routes.PickLine(ListId, lineId, scan));
            return;
        }

        CloseDetail();
        var detail = newLine();
        detail.ListId = ListId;
        detail.LineId = lineId;
        detail.Scanned = scan;
        detail.OpenLine = id => OpenLineAsync(id);
        detail.Close = () =>
        {
            CloseDetail();
            return Task.CompletedTask;
        };
        detail.PropertyChanged += OnDetailChanged;
        detail.Flashed += OnDetailFlashed;
        Detail = detail;
        Select(lineId);
        await detail.AppearCommand.ExecuteAsync(null);
    }

    private void CloseDetail()
    {
        if (Detail is not { } detail)
        {
            return;
        }

        detail.PropertyChanged -= OnDetailChanged;
        detail.Flashed -= OnDetailFlashed;
        detail.DisappearCommand.Execute(null);
        Detail = null;
        Select(null);
    }

    /// <summary>What Suki answered the detail pane is the list's news too: show it beside the line.</summary>
    private void OnDetailChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PickLineViewModel.List) || sender is not PickLineViewModel { List: { } list } detail || list.Id != ListId)
        {
            return;
        }

        Show(list);
        Select(detail.LineId);
        if (list.Cancelled)
        {
            Gone = PickingText.Cancelled;
            CloseDetail();
        }
    }

    private void OnDetailFlashed(object? sender, ScanFlash flash) => Flashed?.Invoke(this, flash);

    private void Select(int? lineId)
    {
        foreach (var row in Lines)
        {
            row.IsSelected = row.Line.Id == lineId;
        }
    }

    [RelayCommand]
    private Task BackToListsAsync() => navigator.GoToAsync(Routes.Lists);

    private Task OpenAsync(PickLine line) => OpenLineAsync(line.Id);

    /// <summary>Asks first, naming the order and what's in it, then packs it with its own key.</summary>
    [RelayCommand]
    private async Task PackAsync()
    {
        if (!CanPack || List is not { } list)
        {
            return;
        }

        if (!await dialogs.ConfirmAsync(
            $"Pack order {list.OrderNumber}?",
            $"{list.Lines.Count} {(list.Lines.Count == 1 ? "line" : "lines")}, {list.Units} {(list.Units == 1 ? "unit" : "units")}.",
            "Pack",
            "Not yet"))
        {
            return;
        }

        await SendPackAsync(list.OrderId, list.OrderNumber);
    }

    [RelayCommand]
    private async Task UnpackAsync()
    {
        if (!CanUnpack || List is not { } list)
        {
            return;
        }

        if (!await dialogs.ConfirmAsync(
            $"Unpack order {list.OrderNumber}?",
            "It goes back to picking, so its lines can be changed. Pack it again when it's right.",
            "Unpack",
            "Keep it packed"))
        {
            return;
        }

        await SendUnpackAsync(list.OrderId, list.OrderNumber);
    }

    /// <summary>Sends the pack or unpack whose answer was lost again, with the same key.</summary>
    [RelayCommand]
    private Task RetryAsync() => _retry?.Invoke() ?? Task.CompletedTask;

    private Task SendPackAsync(int orderId, string order) =>
        SendAsync(() => lists.PackAsync(orderId, $"packing {order}"), () => SendPackAsync(orderId, order), list => $"{list.OrderNumber} is packed.");

    private Task SendUnpackAsync(int orderId, string order) =>
        SendAsync(() => lists.UnpackAsync(orderId, $"unpacking {order}"), () => SendUnpackAsync(orderId, order), list => $"{list.OrderNumber} is back in picking.");

    private async Task SendAsync(Func<Task<ActionResult<PickList>>> send, Func<Task> retry, Func<PickList, string> done)
    {
        ActionError = null;
        Notice = null;
        RetryText = null;
        _retry = null;
        IsSending = true;
        ActionResult<PickList> result;
        try
        {
            result = await send();
        }
        finally
        {
            IsSending = false;
        }

        if (result.Succeeded)
        {
            Show(result.Value!);
            Notice = done(result.Value!);
            return;
        }

        var problem = result.Problem!;
        switch (problem.Class)
        {
            case ErrorClass.Transient:
                _retry = retry;
                RetryText = "Retry";
                ActionError = PickingText.NoConnection;
                return;
            case ErrorClass.Gone:
                Gone = PickingText.Gone;
                Lines.Clear();
                List = null;
                return;
            case ErrorClass.Auth:
                return; // SessionResume is taking the worker to login, and back here after.
            case ErrorClass.Rejected when problem.Slug == "validation":
                ActionError = problem.Problem.FieldErrors("lines") is [var first, ..] ? first : problem.UserMessage;
                break;
            default:
                ActionError = problem.UserMessage;
                break;
        }

        // A definite no means the list changed under us: show what's true now, keeping the message. A
        // cancelled order says so itself (test 7), in place of Suki's "can't change".
        if (problem.Class == ErrorClass.Rejected)
        {
            await LoadAsync(CancellationToken.None);
            if (IsGone)
            {
                ActionError = null;
            }
        }
    }

    private void Show(PickList list)
    {
        List = list;
        Lines.Clear();
        foreach (var line in list.Lines)
        {
            Lines.Add(new PickLineRow(line, OpenAsync));
        }
    }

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
        _scans++;
        var lines = List?.Lines ?? [];
        var match = lines.FirstOrDefault(l => l.Matches(scan.Code) && !l.IsDone);
        var order = Title;
        if (match is null)
        {
            var done = lines.FirstOrDefault(l => l.Matches(scan.Code));
            if (done is null)
            {
                ScanMessage = NotOnListText(products.Find(scan.Code) is { } known ? ProductLookup.Found(known) : ProductLookup.Offline);
                Naming = NameNotOnListAsync(scan, order);
            }
            else
            {
                ScanMessage = $"{done.Sku} is already picked.";
                _ = history.AlreadyPickedAsync(scan, done, order);
            }

            feedback.Wrong();
            Flashed?.Invoke(this, ScanFlash.Wrong);
            return;
        }

        feedback.Match();
        Flashed?.Invoke(this, ScanFlash.Match);
        _ = history.MatchedAsync(scan, match, order);
        await OpenLineAsync(match.Id, scan with { Code = scan.Code.Trim() });
    }

    private async Task NameNotOnListAsync(Scan scan, string order)
    {
        var scanned = _scans;
        var lookup = await history.NotOnListAsync(scan, order);
        if (scanned == _scans)
        {
            ScanMessage = NotOnListText(lookup); // unless another scan came meanwhile
        }
    }

    private static string NotOnListText(ProductLookup lookup) => lookup switch
    {
        { Product: { } product } => $"Wrong item: {product.Sku} isn't on this list.",
        { Unknown: true } => "Wrong item: no product in Suki has that barcode.",
        _ => "Wrong item: no line on this list has that barcode.",
    };

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            var list = await lists.GetAsync(ListId, cancellationToken);
            Show(list);

            Error = null;
            IsStale = false;
            Gone = list.Cancelled ? PickingText.Cancelled : null;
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
public sealed partial class PickLineRow : ObservableObject
{
    public PickLineRow(PickLine line, Func<PickLine, Task> open)
    {
        Line = line;
        OpenCommand = new AsyncRelayCommand(() => open(line));
    }

    public PickLine Line { get; }

    /// <summary>Open in the detail pane beside the list (two panes only).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public IAsyncRelayCommand OpenCommand { get; }

    public string Description => $"{Line.Sku}, {Line.Name}, {Line.QtyPicked} of {Line.QtyToPick} picked";
}

/// <summary>Sentences both picking screens use.</summary>
public static class PickingText
{
    /// <summary>DESIGN_SYSTEM.md › UX states › Gone.</summary>
    public const string Gone = "This list was reassigned or cancelled.";

    /// <summary>The order was cancelled mid-pick (FLOWS.md › Who can do what, test 7).</summary>
    public const string Cancelled = "This order was cancelled. There's nothing more to pick or pack on it.";

    /// <summary>DESIGN_SYSTEM.md › Components › Retry banner.</summary>
    public const string NoConnection = "No connection. Tap Retry; it won't double-count.";
}
