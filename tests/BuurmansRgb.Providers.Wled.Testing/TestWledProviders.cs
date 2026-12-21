namespace BuurmansRgb.Providers.Wled.Testing;

// A provider that sends over UDP for real, on a clock of the test.
public static class TestWledProviders
{
    public static WledDeviceProvider Create(TimeProvider timeProvider, TimeSpan? requestTimeout = null) =>
        new(timeProvider, new UdpWledSender(), requestTimeout);
}
