using System.Net;
using Warehouse.Core.PickLists;
using Warehouse.Core.Tests.Support;
using Warehouse.Core.ViewModels.Lists;
using static Warehouse.Core.Tests.Support.SukiJson;

namespace Warehouse.Core.Tests.PickLists;

/// <summary>Slice 1.1: the Mine and Unassigned tabs, their states, and claiming.</summary>
public sealed class MyPickListsTests
{
    [Fact]
    public async Task Mine_shows_my_open_lists_with_what_is_left_to_pick()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Me)
            .Answer(HttpStatusCode.OK, Page(null, List(1, "SO-2026-000101", 7, "Wes", picked: 2, orderStatus: "picking"), List(2, "SO-2026-000102", 7, "Wes")))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();

        await screen.AppearCommand.ExecuteAsync(null);

        Assert.Equal("assigned=me&limit=25&status=open", Query(app.Suki.Sent[1]));
        Assert.Equal(["SO-2026-000101", "SO-2026-000102"], screen.Mine.Items.Select(i => i.List.OrderNumber));
        var first = screen.Mine.Items[0].List;
        Assert.Equal("2 lines · 6 units", first.Contents);
        Assert.Equal("2 of 6 picked", first.Progress);
        Assert.True(first.Started);
        Assert.False(screen.Mine.Items[0].CanClaim);
        Assert.Equal("Signed in as Wes Warehouse", screen.SignedInAs);
        Assert.True(screen.Mine.ShowList);
        Assert.False(screen.Mine.IsEmpty);
    }

    [Fact]
    public async Task The_first_load_shows_skeleton_rows_then_the_lists()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, Page(null, List(1, "SO-1", 7, "Wes"))).BuildApp();
        var tab = app.Get<MyPickListsViewModel>().Mine;
        var skeleton = new List<bool>();
        tab.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(tab.ShowSkeleton))
            {
                skeleton.Add(tab.ShowSkeleton);
            }
        };

        await tab.RefreshAsync();

        Assert.True(skeleton.First());
        Assert.False(tab.ShowSkeleton);
    }

    [Fact]
    public async Task An_empty_tab_says_what_belongs_there_and_how_to_fill_it()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, Page(null)).BuildApp();
        var tab = app.Get<MyPickListsViewModel>().Mine;

        await tab.RefreshAsync();

        Assert.True(tab.IsEmpty);
        Assert.Equal("No pick lists assigned to you. Claim one from Unassigned.", tab.EmptyText);
        Assert.False(tab.HasError);
    }

    [Fact]
    public async Task No_connection_on_the_first_load_shows_an_error_with_retry_not_an_empty_tab()
    {
        var app = new StubSuki().Answer(HttpStatusCode.ServiceUnavailable).BuildApp();
        var tab = app.Get<MyPickListsViewModel>().Mine;

        await tab.RefreshAsync();

        Assert.Equal(3, app.Suki.Sent.Count); // a GET is retried by the pipeline first
        Assert.StartsWith("No connection.", tab.Error, StringComparison.Ordinal);
        Assert.False(tab.IsEmpty);
        Assert.False(tab.IsStale);
        Assert.Equal(tab.Error, tab.BlockingError);
        Assert.Null(tab.StaleError);
    }

    [Fact]
    public async Task A_failed_refresh_keeps_the_last_good_lists_marked_not_current()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page(null, List(1, "SO-1", 7, "Wes")))
            .Answer(HttpStatusCode.ServiceUnavailable)
            .BuildApp();
        var tab = app.Get<MyPickListsViewModel>().Mine;

        await tab.RefreshAsync();
        await tab.RefreshAsync();

        Assert.Single(tab.Items);
        Assert.True(tab.IsStale);
        Assert.NotNull(tab.StaleError);
        Assert.Null(tab.BlockingError);
    }

    [Fact]
    public async Task Pull_to_refresh_fetches_again_and_clears_the_spinner()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page(null))
            .Answer(HttpStatusCode.OK, Page(null, List(1, "SO-1", 7, "Wes")))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.Mine.RefreshAsync();
        screen.Mine.IsRefreshing = true;

        await screen.RefreshCommand.ExecuteAsync(null);

        Assert.Single(screen.Mine.Items);
        Assert.False(screen.Mine.IsRefreshing);
    }

    [Fact]
    public async Task Scrolling_to_the_end_loads_the_next_page_by_cursor()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page("c2", List(1, "SO-1", 7, "Wes")))
            .Answer(HttpStatusCode.OK, Page(null, List(2, "SO-2", 7, "Wes")))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.Mine.RefreshAsync();
        Assert.True(screen.Mine.HasMore);

        await screen.LoadMoreCommand.ExecuteAsync(null);

        Assert.Contains("cursor=c2", Query(app.Suki.Sent[1]), StringComparison.Ordinal);
        Assert.Equal(["SO-1", "SO-2"], screen.Mine.Items.Select(i => i.List.OrderNumber));
        Assert.False(screen.Mine.HasMore);
    }

    [Fact]
    public async Task Unassigned_shows_open_lists_nobody_has_with_a_claim_button()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3"))).BuildApp();
        var screen = app.Get<MyPickListsViewModel>();

        await screen.ShowUnassignedCommand.ExecuteAsync(null);

        Assert.True(screen.IsUnassignedSelected);
        Assert.Equal("assigned=none&limit=25&status=open", Query(app.Suki.Sent.Single()));
        Assert.True(screen.Unassigned.Items.Single().CanClaim);
        Assert.Equal("Not started", screen.Unassigned.Items.Single().List.Progress);
    }

    [Fact]
    public async Task Claiming_takes_the_list_with_a_key_and_shows_it_in_Mine()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3")))
            .Answer(HttpStatusCode.OK, One(List(3, "SO-3", 7, "Wes")))
            .Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3", 7, "Wes")))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.ShowUnassignedCommand.ExecuteAsync(null);

        await screen.Unassigned.Items.Single().ClaimCommand.ExecuteAsync(null);

        var claim = app.Suki.Sent[1];
        Assert.Equal((HttpMethod.Post, "/api/v1/pick-lists/3/claim"), (claim.Method, claim.Path));
        Assert.NotNull(claim.IdempotencyKey);
        Assert.Equal("SO-3 is yours. It's in Mine.", screen.Notice);
        Assert.True(screen.IsMineSelected);
        Assert.Equal("assigned=me&limit=25&status=open", Query(app.Suki.Sent[2]));
        Assert.Empty(screen.Unassigned.Items);
        Assert.Single(screen.Mine.Items);
    }

    [Fact]
    public async Task Losing_the_race_for_a_list_says_so_and_refreshes_without_retrying()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3")))
            .Problem(409, "already-claimed", "Someone else has this pick list.")
            .Answer(HttpStatusCode.OK, Page(null))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.ShowUnassignedCommand.ExecuteAsync(null);

        await screen.Unassigned.Items.Single().ClaimCommand.ExecuteAsync(null);

        Assert.Equal("Someone else claimed SO-3 first.", screen.ClaimError);
        Assert.Null(screen.PendingClaim);
        Assert.Single(app.Suki.Sent, s => s.Method == HttpMethod.Post);
        Assert.True(screen.Unassigned.IsEmpty);
        Assert.True(screen.IsUnassignedSelected);
    }

    [Fact]
    public async Task Retry_after_a_dropped_claim_sends_the_same_key_so_it_cannot_claim_twice()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3")))
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.ServiceUnavailable)
            .Answer(HttpStatusCode.OK, One(List(3, "SO-3", 7, "Wes")))
            .Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3", 7, "Wes")))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.ShowUnassignedCommand.ExecuteAsync(null);

        await screen.Unassigned.Items.Single().ClaimCommand.ExecuteAsync(null);
        Assert.StartsWith("No connection. Tap Retry to claim SO-3", screen.ClaimError, StringComparison.Ordinal);
        Assert.Equal("Retry", screen.ClaimRetryText);

        await screen.RetryClaimCommand.ExecuteAsync(null);

        var keys = app.Suki.Sent.Where(s => s.Method == HttpMethod.Post).Select(s => s.IdempotencyKey).ToList();
        Assert.Equal(4, keys.Count); // three automatic attempts, then Retry
        Assert.Single(keys.Distinct());
        Assert.Null(screen.PendingClaim);
        Assert.Equal("SO-3 is yours. It's in Mine.", screen.Notice);
    }

    [Fact]
    public async Task A_list_that_is_gone_when_claimed_says_so()
    {
        var app = new StubSuki()
            .Answer(HttpStatusCode.OK, Page(null, List(3, "SO-3")))
            .Problem(404, "not-found", "Not found.")
            .Answer(HttpStatusCode.OK, Page(null))
            .BuildApp();
        var screen = app.Get<MyPickListsViewModel>();
        await screen.ShowUnassignedCommand.ExecuteAsync(null);

        await screen.Unassigned.Items.Single().ClaimCommand.ExecuteAsync(null);

        Assert.Equal("SO-3 is no longer available to you.", screen.ClaimError);
    }

    [Fact]
    public async Task Each_visit_to_a_tab_fetches_it_again()
    {
        var app = new StubSuki().Answer(HttpStatusCode.OK, Page(null)).BuildApp();
        var screen = app.Get<MyPickListsViewModel>();

        await screen.ShowUnassignedCommand.ExecuteAsync(null);
        await screen.ShowMineCommand.ExecuteAsync(null);
        await screen.ShowUnassignedCommand.ExecuteAsync(null);

        Assert.Equal(3, app.Suki.Sent.Count);
        Assert.Equal(PickListFilter.Unassigned, screen.Current.Filter);
    }

    private static string Query(SentRequest sent) => sent.Query.TrimStart('?');
}
