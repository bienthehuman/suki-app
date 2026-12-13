using System.Net;
using Warehouse.ApiClient;
using Warehouse.ApiClient.Models;
using Warehouse.Core.Api;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Api;

/// <summary>The real pipeline from AddSukiApi and the generated client, against a stub Suki (docs/RELIABILITY.md).</summary>
public sealed class PipelineTests : IDisposable
{
    private const string PickedList = """{"data":{"id":10,"order_id":7,"order_number":"SO-2026-000123","lines":[]}}""";

    private readonly StubSuki _suki = new();

    public void Dispose() => _suki.Dispose();

    private static Task<Warehouse.ApiClient.PickLists.Item.Lines.Item.Pick.PickPostResponse?> Pick(SukiClient client, string? key) =>
        client.PickLists[10].Lines[3].Pick.PostAsync(
            new PickRequest { Barcode = "RICE-101", Qty = 6 },
            config =>
            {
                if (key is not null)
                {
                    config.Headers.Add(SukiApi.IdempotencyKeyHeader, key);
                }
            });

    [Fact]
    public async Task Sends_the_bearer_token_and_the_idempotency_key_on_the_request()
    {
        _suki.Tokens.Token = "device-token";
        _suki.Answer(HttpStatusCode.OK, PickedList);
        var (client, _) = _suki.Build();

        var picked = await Pick(client, "6f1c1f43-2d8b-4c3c-9d0e-6b2d1c6f7a10");

        var sent = Assert.Single(_suki.Sent);
        Assert.Equal("/api/v1/pick-lists/10/lines/3/pick", sent.Path);
        Assert.Equal("Bearer device-token", sent.Authorization);
        Assert.Equal("6f1c1f43-2d8b-4c3c-9d0e-6b2d1c6f7a10", sent.IdempotencyKey);
        Assert.Contains("\"qty\":6", sent.Body, StringComparison.Ordinal);
        Assert.Equal("SO-2026-000123", picked?.Data?.OrderNumber);
    }

    [Fact]
    public async Task Retries_a_keyed_post_with_the_same_key_and_body_until_it_succeeds()
    {
        _suki.Answer(HttpStatusCode.ServiceUnavailable).Fail(new HttpRequestException("reset")).Answer(HttpStatusCode.OK, PickedList);
        var (client, _) = _suki.Build();

        await Pick(client, "6f1c1f43-2d8b-4c3c-9d0e-6b2d1c6f7a10");

        Assert.Equal(3, _suki.Sent.Count);
        Assert.Single(_suki.Sent.Select(s => s.IdempotencyKey).Distinct());
        Assert.Single(_suki.Sent.Select(s => s.Body).Distinct());
        Assert.NotEqual("", _suki.Sent[2].Body);
    }

    [Fact]
    public async Task Sends_a_post_without_a_key_once_however_transient_the_failure()
    {
        _suki.Answer(HttpStatusCode.ServiceUnavailable);
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => Pick(client, key: null));

        Assert.Single(_suki.Sent);
        Assert.Equal(ErrorClass.Transient, e.Class);
    }

    [Fact]
    public async Task Gives_up_after_three_attempts_with_a_transient_error()
    {
        _suki.Fail(new HttpRequestException("no route to host"));
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => client.PickLists.GetAsync());

        Assert.Equal(3, _suki.Sent.Count);
        Assert.Equal(ErrorClass.Transient, e.Class);
        Assert.Null(e.Status);
        Assert.IsType<HttpRequestException>(e.InnerException);
    }

    [Fact]
    public async Task Retries_a_key_still_in_use_but_not_any_other_conflict()
    {
        _suki.Problem(409, "idempotency-key-in-use", "Still running.").Problem(409, "invalid-transition", "The order is cancelled.");
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => Pick(client, "6f1c1f43-2d8b-4c3c-9d0e-6b2d1c6f7a10"));

        Assert.Equal(2, _suki.Sent.Count);
        Assert.Equal(ErrorClass.Rejected, e.Class);
        Assert.Equal("invalid-transition", e.Slug);
        Assert.Equal("The order is cancelled.", e.UserMessage);
    }

    [Fact]
    public async Task Round_trips_a_problem_body_through_the_generated_client()
    {
        _suki.Problem(422, "validation", "Pick between 1 and 4.", """{"qty":["Pick between 1 and 4."]}""");
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => Pick(client, "6f1c1f43-2d8b-4c3c-9d0e-6b2d1c6f7a10"));

        Assert.Single(_suki.Sent);
        Assert.Equal(ErrorClass.Rejected, e.Class);
        Assert.Equal(422, e.Status);
        Assert.Equal("validation", e.Slug);
        Assert.Equal("Pick between 1 and 4.", e.Problem.Detail);
        Assert.Equal(["Pick between 1 and 4."], e.Problem.FieldErrors("qty"));
    }

    [Fact]
    public async Task Clears_the_token_on_401_and_does_not_retry()
    {
        _suki.Tokens.Token = "expired";
        _suki.Problem(401, "unauthenticated", "Log in to continue.");
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => client.PickLists.GetAsync());

        Assert.Single(_suki.Sent);
        Assert.Equal(ErrorClass.Auth, e.Class);
        Assert.Null(_suki.Tokens.Token);
    }

    [Fact]
    public async Task Treats_a_server_error_without_a_problem_body_as_a_bug()
    {
        _suki.Answer(HttpStatusCode.InternalServerError, "<html>oops</html>", "text/html");
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => client.PickLists.GetAsync());

        Assert.Single(_suki.Sent);
        Assert.Equal(ErrorClass.Bug, e.Class);
        Assert.Equal(500, e.Status);
        Assert.Null(e.Slug);
    }

    [Fact]
    public async Task Shows_the_error_id_on_a_bug_when_suki_sends_one()
    {
        _suki.Answer(HttpStatusCode.InternalServerError,
            """{"type":"https://suki.test/problems/server-error","status":500,"detail":"Server error","errors":{},"instance":"req-4f2a"}""",
            "application/problem+json");
        var (client, _) = _suki.Build();

        var e = await Assert.ThrowsAsync<ApiProblemException>(() => client.PickLists.GetAsync());

        Assert.Equal("Something went wrong on our side. Error ID req-4f2a.", e.UserMessage);
    }

    [Fact]
    public async Task Leaves_a_cancellation_by_the_caller_as_a_cancellation()
    {
        _suki.Answer(HttpStatusCode.OK, PickedList);
        var (client, _) = _suki.Build();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.PickLists.GetAsync(cancellationToken: cancelled.Token));
    }
}
