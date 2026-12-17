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
/// The pick line screen (FLOWS.md › Picking, steps 5 and 6): check the barcode, set the quantity, Confirm
/// pick. The app checks the code first so a wrong item costs no request, but the line counts as picked
/// only when Suki says so. Unpick is the correction. The barcode is scanned with the camera or a keyboard
/// wedge, or typed, and Suki is told which (S4).
/// </summary>
public sealed partial class PickLineViewModel(
    IPickListService lists, INavigator navigator, IDialogs dialogs, KeepAwake keepAwake, IBarcodeSource scanner, IFeedback feedback, Workplace workplace,
    AppLifecycle lifecycle, KeyboardWedge wedge, ProductCache products, ScanHistory history)
    : ObservableObject
{
    private IDisposable? _awake;
    private IDisposable? _wedge;

    /// <summary>How the matched barcode was scanned, sent with Confirm pick.</summary>
    private ScanSource? _source;
    private Func<Task>? _retry;

    /// <summary>From the route: <c>line?id=</c>.</summary>
    public int ListId { get; set; }

    /// <summary>From the route: <c>line?line=</c>.</summary>
    public int LineId { get; set; }

    /// <summary>
    /// From the route, when a scan on the list screen opened this line: <c>line?code=&amp;source=</c>. It
    /// already matched there, with its feedback, so the line opens ready to confirm.
    /// </summary>
    public Scan? Scanned { get; set; }

    /// <summary>
    /// Set when this line is the detail pane beside its list (two panes): Next line opens the next line
    /// there instead of on a screen of its own.
    /// </summary>
    public Func<int, Task>? OpenLine { get; set; }

    /// <summary>Set with <see cref="OpenLine"/>: "Back to the list" closes the pane instead of going back a screen.</summary>
    public Func<Task>? Close { get; set; }

    /// <summary>
    /// Naming the last wrong item: the flash and the plain message come at once, and the product's name
    /// replaces the message when the cache, or Suki, has it. Done when the scan history has it too.
    /// </summary>
    public Task Naming { get; private set; } = Task.CompletedTask;

    /// <summary>The page flashes the whole screen for each scan: Accent on a match, Danger on a wrong item.</summary>
    public event EventHandler<ScanFlash>? Flashed;

    /// <summary>The camera button: only where there is a camera (not on a Windows station, decision W13).</summary>
    public bool CanScan => scanner.IsAvailable;

    /// <summary>Why the camera can't be used, e.g. the permission was denied. Typing the code still works.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraActionText))]
    public partial string? CameraProblem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraActionText))]
    public partial bool CameraDenied { get; set; }

    public string? CameraActionText => CameraDenied ? "Open settings" : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Line), nameof(Title), nameof(NextText), nameof(ShowPickForm), nameof(ShowDone), nameof(DoneText), nameof(LeftCaption), nameof(PackedText))]
    public partial PickList? List { get; set; }

    public PickLine? Line => List?.Line(LineId);

    public string Title => List?.OrderNumber ?? "Pick line";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSkeleton))]
    public partial bool IsLoading { get; set; }

    public bool ShowSkeleton => IsLoading && Line is null;

    /// <summary>What the worker typed, or (from 1.3) what the camera read.</summary>
    [ObservableProperty]
    public partial string? Barcode { get; set; }

    /// <summary>The barcode matches this line, so Confirm pick may send it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm))]
    public partial bool IsMatched { get; set; }

    /// <summary>"SKU-101 ✓" or "Wrong item: …": the answer to the last check.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScanMatch), nameof(ScanWrong))]
    public partial string? ScanMessage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScanMatch), nameof(ScanWrong))]
    public partial bool ScanFailed { get; set; }

    /// <summary>The check's answer when it matched, shown in the success colour with the check mark.</summary>
    public string? ScanMatch => ScanFailed ? null : ScanMessage;

    /// <summary>The check's answer when it didn't: shown as an error, and nothing was sent.</summary>
    public string? ScanWrong => ScanFailed ? ScanMessage : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(CanDecrease), nameof(CanIncrease))]
    public partial int Quantity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(ConfirmText), nameof(CanUnpick), nameof(CanDecrease), nameof(CanIncrease))]
    public partial bool IsSending { get; set; }

    public string ConfirmText => IsSending ? "Sending…" : "Confirm pick";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetryMessage), nameof(ErrorMessage))]
    public partial string? Error { get; set; }

    /// <summary>"Retry" while an action's key is kept after a dropped answer; Retry sends it again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetryMessage), nameof(ErrorMessage))]
    public partial string? RetryText { get; set; }

    /// <summary>The retry banner (warning colours, DESIGN_SYSTEM.md › Components): the key is kept, Retry is safe.</summary>
    public string? RetryMessage => RetryText is null ? null : Error;

    /// <summary>The error banner: a definite no, nothing to retry.</summary>
    public string? ErrorMessage => RetryText is null ? Error : null;

    [ObservableProperty]
    public partial string? Notice { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGone), nameof(ShowPickForm), nameof(ShowDone))]
    public partial string? Gone { get; set; }

    public bool IsGone => Gone is not null;

    /// <summary>Barcode, stepper and Confirm pick: while the line still has something left to pick.</summary>
    public bool ShowPickForm => !IsGone && List is { Packed: false } && Line is { IsDone: false };

    /// <summary>A packed order's lines can't change until it is unpacked, from the list.</summary>
    public string? PackedText => List is { Packed: true } ? "This order is packed. Unpack it from the list to change a pick." : null;

    /// <summary>The line is done, as Suki confirmed: the check, and the way on.</summary>
    public bool ShowDone => !IsGone && Line is { IsDone: true };

    public string? DoneText => Line is { } line ? $"✓ Picked {line.QtyPicked} of {line.QtyToPick}" : null;

    /// <summary>Under the big number: what it counts.</summary>
    public string? LeftCaption => Line is { } line
        ? $"{line.Unit} left to pick, of {line.QtyToPick}" + (line.IsStarted ? $" ({line.QtyPicked} picked)" : "")
        : null;

    public bool CanConfirm => IsMatched && !IsSending && Line is { IsDone: false } line && Quantity >= 1 && Quantity <= line.Left;

    public bool CanDecrease => !IsSending && Quantity > 1;

    /// <summary>Capped at what is left (decision W8): the server's 422 should only fire if the list changed.</summary>
    public bool CanIncrease => !IsSending && Line is { } line && Quantity < line.Left;

    public bool CanUnpick => !IsSending && List is { Packed: false } && Line is { IsStarted: true };

    /// <summary>Once the line is done: on to the next line still to pick, or back to the list.</summary>
    public string NextText => List?.NextToPick(LineId) is null ? "Back to the list" : "Next line";

    public string QuantityDescription => Line is { } line ? $"Quantity to pick, {Quantity} {line.Unit}" : "Quantity to pick";

    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        workplace.Visit(new Place(ListId, LineId));
        _awake ??= keepAwake.Hold();
        lifecycle.Resumed -= OnResumed;
        lifecycle.Resumed += OnResumed;

        // In the detail pane the list beside it takes the wedge's scans, and hands this line its own.
        if (OpenLine is null)
        {
            _wedge ??= wedge.Listen(scan =>
            {
                Receive(scan);
                return Task.CompletedTask;
            });
        }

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
    }

    /// <summary>Back from the background: what's true now, unless an action is on its way.</summary>
    private async void OnResumed(object? sender, EventArgs e)
    {
        if (!IsSending && !IsLoading)
        {
            await LoadAsync();
        }
    }

    /// <summary>The worker typed the code (manual entry, FLOWS.md › Scanning sources).</summary>
    [RelayCommand]
    private void CheckBarcode()
    {
        if (string.IsNullOrWhiteSpace(Barcode))
        {
            Notice = null;
            IsMatched = false;
            ScanFailed = true;
            ScanMessage = "Enter the barcode on the label.";
            return;
        }

        Receive(new Scan(Barcode, ScanSource.Manual));
    }

    /// <summary>Opens the camera scanner and checks the first code it reads.</summary>
    [RelayCommand]
    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        if (!CanScan || IsSending)
        {
            return;
        }

        CameraProblem = null;
        CameraDenied = false;
        var result = await scanner.ScanAsync(cancellationToken);
        switch (result.Status)
        {
            case ScanStatus.Scanned:
                Receive(new Scan(result.Code!, ScanSource.Camera));
                break;
            case ScanStatus.PermissionDenied:
                CameraDenied = true;
                CameraProblem = "Suki Warehouse needs the camera to scan barcodes. Allow it in Settings, or type the barcode below.";
                break;
            case ScanStatus.Unavailable:
                CameraProblem = "The camera couldn't start. Type the barcode below.";
                break;
            case ScanStatus.Cancelled:
            default:
                break;
        }
    }

    [RelayCommand]
    private void OpenCameraSettings() => scanner.OpenAppSettings();

    /// <summary>
    /// A code from any source (FLOWS.md › Picking, step 5). A match sets the quantity to what is left
    /// (decision W5); a wrong item says so, with red feedback, and sends nothing (test 3).
    /// </summary>
    public void Receive(Scan scan)
    {
        if (!IsSending)
        {
            Check(scan, withFeedback: true);
        }
    }

    private void Check(Scan scan, bool withFeedback)
    {
        Notice = null;
        if (Line is not { } line || line.IsDone)
        {
            return;
        }

        var code = scan.Code;
        Barcode = code.Trim();
        if (!line.Matches(code))
        {
            IsMatched = false;
            ScanFailed = true;
            ScanMessage = WrongItemText(products.Find(code) is { } known ? ProductLookup.Found(known) : ProductLookup.Offline, line);
            if (withFeedback)
            {
                feedback.Wrong();
                Flashed?.Invoke(this, ScanFlash.Wrong);
                Naming = NameWrongItemAsync(scan, line, Title);
            }

            return;
        }

        IsMatched = true;
        _source = scan.Source;
        ScanFailed = false;
        ScanMessage = $"{line.Sku} ✓";
        Quantity = line.Left;
        if (withFeedback)
        {
            feedback.Match();
            Flashed?.Invoke(this, ScanFlash.Match);
            _ = history.MatchedAsync(scan, line, Title);
        }
    }

    /// <summary>Test 3, with the item named (FLOWS.md › Picking, step 5): "Wrong item: that is RICE-205, not SKU-101."</summary>
    private async Task NameWrongItemAsync(Scan scan, PickLine line, string order)
    {
        var lookup = await history.WrongItemAsync(scan, line, order);
        if (ScanFailed && Barcode == scan.Code.Trim())
        {
            ScanMessage = WrongItemText(lookup, line); // unless the worker has moved on meanwhile
        }
    }

    private static string WrongItemText(ProductLookup lookup, PickLine line) => lookup switch
    {
        { Product: { } product } => $"Wrong item: that is {product.Sku}, not {line.Sku}.",
        { Unknown: true } => $"Wrong item: no product in Suki has that barcode. This line is {line.Sku}.",
        _ => $"Wrong item: that barcode isn't {line.Sku}.",
    };

    [RelayCommand]
    private void Increase()
    {
        if (CanIncrease)
        {
            Quantity++;
        }
    }

    [RelayCommand]
    private void Decrease()
    {
        if (CanDecrease)
        {
            Quantity--;
        }
    }

    [RelayCommand]
    private async Task ConfirmPickAsync()
    {
        if (!CanConfirm || Line is not { } line)
        {
            return;
        }

        var barcode = Barcode!;
        var qty = Quantity;
        var source = _source;
        var label = $"the pick of {qty} {line.Unit} of {line.Sku} for {List!.OrderNumber}";
        await SendAsync(() => lists.PickAsync(ListId, line.Id, barcode, qty, source, label), ConfirmPickAsync, picked =>
        {
            var now = picked.Line(LineId);
            Notice = now is null ? null : $"Picked {now.QtyPicked} of {now.QtyToPick}";
            IsMatched = false;
            Barcode = null;
            ScanMessage = null;
        });
    }

    /// <summary>The correction for a pick: asks first, naming the line, then puts it back to nothing picked.</summary>
    [RelayCommand]
    private async Task UnpickAsync()
    {
        if (!CanUnpick || Line is not { } line)
        {
            return;
        }

        if (!await dialogs.ConfirmAsync(
            $"Unpick {line.Sku}?",
            $"The {line.QtyPicked} {line.Unit} recorded for {line.Name} go back to the shelf. The line goes back to 0 of {line.QtyToPick}.",
            "Unpick",
            "Keep the pick"))
        {
            return;
        }

        await SendUnpickAsync();
    }

    /// <summary>Sends the action whose answer was lost again, with the same key, so it can't count twice.</summary>
    [RelayCommand]
    private Task RetryAsync() => _retry?.Invoke() ?? Task.CompletedTask;

    [RelayCommand]
    private Task NextAsync() => (List?.NextToPick(LineId), OpenLine, Close) switch
    {
        ({ } next, { } open, _) => open(next.Id),
        ({ } next, null, _) => navigator.GoToAsync(Routes.NextLine(ListId, next.Id)),
        (null, _, { } close) => close(),
        _ => navigator.GoToAsync(Routes.Back),
    };

    [RelayCommand]
    private Task BackToListsAsync() => navigator.GoToAsync(Routes.Lists);

    partial void OnBarcodeChanged(string? value)
    {
        // A different code needs checking again before it can be sent.
        IsMatched = false;
        if (!string.IsNullOrEmpty(value))
        {
            ScanMessage = null;
        }
    }

    partial void OnQuantityChanged(int value)
    {
        // Typing is allowed, but never past what is left on the line (decision W8).
        if (Line is { Left: > 0 } line && value > line.Left)
        {
            Quantity = line.Left;
            return;
        }

        OnPropertyChanged(nameof(QuantityDescription));
    }

    private async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsLoading = true;
        Error = null;
        RetryText = null;
        _retry = null;
        try
        {
            Show(await lists.GetAsync(ListId, cancellationToken));
            if (List is { Cancelled: true })
            {
                Gone = PickingText.Cancelled;
            }
            else if (Line is null)
            {
                Gone = "This line is no longer on the list.";
            }
            else if (Scanned is { } scan)
            {
                Scanned = null; // once: a later visit starts from the line as Suki has it
                Check(scan, withFeedback: false);
            }
        }
        catch (ApiProblemException e) when (e.Class == ErrorClass.Transient)
        {
            Error = "No connection. Tap Retry to load the line again.";
            RetryText = "Retry";
            _retry = () => LoadAsync();
        }
        catch (ApiProblemException e)
        {
            Explain(e);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowSkeleton));
        }
    }

    private Task SendUnpickAsync()
    {
        var line = Line!;
        var label = $"the unpick of {line.Sku} for {List!.OrderNumber}";
        return SendAsync(() => lists.UnpickAsync(ListId, line.Id, label), SendUnpickAsync, unpicked =>
        {
            Notice = $"{line.Sku} unpicked: 0 of {line.QtyToPick}.";
            IsMatched = false;
        });
    }

    private async Task SendAsync(Func<Task<ActionResult<PickList>>> send, Func<Task> retry, Action<PickList> done)
    {
        Error = null;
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
            // Suki's answer is the current list (RELIABILITY.md › Stale data): show it, not our guess.
            Show(result.Value!);
            done(result.Value!);
            return;
        }

        var problem = result.Problem!;
        if (problem.Class == ErrorClass.Transient)
        {
            _retry = retry;
            RetryText = "Retry";
        }

        Explain(problem);

        // A definite no means the list changed under us: fetch what's true now, keeping the message.
        if (problem.Class == ErrorClass.Rejected)
        {
            IsMatched = false;
            try
            {
                Show(await lists.GetAsync(ListId));
                if (List is { Cancelled: true })
                {
                    // Test 7: say the order was cancelled, in place of Suki's "can't change".
                    Gone = PickingText.Cancelled;
                    Error = null;
                }
            }
            catch (ApiProblemException e) when (e.Class == ErrorClass.Gone)
            {
                Explain(e);
            }
            catch (ApiProblemException)
            {
                // The rejection is the news; a failed refetch leaves the line as it was.
            }
        }
    }

    private void Show(PickList list)
    {
        List = list;
        if (Line is { } line)
        {
            Quantity = Math.Max(1, line.Left);
        }

        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(CanIncrease));
        OnPropertyChanged(nameof(CanDecrease));
        OnPropertyChanged(nameof(CanUnpick));
    }

    private void Explain(ApiProblemException problem)
    {
        switch (problem.Class)
        {
            case ErrorClass.Gone:
                Gone = PickingText.Gone;
                break;
            case ErrorClass.Auth:
                break; // ISessionExpiry is already taking the user to login.
            case ErrorClass.Transient:
                Error = PickingText.NoConnection;
                break;
            case ErrorClass.Rejected when problem.Slug == "validation":
                Error = First(problem.Problem.FieldErrors("qty"))
                    ?? First(problem.Problem.FieldErrors("barcode"))
                    ?? problem.UserMessage;
                break;
            default:
                Error = problem.UserMessage;
                break;
        }
    }

    private static string? First(IReadOnlyList<string> messages) => messages.Count > 0 ? messages[0] : null;
}
