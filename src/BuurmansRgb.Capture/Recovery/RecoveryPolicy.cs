using Windows.Win32.Foundation;

namespace BuurmansRgb.Capture.Recovery;

internal static class RecoveryPolicy
{
    public static readonly TimeSpan AccessDeniedDelay = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan FirstLostDelay = TimeSpan.FromMilliseconds(100);

    // failedAttempts counts the failures in a row before this one, since the last image.
    public static TimeSpan GetDelay(CaptureFailure failure, int failedAttempts)
    {
        // A UAC prompt or the lock screen: the desktop is out of reach until the user is done.
        if (failure.ErrorCode == HRESULT.E_ACCESSDENIED)
        {
            return AccessDeniedDelay;
        }

        var isDuplicationLost = failure.ErrorCode == HRESULT.DXGI_ERROR_ACCESS_LOST
            || failure.ErrorCode == HRESULT.DXGI_ERROR_INVALID_CALL;
        if (isDuplicationLost && failure.Step == CaptureStep.AcquireFrame)
        {
            return GetLostDelay(failedAttempts);
        }

        return DefaultDelay;
    }

    private static TimeSpan GetLostDelay(int failedAttempts)
    {
        if (failedAttempts == 0)
        {
            return TimeSpan.Zero;
        }

        var delay = FirstLostDelay * Math.Pow(2, failedAttempts - 1);
        return delay < DefaultDelay ? delay : DefaultDelay;
    }
}
