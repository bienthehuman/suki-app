using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Polly;
using Polly.Timeout;
using Warehouse.ApiClient;
using Warehouse.Core.Auth;

namespace Warehouse.Core.Api;

/// <summary>
/// The HTTP pipeline to Suki (docs/RELIABILITY.md), outermost first: problem details, auth, resilience
/// (total timeout, retries, per-attempt timeout), then the whole answer read inside each attempt. Kiota's
/// own handlers aren't used.
/// </summary>
public static class SukiApi
{
    public const string ClientName = "suki";
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>Needs an <see cref="ITokenStore"/> and an <see cref="IServerAddress"/> registered too.</summary>
    public static IServiceCollection AddSukiApi(this IServiceCollection services, Action<SukiApiOptions>? configure = null)
    {
        services.AddOptions<SukiApiOptions>().Configure(o => configure?.Invoke(o));
        services.AddTransient<ProblemDetailsHandler>();
        services.AddTransient<AuthHandler>();
        services.AddTransient<WholeAnswerHandler>();
        services.TryAddSingleton<ISessionExpiry, NoSessionExpiry>();
        services.TryAddSingleton<ICrashReports, NoCrashReports>();

        var http = services.AddHttpClient(ClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .AddHttpMessageHandler<ProblemDetailsHandler>()
            .AddHttpMessageHandler<AuthHandler>();
        http.AddResilienceHandler(ClientName, (pipeline, context) =>
            {
                var options = context.ServiceProvider.GetRequiredService<IOptions<SukiApiOptions>>().Value;
                pipeline
                    .AddTimeout(options.TotalTimeout)
                    .AddRetry(new HttpRetryStrategyOptions
                    {
                        MaxRetryAttempts = options.MaxAttempts - 1,
                        BackoffType = DelayBackoffType.Exponential,
                        UseJitter = true,
                        Delay = options.RetryDelay,
                        ShouldRetryAfterHeader = true,
                        ShouldHandle = args => ShouldRetryAsync(args.Outcome, args.Context, options),
                    })
                    .AddTimeout(options.AttemptTimeout);
            });
        http.AddHttpMessageHandler<WholeAnswerHandler>(); // inside each attempt

        services.AddTransient(sp =>
        {
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);
            var adapter = new HttpClientRequestAdapter(new AnonymousAuthenticationProvider(), httpClient: http)
            {
                BaseUrl = ApiBase(sp.GetRequiredService<IServerAddress>().Current),
            };

            return new SukiClient(adapter);
        });
        services.AddTransient<Func<SukiClient>>(sp => () => sp.GetRequiredService<SukiClient>());

        return services;
    }

    /// <summary>A GET, or a request with an Idempotency-Key, is safe to send again (Suki replays it).</summary>
    public static bool IsSafeToRepeat(HttpRequestMessage request) =>
        request.Method == HttpMethod.Get
        || request.Method == HttpMethod.Head
        || request.Headers.Contains(IdempotencyKeyHeader);

    private static async ValueTask<bool> ShouldRetryAsync(Outcome<HttpResponseMessage> outcome, ResilienceContext context, SukiApiOptions options)
    {
        var request = outcome.Result?.RequestMessage ?? context.GetRequestMessage();
        if (request is null || !IsSafeToRepeat(request))
        {
            return false;
        }

        if (outcome.Exception is { } exception)
        {
            return exception is HttpRequestException or TimeoutRejectedException;
        }

        var response = outcome.Result!;
        if (response.IsSuccessStatusCode)
        {
            return false;
        }

        // Waiting longer than this would run out the total timeout and lose Suki's answer: show Retry now.
        if (RetryAfter(response) > options.LongestRetryAfter)
        {
            return false;
        }

        // The slug matters (409 idempotency-key-in-use is Transient, other 409s aren't). Buffered,
        // so ProblemDetailsHandler can read the body again if this is the last attempt.
        await response.Content.LoadIntoBufferAsync(context.CancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(context.CancellationToken).ConfigureAwait(false);
        var problem = ApiProblem.Parse((int)response.StatusCode, response.Content.Headers.ContentType, body);

        return ApiErrorClassifier.Classify((int)response.StatusCode, problem.Slug) == ErrorClass.Transient;
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date - DateTimeOffset.UtcNow,
        _ => null,
    };

    private static string ApiBase(Uri server) => server.ToString().TrimEnd('/') + "/api/v1";
}
