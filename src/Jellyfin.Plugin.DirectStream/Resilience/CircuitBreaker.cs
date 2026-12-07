using Jellyfin.Plugin.DirectStream.Services;

namespace Jellyfin.Plugin.DirectStream.Resilience;

public enum CircuitState
{
    Closed,
    Open,
    HalfOpen
}

/// <summary>
/// Thread-safe circuit breaker that short-circuits calls when VibraVid is unreachable or failing repeatedly.
/// Ensures Jellyfin request threads are never starved by a down upstream service.
/// </summary>
public sealed class CircuitBreaker
{
    private readonly IConfigurationProvider _configProvider;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _sync = new();

    private CircuitState _state = CircuitState.Closed;
    private int _consecutiveFailures;
    private DateTimeOffset _openedUntil = DateTimeOffset.MinValue;
    private bool _halfOpenProbeInFlight;

    public CircuitBreaker(IConfigurationProvider configProvider, Func<DateTimeOffset>? clock = null)
    {
        _configProvider = configProvider;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public CircuitState CurrentState
    {
        get
        {
            lock (_sync)
            {
                if (_state == CircuitState.Open && _clock() >= _openedUntil)
                {
                    return CircuitState.HalfOpen;
                }

                return _state;
            }
        }
    }

    public bool TryAcquireExecution(out string? reason)
    {
        var now = _clock();
        lock (_sync)
        {
            if (_state == CircuitState.Closed)
            {
                reason = null;
                return true;
            }

            if (_state == CircuitState.Open)
            {
                if (now < _openedUntil)
                {
                    var remaining = Math.Max(1, (int)Math.Ceiling((_openedUntil - now).TotalSeconds));
                    reason = $"VibraVid circuit breaker is open; retrying in {remaining}s.";
                    return false;
                }

                _state = CircuitState.HalfOpen;
                _halfOpenProbeInFlight = true;
                reason = null;
                return true;
            }

            // HalfOpen: allow only a single probe request at a time
            if (_halfOpenProbeInFlight)
            {
                reason = "VibraVid recovery probe already in progress.";
                return false;
            }

            _halfOpenProbeInFlight = true;
            reason = null;
            return true;
        }
    }

    public void RecordSuccess()
    {
        lock (_sync)
        {
            _consecutiveFailures = 0;
            _state = CircuitState.Closed;
            _openedUntil = DateTimeOffset.MinValue;
            _halfOpenProbeInFlight = false;
        }
    }

    public void RecordFailure()
    {
        var config = _configProvider.Current;
        var threshold = Math.Max(2, config.CircuitBreakerFailureThreshold);
        var openSeconds = Math.Max(5, config.CircuitBreakerOpenSeconds);
        var now = _clock();

        lock (_sync)
        {
            _halfOpenProbeInFlight = false;
            _consecutiveFailures++;

            if (_state == CircuitState.HalfOpen || _consecutiveFailures >= threshold)
            {
                _state = CircuitState.Open;
                _openedUntil = now.AddSeconds(openSeconds);
            }
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _consecutiveFailures = 0;
            _state = CircuitState.Closed;
            _openedUntil = DateTimeOffset.MinValue;
            _halfOpenProbeInFlight = false;
        }
    }
}
