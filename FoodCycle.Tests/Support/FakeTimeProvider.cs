namespace FoodCycle.Tests.Support;

/// <summary>
/// Testlerde saati denetlemek için <see cref="TimeProvider"/> (DD-41). Paket gerektirmez. Zamanlayıcı desteklenmez;
/// Business saati yalnızca <see cref="GetUtcNow"/> ile okur. Thread-safe değildir.
/// </summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public FakeTimeProvider(DateTimeOffset start)
    {
        _utcNow = start.ToUniversalTime();
    }

    /// <summary>
    /// Sıfırdan farklıysa her <see cref="GetUtcNow"/> çağrısından sonra saat bu kadar ilerler. Bir işlemin tek
    /// <c>nowUtc</c> kullandığını sınamak için: işlem saati birden çok okursa değerler birbirinden farklı çıkar.
    /// </summary>
    public TimeSpan AutoAdvanceAmount { get; set; }

    /// <summary><see cref="GetUtcNow"/> çağrı sayısı.</summary>
    public int GetUtcNowCallCount { get; private set; }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow()
    {
        GetUtcNowCallCount++;
        var now = _utcNow;
        _utcNow += AutoAdvanceAmount;
        return now;
    }

    public void Advance(TimeSpan amount) => _utcNow += amount;

    public void SetUtcNow(DateTimeOffset value) => _utcNow = value.ToUniversalTime();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        throw new NotSupportedException("FakeTimeProvider zamanlayıcı desteklemez.");
}
