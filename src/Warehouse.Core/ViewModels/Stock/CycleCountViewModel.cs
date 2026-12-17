using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Products;
using Warehouse.Core.Scanning;
using Warehouse.Core.Stock;
using Warehouse.Core.ViewModels.Picking;

namespace Warehouse.Core.ViewModels.Stock;

/// <summary>
/// Cycle count (FLOWS.md › Cycle count): scan each product on the shelf, or type its barcode or SKU, and set
/// what was counted. Scanning a product already in the count adds one. <b>Submit count</b> asks first, then
/// posts the whole count with one key; Suki records the differences from what it had on hand, and nothing
/// for a count that matches (test 9). It is a blind count: the app never shows what Suki expects.
/// </summary>
public sealed partial class CycleCountViewModel(
    IStockService stock, ProductCache products, ScanHistory history, IBarcodeSource scanner, IFeedback feedback, IDialogs dialogs, KeyboardWedge wedge,
    KeepAwake keepAwake)
    : ObservableObject
{
    private IDisposable? _awake;
    private IDisposable? _wedge;
    private Func<Task>? _retry;

    /// <summary>The page flashes the whole screen for each scan, as on the picking screens.</summary>
    public event EventHandler<ScanFlash>? Flashed;

    /// <summary>What has been counted, the latest product first.</summary>
    public ObservableCollection<CountRow> Lines { get; } = [];

    /// <summary>The camera button: only where there is a camera.</summary>
    public bool CanScan => scanner.IsAvailable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraActionText))]
    public partial string? CameraProblem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraActionText))]
    public partial bool CameraDenied { get; set; }

    public string? CameraActionText => CameraDenied ? "Open settings" : null;

    /// <summary>A barcode or SKU typed for a worn label.</summary>
    [ObservableProperty]
    public partial string? Code { get; set; }

    /// <summary>The answer to the last scan: "RICE-101 ✓ 3 counted", or why it wasn't counted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScanMatch), nameof(ScanWrong))]
    public partial string? ScanMessage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScanMatch), nameof(ScanWrong))]
    public partial bool ScanFailed { get; set; }

    public string? ScanMatch => ScanFailed ? null : ScanMessage;

    public string? ScanWrong => ScanFailed ? ScanMessage : null;

    /// <summary>Looking up the last code: done when the product is in the count, or known to be missing.</summary>
    public Task Lookup { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSubmit), nameof(SubmitText))]
    public partial bool IsSending { get; set; }

    public bool CanSubmit => Lines.Count > 0 && !IsSending;

    public string SubmitText => IsSending ? "Sending…" : "Submit count";

    public bool IsEmpty => Lines.Count == 0;

    public bool HasLines => Lines.Count > 0;

    /// <summary>"3 products, 41 units": above the Submit button.</summary>
    public string? Totals => Lines.Count == 0 ? null : $"{Plural(Lines.Count, "product")}, {Plural(Lines.Sum(l => l.Qty), "unit")}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetryMessage), nameof(ErrorMessage))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RetryMessage), nameof(ErrorMessage))]
    public partial string? RetryText { get; set; }

    /// <summary>The retry banner: the count's key is kept, Retry can't record it twice.</summary>
    public string? RetryMessage => RetryText is null ? null : Error;

    public string? ErrorMessage => RetryText is null ? Error : null;

    /// <summary>What Suki recorded for the last count.</summary>
    [ObservableProperty]
    public partial string? Notice { get; set; }

    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        _awake ??= keepAwake.Hold();
        _wedge ??= wedge.Listen(ReceiveAsync);
        await products.LoadAsync(cancellationToken);
    }

    [RelayCommand]
    private void Disappear()
    {
        _awake?.Dispose();
        _awake = null;
        _wedge?.Dispose();
        _wedge = null;
    }

    /// <summary>A typed barcode, or a SKU (FLOWS.md › Cycle count, step 1).</summary>
    [RelayCommand]
    private Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(Code))
        {
            ScanFailed = true;
            ScanMessage = "Enter the barcode or SKU on the label.";
            return Task.CompletedTask;
        }

        var code = Code.Trim();
        Code = null;
        var bySku = products.Find(code) is null ? products.FindBySku(code) : null;
        return ReceiveAsync(new Scan(bySku?.Barcode ?? code, ScanSource.Manual));
    }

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
                await ReceiveAsync(new Scan(result.Code!, ScanSource.Camera));
                break;
            case ScanStatus.PermissionDenied:
                CameraDenied = true;
                CameraProblem = "Suki Warehouse needs the camera to scan barcodes. Allow it in Settings, or type the barcode or SKU below.";
                break;
            case ScanStatus.Unavailable:
                CameraProblem = "The camera couldn't start. Type the barcode or SKU below.";
                break;
            case ScanStatus.Cancelled:
            default:
                break;
        }
    }

    [RelayCommand]
    private void OpenCameraSettings() => scanner.OpenAppSettings();

    /// <summary>A code from any source: its product joins the count with 1, or gets 1 more if it's there already.</summary>
    public Task ReceiveAsync(Scan scan)
    {
        if (IsSending)
        {
            return Task.CompletedTask;
        }

        Notice = null;
        Lookup = CountAsync(scan);
        return Lookup;
    }

    private async Task CountAsync(Scan scan)
    {
        var lookup = products.Find(scan.Code) is { Id: > 0 } cached
            ? ProductLookup.Found(cached)
            : await products.LookUpAsync(scan.Code, withId: true);

        if (lookup.Product is not { Id: > 0 } product)
        {
            ScanFailed = true;
            ScanMessage = lookup.Unknown
                ? "No product in Suki has that barcode. Nothing was added."
                : "Couldn't look that barcode up: no connection. Scan it again, or type its SKU.";
            feedback.Wrong();
            Flashed?.Invoke(this, ScanFlash.Wrong);
            await history.NotFoundAsync(scan, lookup);
            return;
        }

        var row = Lines.FirstOrDefault(l => l.Product.Id == product.Id);
        if (row is null)
        {
            row = new CountRow(product, Remove);
            row.PropertyChanged += OnRowChanged;
            Lines.Insert(0, row);
        }
        else
        {
            row.Qty++;
            Lines.Move(Lines.IndexOf(row), 0); // the latest on top, where the worker is looking
        }

        ScanFailed = false;
        ScanMessage = $"{product.Sku} ✓ {row.Qty} counted";
        feedback.Match();
        Flashed?.Invoke(this, ScanFlash.Match);
        Changed();
        await history.CountedAsync(scan, product, row.Qty);
    }

    /// <summary>Asks first, then posts the whole count with one key.</summary>
    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (!CanSubmit)
        {
            return;
        }

        var units = Lines.Sum(l => l.Qty);
        if (!await dialogs.ConfirmAsync(
            $"Submit the count of {Plural(Lines.Count, "product")}?",
            $"{Plural(units, "unit")} counted. Suki records any difference from what it has on hand.",
            "Submit",
            "Keep counting"))
        {
            return;
        }

        await SendAsync([.. Lines.Select(l => new CountLine(l.Product.Id, l.Qty))]);
    }

    /// <summary>Sends the count whose answer was lost again, with the same key.</summary>
    [RelayCommand]
    private Task RetryAsync() => _retry?.Invoke() ?? Task.CompletedTask;

    private async Task SendAsync(IReadOnlyList<CountLine> lines)
    {
        Error = null;
        Notice = null;
        RetryText = null;
        _retry = null;
        foreach (var row in Lines)
        {
            row.Problem = null;
        }

        IsSending = true;
        ActionResult<IReadOnlyList<CountMovement>> result;
        try
        {
            result = await stock.CountAsync(lines, $"the count of {Plural(lines.Count, "product")}");
        }
        finally
        {
            IsSending = false;
        }

        if (result.Succeeded)
        {
            Notice = Recorded(result.Value!);
            foreach (var row in Lines)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            Lines.Clear();
            ScanMessage = null;
            Changed();
            return;
        }

        var problem = result.Problem!;
        switch (problem.Class)
        {
            case ErrorClass.Transient:
                _retry = () => SendAsync(lines);
                RetryText = "Retry";
                Error = PickingText.NoConnection;
                return;
            case ErrorClass.Auth:
                return; // login first; the count keeps its key, and My pick lists offers it again
            case ErrorClass.Rejected when StockService.BelowReservedLines(problem) is { Count: > 0 } tooLow:
                // A manager resolves it (Suki D4): say which, and keep the count to correct or recount.
                foreach (var below in tooLow)
                {
                    if (Lines.FirstOrDefault(l => l.Product.Id == below.ProductId) is { } row)
                    {
                        row.Problem = $"{below.Reserved} reserved"
                            + (below.Orders.Count > 0 ? $" for {string.Join(", ", below.Orders)}" : "")
                            + $", more than the {below.Counted} counted.";
                    }
                }

                Error = tooLow.Count == 1
                    ? "Nothing was recorded: one count is below what orders have reserved. Recount it, or ask a manager to resolve it."
                    : $"Nothing was recorded: {tooLow.Count} counts are below what orders have reserved. Recount them, or ask a manager to resolve them.";
                return;
            case ErrorClass.Rejected when problem.Slug == "validation":
                Error = problem.Problem.FieldErrors("lines") is [var first, ..] ? first : problem.UserMessage;
                return;
            default:
                Error = problem.UserMessage;
                return;
        }
    }

    /// <summary>"Suki recorded 2 differences: RICE-101 +2, SUGAR-5 −1." from the movements it posted.</summary>
    private string Recorded(IReadOnlyList<CountMovement> movements)
    {
        var counted = Plural(Lines.Count, "product");
        if (movements.Count == 0)
        {
            return $"Counted {counted}. Every count matched what Suki had, so nothing changed.";
        }

        var named = movements.Select(m =>
        {
            var sku = Lines.FirstOrDefault(l => l.Product.Id == m.ProductId)?.Product.Sku ?? $"product {m.ProductId}";
            return $"{sku} {(m.Qty > 0 ? "+" : "−")}{Math.Abs(m.Qty).ToString(CultureInfo.InvariantCulture)}";
        });
        return $"Counted {counted}. Suki recorded {Plural(movements.Count, "difference")}: {string.Join(", ", named)}.";
    }

    private void Remove(CountRow row)
    {
        row.PropertyChanged -= OnRowChanged;
        Lines.Remove(row);
        Changed();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CountRow.Qty))
        {
            OnPropertyChanged(nameof(Totals));
        }
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(Totals));
    }

    private static string Plural(int count, string noun) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? noun : noun + "s");
}

/// <summary>One product in the count: what was counted, with a stepper, and Remove.</summary>
public sealed partial class CountRow : ObservableObject
{
    public CountRow(Product product, Action<CountRow> remove)
    {
        Product = product;
        Qty = 1;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public Product Product { get; }

    /// <summary>What is on the shelf, zero included (an empty bin is a count too).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description), nameof(CanDecrease))]
    public partial int Qty { get; set; }

    /// <summary>Why Suki refused this count (below reserved), until it changes or is sent again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description))]
    public partial string? Problem { get; set; }

    public bool CanDecrease => Qty > 0;

    public IRelayCommand RemoveCommand { get; }

    /// <summary>What a screen reader says for the row, with Suki's refusal if there is one.</summary>
    public string Description => $"{Product.Sku}, {Product.Name}, {Qty} counted" + (Problem is null ? "" : $". {Problem}");

    [RelayCommand]
    private void Increase() => Qty++;

    [RelayCommand]
    private void Decrease()
    {
        if (Qty > 0)
        {
            Qty--;
        }
    }

    partial void OnQtyChanged(int value)
    {
        if (value < 0)
        {
            Qty = 0;
            return;
        }

        Problem = null; // a changed count is a new question for Suki
    }
}
