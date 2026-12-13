using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Warehouse.ApiClient;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;

namespace Warehouse.Core.Tests.Support;

/// <summary>What one attempt looked like on the wire.</summary>
public sealed record SentRequest(HttpMethod Method, string Path, string? Authorization, string? IdempotencyKey, string Body);

/// <summary>
/// Suki's side of the wire for pipeline tests: answers queued in order (the last one repeats),
/// every attempt recorded. The real pipeline from AddSukiApi runs on top, with no backoff delay.
/// </summary>
public sealed class StubSuki : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _answers = new();
    private Func<HttpResponseMessage>? _last;

    public List<SentRequest> Sent { get; } = [];

    public InMemoryTokenStore Tokens { get; } = new();

    public StubSuki Answer(Func<HttpResponseMessage> answer)
    {
        _answers.Enqueue(answer);
        return this;
    }

    public StubSuki Answer(HttpStatusCode status, string? json = null, string contentType = "application/json") =>
        Answer(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(json ?? "", Encoding.UTF8, contentType),
        });

    public StubSuki Problem(int status, string slug, string detail, string errors = "{}") =>
        Answer((HttpStatusCode)status,
            $$"""{"type":"https://suki.test/problems/{{slug}}","title":"T","status":{{status}},"detail":"{{detail}}","errors":{{errors}}}""",
            "application/problem+json");

    public StubSuki Fail(Exception exception) => Answer(() => throw exception);

    public (SukiClient Client, IHttpClientFactory Http) Build(Action<SukiApiOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ITokenStore>(Tokens);
        services.AddSingleton<IServerAddress>(new FixedServer(new Uri("https://suki.test")));
        services.AddSukiApi(o =>
        {
            o.RetryDelay = TimeSpan.Zero;
            configure?.Invoke(o);
        });
        services.AddHttpClient(SukiApi.ClientName).ConfigurePrimaryHttpMessageHandler(() => this);

        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<SukiClient>(), provider.GetRequiredService<IHttpClientFactory>());
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Sent.Add(new SentRequest(
            request.Method,
            request.RequestUri!.AbsolutePath,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues(SukiApi.IdempotencyKeyHeader, out var keys) ? keys.Single() : null,
            body));

        _last = _answers.Count > 0 ? _answers.Dequeue() : _last ?? throw new InvalidOperationException("No answer queued.");
        var response = _last();
        response.RequestMessage = request;

        return response;
    }

    private sealed record FixedServer(Uri Current) : IServerAddress;
}

public sealed class InMemoryTokenStore : ITokenStore
{
    public string? Token { get; set; }

    public Task<string?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);

    public Task SetAsync(string token, CancellationToken cancellationToken = default)
    {
        Token = token;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        Token = null;
        return Task.CompletedTask;
    }
}
