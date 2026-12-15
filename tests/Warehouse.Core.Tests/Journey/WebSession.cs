using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// What the Suki web app sees: a cookie session, signed in the way the web app signs in (Sanctum's CSRF
/// cookie, then <c>POST /auth/login</c>). Used to check, as a sales manager, that what the app did shows
/// up for everyone else after one refresh.
/// </summary>
public sealed class WebSession : IDisposable
{
    /// <summary>Suki's demo sales manager (Suki README).</summary>
    public const string SalesManagerEmail = "sales_manager@suki.test";

    private readonly HttpClient _http;
    private readonly CookieContainer _cookies = new();

    private WebSession(Uri baseAddress)
    {
        _http = new HttpClient(new HttpClientHandler { CookieContainer = _cookies }) { BaseAddress = baseAddress };
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        // Sanctum treats a request as the web app's when it comes from a stateful domain.
        _http.DefaultRequestHeaders.Referrer = baseAddress;
    }

    public static async Task<WebSession> SignInAsync(string email)
    {
        var session = new WebSession(new Uri(Environment.GetEnvironmentVariable(RealSuki.BaseUrlVariable)!));
        (await session._http.GetAsync(new Uri("/sanctum/csrf-cookie", UriKind.Relative))).EnsureSuccessStatusCode();

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email, password = RealSuki.Password }),
        };
        login.Headers.Add("X-XSRF-TOKEN", session.XsrfToken());
        var answer = await session._http.SendAsync(login);
        Assert.True(answer.IsSuccessStatusCode, $"Web sign-in as {email}: {(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync()}");

        return session;
    }

    /// <summary>One pick list as the web app loads it: the <c>data</c> of <c>GET /pick-lists/{id}</c>.</summary>
    public async Task<JsonElement> PickListAsync(int listId)
    {
        var answer = await _http.GetAsync(new Uri($"/api/v1/pick-lists/{listId}", UriKind.Relative));
        answer.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("data").Clone();
    }

    /// <summary>Cancels an order as the web app does (test 7): <c>POST /orders/{id}/cancel</c> with a reason.</summary>
    public async Task CancelOrderAsync(int orderId, string reason)
    {
        using var cancel = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/orders/{orderId}/cancel")
        {
            Content = JsonContent.Create(new { reason }),
        };
        cancel.Headers.Add("X-XSRF-TOKEN", XsrfToken());
        cancel.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString()); // the web app sends one with every POST
        var answer = await _http.SendAsync(cancel);
        Assert.True(answer.IsSuccessStatusCode, $"Cancel order {orderId}: {(int)answer.StatusCode} {await answer.Content.ReadAsStringAsync()}");
    }

    public void Dispose() => _http.Dispose();

    private string XsrfToken() =>
        Uri.UnescapeDataString(_cookies.GetCookies(_http.BaseAddress!)["XSRF-TOKEN"]?.Value
            ?? throw new InvalidOperationException("Suki set no XSRF-TOKEN cookie."));
}
