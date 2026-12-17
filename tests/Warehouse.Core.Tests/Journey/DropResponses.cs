using Warehouse.Core.Api;

namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// Suki's dropped-response switch (Suki change S3, test 6): while <see cref="On"/>, every request asks Suki
/// to commit and then cut its answer off, as if the network dropped on the way back. Records the
/// Idempotency-Key of each request, so the test can see every attempt and the Retry used the same one.
/// </summary>
public sealed class DropResponses
{
    public const string Header = "X-Test-Drop-Response";

    public bool On { get; set; }

    public List<(string Path, string? Key, bool Dropped)> Sent { get; } = [];


    /// <summary>One per pipeline, innermost, so it sees each attempt.</summary>
    public DelegatingHandler NewHandler() => new Handler(this);

    private sealed class Handler(DropResponses drops) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // The pipeline sends the same request message on every attempt: set the header, never add it twice.
            request.Headers.Remove(Header);
            if (drops.On)
            {
                request.Headers.Add(Header, "1");
            }

            lock (drops.Sent)
            {
                drops.Sent.Add((request.RequestUri!.AbsolutePath,
                    request.Headers.TryGetValues(SukiApi.IdempotencyKeyHeader, out var keys) ? keys.Single() : null,
                    drops.On));
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
