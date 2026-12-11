namespace CampusEvents.Services;

/// <summary>
/// Clock for every CEMS wall-clock decision. UTC comes from the inner provider; the local time zone is the
/// configured application zone (Application:TimeZoneId), never the server's own zone. GetLocalNow() therefore
/// returns TimeZoneInfo.ConvertTime(GetUtcNow(), applicationZone).
/// </summary>
public sealed class ApplicationTimeProvider : TimeProvider
{
    private readonly TimeProvider _inner;
    private readonly TimeZoneInfo _applicationZone;

    public ApplicationTimeProvider(TimeProvider inner, TimeZoneInfo applicationZone)
    {
        _inner = inner;
        _applicationZone = applicationZone;
    }

    public override DateTimeOffset GetUtcNow() => _inner.GetUtcNow();

    public override TimeZoneInfo LocalTimeZone => _applicationZone;

    public override long GetTimestamp() => _inner.GetTimestamp();

    public override long TimestampFrequency => _inner.TimestampFrequency;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        _inner.CreateTimer(callback, state, dueTime, period);
}
