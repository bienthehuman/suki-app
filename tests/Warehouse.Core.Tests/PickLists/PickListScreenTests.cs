using System.Net;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Lists;
using Warehouse.Core.ViewModels.Picking;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>Slice 1.2: opening a list, its lines and states, and keeping the display on.</summary>
public sealed class PickListScreenTests
{
    [Fact]
    public async Task Tapping_a_list_in_Mine_opens_it_and_Unassigned_lists_open_nothing()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Me)
            .Answer(HttpStatusCode.OK, Page(null, List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.OK, Page(null, List(6, "SO-6")))
            .BuildApp();
        var lists = app.Get<MyPickListsViewModel>();
        await lists.AppearCommand.ExecuteAsync(null);

        await lists.Mine.Items[0].OpenCommand.ExecuteAsync(null);
        await lists.ShowUnassignedCommand.ExecuteAsync(null);
        await lists.Unassigned.Items[0].OpenCommand.ExecuteAsync(null);

        Assert.Equal(["pick?id=5"], app.Navigator.Routes);
        Assert.True(lists.Mine.Items[0].CanOpen);
        Assert.False(lists.Unassigned.Items[0].CanOpen);
        Assert.Equal("Open SO-5, 2 lines · 6 units, Not started", lists.Mine.Items[0].RowDescription);
    }

    [Fact]
    public async Task The_list_shows_each_line_with_picked_over_to_pick_and_opens_the_line_tapped()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 3, qty: 4, picked: 4, orderStatus: "picking"))).BuildApp();
        var screen = Open(app, 5);

        await screen.AppearCommand.ExecuteAsync(null);

        Assert.Equal("/api/v1/pick-lists/5", app.Suki.Sent[0].Path);
        Assert.Equal("SO-5", screen.Title);
        Assert.Equal("1 of 3 lines picked", screen.Progress);
        Assert.Equal(["4 / 4", "0 / 4", "0 / 4"], screen.Lines.Select(l => l.Line.Count));
        Assert.Equal(["Picked", "To pick", "To pick"], screen.Lines.Select(l => l.Line.Status));
        Assert.Equal("SKU-2, Item 2, 0 of 4 picked", screen.Lines[1].Description);
        Assert.Null(screen.AllPickedText);

        await screen.Lines[1].OpenCommand.ExecuteAsync(null);

        Assert.Equal(["line?id=5&line=52"], app.Navigator.Routes);
    }

    [Fact]
    public async Task The_display_stays_on_while_a_list_or_its_line_is_open_and_is_let_go_after()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes"))).BuildApp();
        var list = Open(app, 5);
        var line = app.Get<PickLineViewModel>();
        line.ListId = 5;
        line.LineId = 51;

        await list.AppearCommand.ExecuteAsync(null);
        Assert.True(app.Screen.IsOn);

        // Opening a line: Shell may show the line before it hides the list. The display never goes off.
        await line.AppearCommand.ExecuteAsync(null);
        list.DisappearCommand.Execute(null);
        Assert.True(app.Screen.IsOn);

        // Back to the list, then back to my pick lists.
        await list.AppearCommand.ExecuteAsync(null);
        line.DisappearCommand.Execute(null);
        list.DisappearCommand.Execute(null);

        Assert.False(app.Screen.IsOn);
        Assert.Equal([true, false], app.Screen.Changes);
    }

    [Fact]
    public void Keep_awake_counts_holds_and_a_hold_released_twice_counts_once()
    {
        var screen = new RecordingScreenAwake();
        var awake = new KeepAwake(screen);

        var first = awake.Hold();
        var second = awake.Hold();
        first.Dispose();
        first.Dispose();
        Assert.True(awake.IsOn);

        second.Dispose();
        Assert.False(awake.IsOn);
        Assert.Equal([true, false], screen.Changes);
    }

    [Fact]
    public async Task Every_line_picked_says_so()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes", lines: 1, qty: 2, picked: 2, orderStatus: "picking"))).BuildApp();
        var screen = Open(app, 5);

        await screen.AppearCommand.ExecuteAsync(null);

        Assert.True(screen.AllPicked);
        Assert.Equal("Every line is picked. Pack the order when it's boxed.", screen.AllPickedText);
        Assert.True(screen.CanPack);
    }

    [Theory]
    [InlineData(403)]
    [InlineData(404)]
    public async Task A_list_reassigned_or_cancelled_says_so_and_offers_the_way_back(int status)
    {
        var app = new StubSuki().Problem(status, status == 403 ? "forbidden" : "not-found", "No.").BuildApp();
        var screen = Open(app, 5);

        await screen.AppearCommand.ExecuteAsync(null);

        Assert.Equal("This list was reassigned or cancelled.", screen.Gone);
        Assert.False(screen.ShowLines);
        Assert.Single(app.Suki.Sent); // Gone isn't retried

        await screen.BackToListsCommand.ExecuteAsync(null);
        Assert.Equal([Routes.Lists], app.Navigator.Routes);
    }

    [Fact]
    public async Task A_failed_refresh_keeps_the_lines_on_screen_marked_not_current()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, One(List(5, "SO-5", 7, "Wes")))
            .Answer(HttpStatusCode.ServiceUnavailable)
            .BuildApp();
        var screen = Open(app, 5);
        await screen.AppearCommand.ExecuteAsync(null);

        await screen.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(2, screen.Lines.Count);
        Assert.True(screen.IsStale);
        Assert.Equal("No connection. Pull down or tap Retry to load the list again.", screen.StaleError);
        Assert.Null(screen.BlockingError);
    }

    [Fact]
    public async Task No_connection_on_the_first_load_shows_the_error_in_place_of_the_lines()
    {
        var app = new StubSuki().Answer(HttpStatusCode.ServiceUnavailable).BuildApp();
        var screen = Open(app, 5);

        await screen.AppearCommand.ExecuteAsync(null);

        Assert.Equal(3, app.Suki.Sent.Count); // a GET is retried by the pipeline first
        Assert.False(screen.IsStale);
        Assert.StartsWith("No connection.", screen.BlockingError, StringComparison.Ordinal);
        Assert.False(screen.ShowSkeleton);
    }

    private static PickListViewModel Open(StubSuki.App app, int listId)
    {
        var screen = app.Get<PickListViewModel>();
        screen.ListId = listId;
        return screen;
    }
}
