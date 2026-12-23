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

    private DesktopDuplication(ComPointer<IDXGIOutputDuplication> duplication)
    {
        _duplication = duplication;
        DXGI_OUTDUPL_DESC description;
        duplication.Pointer->GetDesc(&description);
        Rotation = ScreenRotationExtensions.FromDxgi(description.Rotation);
    }

    public ScreenRotation Rotation { get; }

    public ID3D11Texture2D* HeldTexture => _heldTexture;

    public static DesktopDuplication? TryOpen(CaptureDevice device, out CaptureFailure failure)
    {
        failure = default;
        var format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM;
        IDXGIOutputDuplication* duplicationPointer;
        var result = device.Output->DuplicateOutput1((IUnknown*)device.Device, 0, 1, &format, &duplicationPointer);
        if (CanUseOlderCall(result))
        {
            result = device.Output->DuplicateOutput((IUnknown*)device.Device, &duplicationPointer);
        }

        if (result.Failed)
        {
            failure = new CaptureFailure(CaptureStep.OpenDuplication, result);
            return null;
        }

        return new DesktopDuplication(new ComPointer<IDXGIOutputDuplication>(duplicationPointer));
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

    // The older call always gives 8 bits per color too, and works with drivers that refuse the newer one.
    private static bool CanUseOlderCall(HRESULT result)
    {
        return result == HRESULT.DXGI_ERROR_UNSUPPORTED
            || result == HRESULT.DXGI_ERROR_INVALID_CALL
            || result == HRESULT.E_INVALIDARG;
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
