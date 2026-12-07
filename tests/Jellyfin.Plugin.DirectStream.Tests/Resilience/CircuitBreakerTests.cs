using Jellyfin.Plugin.DirectStream.Configuration;
using Jellyfin.Plugin.DirectStream.Resilience;
using Jellyfin.Plugin.DirectStream.Tests.TestHelpers;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Resilience;

public sealed class CircuitBreakerTests
{
    [Fact]
    public void CircuitBreaker_OpensAfterThresholdAndRecoversInHalfOpen()
    {
        var now = DateTimeOffset.UtcNow;
        var config = new PluginConfiguration
        {
            CircuitBreakerFailureThreshold = 3,
            CircuitBreakerOpenSeconds = 20
        };
        var breaker = new CircuitBreaker(new TestConfigProvider(config), clock: () => now);

        Assert.True(breaker.TryAcquireExecution(out _));
        breaker.RecordFailure();
        breaker.RecordFailure();
        Assert.Equal(CircuitState.Closed, breaker.CurrentState);

        breaker.RecordFailure();
        Assert.Equal(CircuitState.Open, breaker.CurrentState);
        Assert.False(breaker.TryAcquireExecution(out _));

        // Advance past open window -> single half-open probe allowed
        now = now.AddSeconds(21);
        Assert.Equal(CircuitState.HalfOpen, breaker.CurrentState);
        Assert.True(breaker.TryAcquireExecution(out _));
        Assert.False(breaker.TryAcquireExecution(out _));

        breaker.RecordSuccess();
        Assert.Equal(CircuitState.Closed, breaker.CurrentState);
        Assert.True(breaker.TryAcquireExecution(out _));
    }
}
