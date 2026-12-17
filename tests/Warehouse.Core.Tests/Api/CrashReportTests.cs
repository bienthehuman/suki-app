using System.Net;
using System.Text;
using Warehouse.ApiClient;
using Warehouse.Core.Api;
using Warehouse.Core.Tests.Support;

namespace Warehouse.Core.Tests.Api;

/// <summary>
/// Slice 2C.4: the error ID on a Bug, from Suki's request ID (Suki S2, D35), and the Bug sent to the crash
/// reports with it (W14), so the phone's report finds the request in Suki's log.
/// </summary>
public sealed class CrashReportTests : IDisposable
{
    private const string Id = "019b2a4e-7c1d-7f3a-9b2e-5d8c4f1a6e20";

    private readonly StubSuki _suki = new();

    public void Dispose() => _suki.Dispose();

    private StubSuki Answer(HttpStatusCode status, string body, string? requestId = Id) =>
        _suki.Answer(() =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/problem+json") };
            if (requestId is not null)
            {
                response.Headers.Add(ProblemDetailsHandler.RequestIdHeader, requestId);
            }

            return response;
        });

    private static string ServerError(string? instance = "urn:uuid:" + Id) =>
        $$"""{"type":"https://suki.test/problems/server-error","title":"Server error","status":500,"detail":"Something went wrong on our side.","errors":{}{{(instance is null ? "" : $",\"instance\":\"{instance}\"")}}}""";

    private async Task<ApiProblemException> ClaimAsync()
    {
        var (client, _) = _suki.Build();
        return await Assert.ThrowsAsync<ApiProblemException>(() =>
            client.PickLists[5].Claim.PostAsync(config => config.Headers.Add(SukiApi.IdempotencyKeyHeader, Guid.NewGuid().ToString())));
    }

    [Fact]
    public async Task A_server_error_shows_the_uuid_from_instance_as_its_error_id()
    {
        Answer(HttpStatusCode.InternalServerError, ServerError());

        var e = await ClaimAsync();

        Assert.Equal(ErrorClass.Bug, e.Class);
        Assert.Equal(Id, e.Problem.ErrorId);
        Assert.Equal($"Something went wrong on our side. Error ID {Id}.", e.UserMessage);
    }

    [Fact]
    public async Task A_bug_with_no_instance_takes_the_request_id_header()
    {
        // 422 idempotency-key-reused is a Bug (the app sent a changed body with an old key), and a 4xx has no instance.
        Answer((HttpStatusCode)422, """{"type":"https://suki.test/problems/idempotency-key-reused","title":"T","status":422,"detail":"Reused.","errors":{}}""");

        var e = await ClaimAsync();

        Assert.Equal(ErrorClass.Bug, e.Class);
        Assert.Equal(Id, e.Problem.ErrorId);
    }

    [Fact]
    public async Task A_bug_from_a_proxy_with_no_problem_body_still_has_the_header()
    {
        _suki.Answer(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("<html>Bad gateway</html>", Encoding.UTF8, "text/html") };
            response.Headers.Add(ProblemDetailsHandler.RequestIdHeader, Id);
            return response;
        });

        var e = await ClaimAsync();

        Assert.Equal(Id, e.Problem.ErrorId);
    }

    [Fact]
    public async Task A_bug_with_no_id_at_all_says_so_plainly()
    {
        Answer(HttpStatusCode.InternalServerError, ServerError(instance: null), requestId: null);

        var e = await ClaimAsync();

        Assert.Null(e.Problem.ErrorId);
        Assert.Equal("Something went wrong on our side.", e.UserMessage);
    }

    [Fact]
    public async Task A_bug_is_reported_once_with_its_method_and_path()
    {
        Answer(HttpStatusCode.InternalServerError, ServerError());

        var e = await ClaimAsync();

        var (bug, method, path) = Assert.Single(_suki.CrashReports.Bugs);
        Assert.Same(e, bug);
        Assert.Equal("POST", method);
        Assert.Equal("/api/v1/pick-lists/5/claim", path);
    }

    [Fact]
    public async Task Refusals_session_ends_and_lost_connections_arent_bugs_and_arent_reported()
    {
        _suki.Problem(409, "already-claimed", "Wes is picking this list.")
            .Problem(401, "unauthenticated", "Log in to continue.")
            .Fail(new HttpRequestException("reset")).Fail(new HttpRequestException("reset")).Fail(new HttpRequestException("reset")).Fail(new HttpRequestException("reset"));

        Assert.Equal(ErrorClass.Rejected, (await ClaimAsync()).Class);
        Assert.Equal(ErrorClass.Auth, (await ClaimAsync()).Class);
        Assert.Equal(ErrorClass.Transient, (await ClaimAsync()).Class);
        Assert.Empty(_suki.CrashReports.Bugs);
    }

    [Theory]
    [InlineData("/api/v1/pick-lists/5/claim", "/api/v1/pick-lists/{id}/claim")]
    [InlineData("/api/v1/pick-lists/5/lines/52/pick", "/api/v1/pick-lists/{id}/lines/{id}/pick")]
    [InlineData("/api/v1/products/by-barcode/4800000205", "/api/v1/products/by-barcode/{id}")]
    [InlineData("/api/v1/products/by-barcode/RICE-101", "/api/v1/products/by-barcode/{id}")]
    [InlineData("/api/v1/stock-counts", "/api/v1/stock-counts")]
    [InlineData("/api/v1/me", "/api/v1/me")]
    public void A_report_groups_by_route_not_by_record(string path, string route) =>
        Assert.Equal(route, BugReport.Route(path));

    [Fact]
    public async Task A_report_title_says_what_failed_and_where()
    {
        Answer(HttpStatusCode.InternalServerError, ServerError());

        var e = await ClaimAsync();

        Assert.Equal("500 server-error on POST /api/v1/pick-lists/{id}/claim", BugReport.Title(e, "POST", "/api/v1/pick-lists/5/claim"));
    }

    [Theory]
    [InlineData("urn:uuid:" + Id, null, Id)]
    [InlineData("URN:UUID:" + Id, null, Id)]
    [InlineData(null, Id, Id)]
    [InlineData("urn:uuid:", Id, Id)]
    [InlineData("/requests/7", null, "/requests/7")]
    [InlineData(null, null, null)]
    public void The_error_id_reads_instance_first_then_the_header(string? instance, string? header, string? expected) =>
        Assert.Equal(expected, new ApiProblem(500, null, null, null, null, instance, header).ErrorId);
}
