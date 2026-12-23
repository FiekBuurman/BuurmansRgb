using BuurmansRgb.Capture.Interop;
using BuurmansRgb.Capture.Monitors;
using BuurmansRgb.Capture.Recovery;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.System.Com;

namespace BuurmansRgb.Capture;

internal sealed unsafe class DesktopDuplication : IDisposable
{
    private readonly ComPointer<IDXGIOutputDuplication> _duplication;
    private ID3D11Texture2D* _heldTexture;
    private bool _isFrameHeld;

    private DesktopDuplication(ComPointer<IDXGIOutputDuplication> duplication, DuplicationMethod method)
    {
        _duplication = duplication;
        Method = method;
        DXGI_OUTDUPL_DESC description;
        duplication.Pointer->GetDesc(&description);
        Rotation = ScreenRotationExtensions.FromDxgi(description.Rotation);
    }

    public DuplicationMethod Method { get; }

    public ScreenRotation Rotation { get; }

    public ID3D11Texture2D* HeldTexture => _heldTexture;

    public static DesktopDuplication? TryOpen(CaptureDevice device, out CaptureFailure failure)
    {
        failure = default;
        var format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;
        var method = DuplicationMethod.DuplicateOutput1;
        IDXGIOutputDuplication* duplicationPointer;
        var result = device.Output->DuplicateOutput1((IUnknown*)device.Device, 0, 1, &format, &duplicationPointer);
        if (ShouldTryOlderMethod(result))
        {
            method = DuplicationMethod.DuplicateOutput;
            result = device.Output->DuplicateOutput((IUnknown*)device.Device, &duplicationPointer);
        }

        if (result.Failed)
        {
            failure = new CaptureFailure(CaptureStep.OpenDuplication, result);
            return null;
        }

        return new DesktopDuplication(new ComPointer<IDXGIOutputDuplication>(duplicationPointer), method);
    }

    // Some drivers refuse DuplicateOutput1, and so does Windows in a process without Per-Monitor-V2.
    internal static bool ShouldTryOlderMethod(int errorCode)
    {
        return errorCode == HRESULT.DXGI_ERROR_UNSUPPORTED
            || errorCode == HRESULT.DXGI_ERROR_INVALID_CALL
            || errorCode == HRESULT.E_INVALIDARG;
    }

    // Windows advises to keep a frame until just before the next one is asked for.
    public HRESULT AcquireNext(TimeSpan timeout, out DXGI_OUTDUPL_FRAME_INFO frameInfo)
    {
        ReleaseHeldFrame();
        fixed (DXGI_OUTDUPL_FRAME_INFO* frameInfoPointer = &frameInfo)
        {
            IDXGIResource* resource;
            var result = _duplication.Pointer->AcquireNextFrame((uint)timeout.TotalMilliseconds, frameInfoPointer, &resource);
            if (result.Failed)
            {
                return result;
            }

            _isFrameHeld = true;
            var interfaceId = ID3D11Texture2D.IID_Guid;
            ID3D11Texture2D* texture;
            result = resource->QueryInterface(&interfaceId, (void**)&texture);
            resource->Release();
            if (result.Succeeded)
            {
                _heldTexture = texture;
            }

            return result;
        }
    }

    public void Dispose()
    {
        ReleaseHeldFrame();
        _duplication.Dispose();
    }

    private void ReleaseHeldFrame()
    {
        if (_heldTexture is not null)
        {
            _heldTexture->Release();
            _heldTexture = null;
        }

        if (_isFrameHeld)
        {
            _duplication.Pointer->ReleaseFrame();
            _isFrameHeld = false;
        }
    }
}
