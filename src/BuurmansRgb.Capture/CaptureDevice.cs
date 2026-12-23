using BuurmansRgb.Capture.Interop;
using BuurmansRgb.Capture.Monitors;
using BuurmansRgb.Capture.Recovery;
using BuurmansRgb.Screen.Monitors;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;

namespace BuurmansRgb.Capture;

internal sealed unsafe class CaptureDevice : IDisposable
{
    private readonly ScreenOutput _output;
    private readonly ComPointer<ID3D11Device> _device;
    private readonly ComPointer<ID3D11DeviceContext> _context;

    private CaptureDevice(ScreenOutput output, ComPointer<ID3D11Device> device, ComPointer<ID3D11DeviceContext> context)
    {
        _output = output;
        _device = device;
        _context = context;
    }

    public ID3D11Device* Device => _device.Pointer;

    public ID3D11DeviceContext* Context => _context.Pointer;

    public IDXGIOutput6* Output => _output.Output.Pointer;

    public static CaptureDevice? TryOpen(string monitorDevicePath, out CaptureFailure failure)
    {
        failure = default;
        var output = FindOutput(monitorDevicePath);
        if (output is null)
        {
            failure = new CaptureFailure(CaptureStep.FindMonitor, HRESULT.DXGI_ERROR_NOT_FOUND);
            return null;
        }

        const D3D11_CREATE_DEVICE_FLAG flags = D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT
            | D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_PREVENT_INTERNAL_THREADING_OPTIMIZATIONS;
        ID3D11Device* devicePointer;
        ID3D11DeviceContext* contextPointer;

        // With an adapter of our own the driver type has to be unknown.
        var result = PInvoke.D3D11CreateDevice(
            (IDXGIAdapter*)output.Adapter.Pointer,
            D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN,
            HMODULE.Null,
            flags,
            null,
            0,
            PInvoke.D3D11_SDK_VERSION,
            &devicePointer,
            null,
            &contextPointer);
        if (result.Failed)
        {
            output.Dispose();
            failure = new CaptureFailure(CaptureStep.CreateDevice, result);
            return null;
        }

        var device = new ComPointer<ID3D11Device>(devicePointer);
        var context = new ComPointer<ID3D11DeviceContext>(contextPointer);
        return new CaptureDevice(output, device, context);
    }

    public void Dispose()
    {
        // Direct3D frees released objects lazily; without the flush they stay in memory.
        Context->ClearState();
        Context->Flush();
        _context.Dispose();
        _device.Dispose();
        _output.Dispose();
    }

    private static ScreenOutput? FindOutput(string monitorDevicePath)
    {
        var gdiDeviceName = DisplayTargetReader.FindTarget(monitorDevicePath)?.GdiDeviceName;
        var output = gdiDeviceName is null ? null : ScreenOutput.Find(gdiDeviceName);

        // Windows can give the number to another monitor between the two searches.
        if (output is null || DisplayTargetReader.FindTarget(monitorDevicePath)?.GdiDeviceName == gdiDeviceName)
        {
            return output;
        }

        output.Dispose();
        return null;
    }
}
