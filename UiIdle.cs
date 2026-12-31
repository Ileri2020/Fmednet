namespace EEE;

public static class UiIdle
{
    private static long _lastTouchTimestamp;

    public static void Touch() =>
        Interlocked.Exchange(ref _lastTouchTimestamp, Environment.TickCount64);

    public static bool Busy(int milliseconds) =>
        Environment.TickCount64 - Interlocked.Read(ref _lastTouchTimestamp) < milliseconds;
}
