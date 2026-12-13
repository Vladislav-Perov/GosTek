namespace GosTek.Services;

internal sealed class GenerationQuota(TimeProvider clock)
{
    internal const int Limit = 10;
    private readonly Queue<DateTimeOffset> _attempts = new();
    private DateTimeOffset _blockedUntil;

    public void Pause(TimeSpan delay)
    {
        lock (_attempts)
        {
            var until = clock.GetUtcNow() + delay;
            if (until > _blockedUntil) _blockedUntil = until;
        }
    }

    public int Check(int count, bool consume = false)
    {
        if (count is < 1 or > Limit || (consume && count != 1))
            throw new ArgumentOutOfRangeException(nameof(count));
        lock (_attempts)
        {
            var now = clock.GetUtcNow();
            while (_attempts.TryPeek(out var oldest) && oldest.AddMinutes(1) <= now)
                _attempts.Dequeue();
            var excess = _attempts.Count + count - Limit;
            var until = _blockedUntil;
            if (excess > 0 && _attempts.ElementAt(excess - 1).AddMinutes(1) > until)
                until = _attempts.ElementAt(excess - 1).AddMinutes(1);
            if (until > now)
                throw new GenerationUnavailableException(WaitMessage(until - now));
            if (consume) _attempts.Enqueue(now);
            return Limit - _attempts.Count;
        }
    }

    public static string WaitMessage(TimeSpan delay) =>
        $"Слишком много запросов. Повторите через {Math.Ceiling(delay.TotalSeconds)} с.";
}

internal sealed class GenerationUnavailableException(string message) : AiAssistantException(message);
