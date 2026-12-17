using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Warehouse.ApiClient;
using Warehouse.Core.Actions;
using Warehouse.Core.Api;
using Warehouse.Core.Auth;
using Warehouse.Core.Navigation;
using Warehouse.Core.Platform;
using Warehouse.Core.Scanning;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Tests.Support;

/// <summary>What one attempt looked like on the wire.</summary>
public sealed record SentRequest(HttpMethod Method, string Path, string? Authorization, string? IdempotencyKey, string Body, string Query = "");

/// <summary>
/// Suki's side of the wire for pipeline tests: answers queued in order (the last one repeats),
/// every attempt recorded. The real pipeline from AddSukiApi runs on top, with no backoff delay.
/// Product requests (the product cache, 2B.3) are answered apart, from <see cref="Catalogue"/>, and
/// recorded in <see cref="ProductRequests"/>: they happen in the background, so they don't take queued answers.
/// </summary>
public sealed class StubSuki : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _answers = new();
    private Func<HttpResponseMessage>? _last;

    public List<SentRequest> Sent { get; } = [];

    /// <summary>Suki's products. <c>GET /products</c> pages them two at a time; by-barcode finds one, or 404s.</summary>
    public List<(string Barcode, string Sku, string Name)> Catalogue { get; } = [];

    /// <summary>Paths and queries of the product requests, in order.</summary>
    public List<string> ProductRequests { get; } = [];

    /// <summary>When set, every product request fails like a dropped connection.</summary>
    public bool ProductsOffline { get; set; }

    public InMemoryTokenStore Tokens { get; } = new();

    /// <summary>The Bugs Core reported (W14).</summary>
    public RecordingCrashReports CrashReports { get; } = new();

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
        services.AddSingleton<ICrashReports>(CrashReports);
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
        if (request.RequestUri!.AbsolutePath.StartsWith("/api/v1/products", StringComparison.Ordinal))
        {
            return AnswerProducts(request);
        }

        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Sent.Add(new SentRequest(
            request.Method,
            request.RequestUri!.AbsolutePath,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues(SukiApi.IdempotencyKeyHeader, out var keys) ? keys.Single() : null,
            body,
            Uri.UnescapeDataString(request.RequestUri.Query)));

        _last = _answers.Count > 0 ? _answers.Dequeue() : _last ?? throw new InvalidOperationException("No answer queued.");
        var response = _last();
        response.RequestMessage = request;

        return response;
    }

    private HttpResponseMessage AnswerProducts(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        lock (ProductRequests)
        {
            ProductRequests.Add(uri.AbsolutePath + Uri.UnescapeDataString(uri.Query));
        }

        if (ProductsOffline)
        {
            throw new HttpRequestException("offline");
        }

        const string byBarcode = "/api/v1/products/by-barcode/";
        if (uri.AbsolutePath.StartsWith(byBarcode, StringComparison.Ordinal))
        {
            var code = Uri.UnescapeDataString(uri.AbsolutePath[byBarcode.Length..]);
            var found = Catalogue.Where(p => p.Barcode == code).Select(ProductJson).FirstOrDefault();
            return found is null
                ? Reply(request, HttpStatusCode.NotFound, """{"type":"https://suki.test/problems/not-found","title":"Not found","status":404,"detail":"No such product."}""", "application/problem+json")
                : Reply(request, HttpStatusCode.OK, "{\"data\":" + found + "}");
        }

        var cursor = System.Web.HttpUtility.ParseQueryString(uri.Query)["cursor"];
        var from = int.TryParse(cursor, out var at) ? at : 0;
        var page = Catalogue.Skip(from).Take(2).Select(ProductJson);
        var next = from + 2 < Catalogue.Count ? $"\"{from + 2}\"" : "null";
        return Reply(request, HttpStatusCode.OK, "{\"data\":[" + string.Join(",", page) + "],\"meta\":{\"limit\":2,\"next_cursor\":" + next + ",\"prev_cursor\":null}}");
    }

    private static string ProductJson((string Barcode, string Sku, string Name) p) =>
        $$"""{"id":{{ProductId(p.Barcode)}},"sku":"{{p.Sku}}","barcode":"{{p.Barcode}}","name":"{{p.Name}}","unit":"pc","is_active":true}""";

    /// <summary>A stub product's id: the last three digits of its barcode, e.g. 205 for 4800000205.</summary>
    public static int ProductId(string barcode) => int.Parse(barcode[^3..], System.Globalization.CultureInfo.InvariantCulture);

    private static HttpResponseMessage Reply(HttpRequestMessage request, HttpStatusCode status, string json, string contentType = "application/json") =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, contentType), RequestMessage = request };

    /// <summary>
    /// The whole of Core (services and ViewModels, <see cref="CoreServices.AddWarehouseCore"/>) on this stub,
    /// with the test doubles below standing in for the platform.
    /// </summary>
    /// <param name="store">The local store, e.g. a <see cref="SqliteLocalStore"/> shared with an earlier "run" of the app; in memory if not given.</param>
    public App BuildApp(ILocalStore? store = null)
    {
        var app = new App(this);
        var services = new ServiceCollection();
        if (store is not null)
        {
            services.AddSingleton(store);
        }

        services.AddSingleton<ITokenStore>(Tokens);
        services.AddSingleton<ICrashReports>(CrashReports);
        services.AddSingleton<IAppSettings>(app.Settings);
        services.AddSingleton<IPlatformInfo>(app.Platform);
        services.AddSingleton<INavigator>(app.Navigator);
        services.AddSingleton<IDialogs>(app.Dialogs);
        services.AddSingleton<IScreenAwake>(app.Screen);
        services.AddSingleton<IBarcodeSource>(app.Scanner);
        services.AddSingleton<IFeedback>(app.Feedback);
        services.AddSingleton<IFeedbackDevice>(app.Device);
        services.AddSingleton<IThemeSwitch>(app.Theme);
        services.AddWarehouseCore(o => o.RetryDelay = TimeSpan.Zero);
        services.AddHttpClient(SukiApi.ClientName).ConfigurePrimaryHttpMessageHandler(() => this);
        app.Services = services.BuildServiceProvider();

        return app;
    }

    /// <summary>Core as the app runs it, with every platform adapter replaced by a double.</summary>
    public sealed class App(StubSuki suki)
    {
        public StubSuki Suki { get; } = suki;

        public InMemoryAppSettings Settings { get; } = new() { ServerAddress = "https://suki.test" };

        public FakePlatform Platform { get; } = new();

        public RecordingNavigator Navigator { get; } = new();

        public ScriptedDialogs Dialogs { get; } = new();

        public RecordingScreenAwake Screen { get; } = new();

        public ScriptedScanner Scanner { get; } = new();

        public RecordingFeedback Feedback { get; } = new();

        public RecordingFeedbackDevice Device { get; } = new();

        public RecordingThemeSwitch Theme { get; } = new();

        public IServiceProvider Services { get; set; } = null!;

        public T Get<T>()
            where T : notnull => Services.GetRequiredService<T>();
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
