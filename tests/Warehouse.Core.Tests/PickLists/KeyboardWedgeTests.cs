using Warehouse.Core.Scanning;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>Slice 2B.2: telling a scanner's burst of keys from a person typing (FLOWS.md › Scanning sources).</summary>
public sealed class KeyboardWedgeTests
{
    private readonly Clock _clock = new();
    private readonly List<Scan> _scans = [];
    private readonly KeyboardWedge _wedge;

    public KeyboardWedgeTests()
    {
        _wedge = new KeyboardWedge(_clock);
        _wedge.Listen(Take);
    }

    [Fact]
    public void Characters_a_few_milliseconds_apart_ending_in_Enter_are_a_scan()
    {
        Type("4900000001", gapMs: 8);

        Assert.True(_wedge.Enter());
        Assert.Equal([new Scan("4900000001", ScanSource.Wedge)], _scans);
    }

    [Fact]
    public void Typing_slower_than_50_ms_a_character_is_not_a_scan_and_Enter_goes_through()
    {
        Type("4900000001", gapMs: 90);

        Assert.False(_wedge.Enter());
        Assert.Empty(_scans);
    }

    [Fact]
    public void A_pause_before_Enter_means_a_person_pressed_it()
    {
        Type("4900000001", gapMs: 8);
        _clock.Advance(200);

        Assert.False(_wedge.Enter());
        Assert.Empty(_scans);
    }

    [Fact]
    public void Keys_typed_before_a_scan_are_not_part_of_it()
    {
        Type("12", gapMs: 300);
        _clock.Advance(300);
        Type("4900000001", gapMs: 5);

        Assert.True(_wedge.Enter());
        Assert.Equal("4900000001", Assert.Single(_scans).Code);
    }

    [Fact]
    public void A_short_burst_is_keys_pressed_together_not_a_label()
    {
        Type("ab", gapMs: 5);

        Assert.False(_wedge.Enter());
        Assert.Empty(_scans);
    }

    [Fact]
    public void Control_characters_are_ignored()
    {
        Type("4900\t000001", gapMs: 5);

        Assert.True(_wedge.Enter());
        Assert.Equal("4900000001", Assert.Single(_scans).Code);
    }

    [Fact]
    public void Only_the_screen_on_top_gets_the_scan_and_the_one_under_it_has_them_back_when_it_closes()
    {
        var wedge = new KeyboardWedge(_clock);
        var got = new List<string>();
        using var list = wedge.Listen(s => Add(got, "list"));
        var line = wedge.Listen(s => Add(got, "line"));

        Scan(wedge);
        line.Dispose();
        Scan(wedge);

        Assert.Equal(["line", "list"], got);
    }

    [Fact]
    public void With_no_screen_listening_Enter_goes_through()
    {
        var wedge = new KeyboardWedge(_clock);
        foreach (var c in "4900000001")
        {
            wedge.Key(c);
        }

        Assert.False(wedge.Enter());
    }

    private void Scan(KeyboardWedge wedge)
    {
        foreach (var c in "4900000001")
        {
            _clock.Advance(5);
            wedge.Key(c);
        }

        Assert.True(wedge.Enter());
    }

    private static Task Add(List<string> got, string who)
    {
        got.Add(who);
        return Task.CompletedTask;
    }

    private void Type(string text, int gapMs)
    {
        foreach (var c in text)
        {
            _clock.Advance(gapMs);
            _wedge.Key(c);
        }

        _clock.Advance(3);
    }

    private Task Take(Scan scan)
    {
        _scans.Add(scan);
        return Task.CompletedTask;
    }

    /// <summary>Time that moves only when told: GetElapsedTime reads these timestamps.</summary>
    private sealed class Clock : TimeProvider
    {
        private long _ticks = 1_000_000;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(int milliseconds) => _ticks += TimeSpan.FromMilliseconds(milliseconds).Ticks;
    }
}
