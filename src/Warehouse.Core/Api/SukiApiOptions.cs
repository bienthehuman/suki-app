namespace Warehouse.Core.Api;

/// <summary>Timeouts and retries for every call to Suki, set in one place (docs/RELIABILITY.md).</summary>
public sealed class SukiApiOptions
{
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Attempts in all, the first included.</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>The first backoff; it doubles, with jitter. <c>Retry-After</c> wins when Suki sends one.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);
}
