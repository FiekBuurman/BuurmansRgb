using System.Diagnostics;
using BuurmansRgb.Capture.Frames;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Core;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;

namespace BuurmansRgb.Capture;

internal sealed unsafe class MonitorCapture(string monitorDevicePath) : IMonitorCapture
{
    private CaptureDevice? _device;
    private DesktopDuplication? _duplication;
    private FrameShrinker? _shrinker;

    public CaptureFailure LastFailure { get; private set; }

    public TimeSpan LastShrinkTime { get; private set; }

    public DuplicationMethod LastMethod { get; private set; }

    public CaptureStatus Capture(TimeSpan timeout, ScreenFrame frame)
    {
        if (!TryOpenDuplication())
        {
            return CaptureStatus.Failed;
        }

        var result = _duplication!.AcquireNext(timeout, out var frameInfo);
        if (result == HRESULT.DXGI_ERROR_WAIT_TIMEOUT)
        {
            return CaptureStatus.Unchanged;
        }

        if (result.Failed)
        {
            return Fail(CaptureStep.AcquireFrame, result);
        }

        // Without a present time only the mouse pointer moved, or it is the black image that can come right after opening.
        if (frameInfo.LastPresentTime == 0)
        {
            return CaptureStatus.Unchanged;
        }

        return ShrinkHeldFrame(frameInfo.LastPresentTime, frame);
    }

    public void CloseDuplication()
    {
        _shrinker?.Dispose();
        _shrinker = null;
        _duplication?.Dispose();
        _duplication = null;
    }

    public void Close()
    {
        CloseDuplication();
        _device?.Dispose();
        _device = null;
    }

    public void Dispose()
    {
        Close();
    }

    private bool TryOpenDuplication()
    {
        if (_duplication is not null)
        {
            return true;
        }

        if (_device is null)
        {
            _device = CaptureDevice.TryOpen(monitorDevicePath, out var deviceFailure);
            if (_device is null)
            {
                LastFailure = deviceFailure;
                return false;
            }
        }

        _duplication = DesktopDuplication.TryOpen(_device, out var duplicationFailure);
        LastFailure = duplicationFailure;
        LastMethod = _duplication?.Method ?? LastMethod;
        return _duplication is not null;
    }

    private CaptureStatus ShrinkHeldFrame(long timestamp, ScreenFrame frame)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var texture = _duplication!.HeldTexture;
        var result = PrepareShrinker(texture);
        if (result.Failed)
        {
            return Fail(CaptureStep.ShrinkFrame, result);
        }

        result = _shrinker!.Shrink(texture, _duplication.Rotation, timestamp, frame);
        if (result.Failed)
        {
            return Fail(CaptureStep.ShrinkFrame, result);
        }

        LastShrinkTime = Stopwatch.GetElapsedTime(startedAt);
        return CaptureStatus.NewFrame;
    }

    private CaptureStatus Fail(CaptureStep step, HRESULT result)
    {
        LastFailure = new CaptureFailure(step, result);
        return CaptureStatus.Failed;
    }

    private HRESULT PrepareShrinker(ID3D11Texture2D* texture)
    {
        D3D11_TEXTURE2D_DESC description;
        texture->GetDesc(&description);
        var width = (int)description.Width;
        var height = (int)description.Height;
        if (_shrinker is not null && _shrinker.DesktopWidth == width && _shrinker.DesktopHeight == height)
        {
            return HRESULT.S_OK;
        }

        _shrinker?.Dispose();
        return FrameShrinker.TryCreate(_device!.Device, _device.Context, width, height, out _shrinker);
    }
}
