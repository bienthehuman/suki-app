using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Warehouse.Core.Scanning;

namespace Warehouse.Core.ViewModels.Scanning;

/// <summary>
/// Scan history (FLOWS.md › Screens): the shift's scans on this device, newest first, with what came of each.
/// It is local only: wiped on sign-out, and never sent to Suki (the picks themselves carry their source, S4).
/// </summary>
public sealed partial class ScanHistoryViewModel(ScanHistory history, TimeProvider time) : ObservableObject
{
    public ObservableCollection<ScanRow> Scans { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; set; }

    public bool IsEmpty => !IsLoading && Scans.Count == 0;

    /// <summary>"12 scans this shift, 2 wrong items."</summary>
    [ObservableProperty]
    public partial string? Summary { get; set; }

    [RelayCommand]
    private async Task AppearAsync(CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            var all = await history.ListAsync(cancellationToken);
            var zone = time.LocalTimeZone;
            Scans.Clear();
            foreach (var scan in all)
            {
                Scans.Add(new ScanRow(scan, TimeZoneInfo.ConvertTime(scan.At, zone)));
            }

            var scans = all.Count(s => s.Outcome != ScanOutcome.Dropped);
            var wrong = all.Count(s => s.Outcome is ScanOutcome.WrongItem or ScanOutcome.NotOnList or ScanOutcome.NotFound);
            Summary = scans == 0 ? null : $"{Plural(scans, "scan")} this shift, {Plural(wrong, "wrong item")}.";
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    private static string Plural(int count, string noun) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? noun : noun + "s");
}

/// <summary>One scan as the list shows it: the time, the code and how it came, and what came of it.</summary>
public sealed class ScanRow(ScanRecord scan, DateTimeOffset localTime)
{
    public ScanRecord Scan { get; } = scan;

    public string Time { get; } = localTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    public string Text => Scan.Text;

    /// <summary>"4800016000101 · scanner", or nothing for a note that isn't a scan.</summary>
    public string? Detail => Scan.Outcome == ScanOutcome.Dropped ? null : $"{Scan.Code} · {How(Scan.Source)}";

    public bool IsMatch => Scan.Outcome is ScanOutcome.Matched or ScanOutcome.Counted;

    /// <summary>A wrong item, a line already picked, or a dropped action: shown in the warning colours.</summary>
    public bool IsProblem => !IsMatch;

    public string Description => $"{Time}, {Text}" + (Detail is null ? "" : $", {Detail}");

    private static string How(ScanSource? source) => source switch
    {
        ScanSource.Camera => "camera",
        ScanSource.Wedge => "scanner",
        ScanSource.Manual => "typed",
        _ => "",
    };
}
