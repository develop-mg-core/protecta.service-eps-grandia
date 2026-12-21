namespace SendEpsGrandia.Helpers;

/// <summary>
/// Administra un pool de slots concurrentes sobre SemaphoreSlim con inicialización segura
/// y liberación garantizada al finalizar cada tarea en segundo plano.
/// </summary>
public sealed class SlotPool
{
    private readonly Lock _initLock = new();
    private SemaphoreSlim _semaphore;

    public SlotPool() { }

    public SlotPool(int maxConcurrency)
    {
        int limit = maxConcurrency > 0 ? maxConcurrency : 1;
        _semaphore = new SemaphoreSlim(limit, limit);
    }

    public int AvailableSlots => _semaphore?.CurrentCount ?? 0;

    public void EnsureInitialized(Func<int> maxConcurrencyFactory, int defaultLimit = 5)
    {
        if (_semaphore is not null)
            return;

        lock (_initLock)
        {
            if (_semaphore is null)
            {
                int limit = maxConcurrencyFactory();
                if (limit <= 0) limit = defaultLimit;
                _semaphore = new SemaphoreSlim(limit, limit);
            }
        }
    }

    public bool TryDispatch(Action work, Action<Exception> onUnhandledError = null) =>
        TryDispatch(() => { work(); return Task.CompletedTask; }, onUnhandledError);

    public bool TryDispatch(Func<Task> work, Action<Exception> onUnhandledError = null)
    {
        if (_semaphore is null || !_semaphore.Wait(0))
            return false;

        _ = Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                onUnhandledError?.Invoke(ex);
            }
            finally
            {
                _semaphore.Release();
            }
        });

        return true;
    }
}

/// <summary>
/// Circuit Breaker lock-free con ventana de enfriamiento basado en reloj monotónico.
/// </summary>
public sealed class SimpleCircuitBreaker(int failureThreshold = 3, int cooldownSeconds = 60)
{
    private readonly long _cooldownMs = cooldownSeconds * 1000L;
    private int _consecutiveFailures;
    private long _lastFailureTick;

    public bool IsOpen => Volatile.Read(ref _consecutiveFailures) >= failureThreshold;

    public bool TryAllowRequest(out bool wasReset)
    {
        wasReset = false;
        if (!IsOpen)
            return true;

        if (Environment.TickCount64 - Volatile.Read(ref _lastFailureTick) >= _cooldownMs)
        {
            Reset();
            wasReset = true;
            return true;
        }

        return false;
    }

    public void RecordSuccess() => Reset();

    public void RecordFailure()
    {
        Volatile.Write(ref _lastFailureTick, Environment.TickCount64);
        Interlocked.Increment(ref _consecutiveFailures);
    }

    public void Reset() => Interlocked.Exchange(ref _consecutiveFailures, 0);
}