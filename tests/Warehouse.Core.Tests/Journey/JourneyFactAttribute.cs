namespace Warehouse.Core.Tests.Journey;

/// <summary>
/// A test against a real Suki (ADR 0008). Runs only when SUKI_BASE_URL is set, e.g.
/// <c>SUKI_BASE_URL=http://localhost:8280 make journey</c>, as CI's journey job does.
/// </summary>
public sealed class JourneyFactAttribute : FactAttribute
{
    public JourneyFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealSuki.BaseUrlVariable)))
        {
            Skip = $"Set {RealSuki.BaseUrlVariable} to run against a real Suki.";
        }
    }
}
