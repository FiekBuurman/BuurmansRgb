using Windows.Win32.System.Com;

namespace BuurmansRgb.Capture.Interop;

internal sealed unsafe class ComPointer<T> : IDisposable
    where T : unmanaged
{
    private T* _pointer;

    public ComPointer(T* pointer)
    {
        _pointer = pointer;
    }

    public T* Pointer => _pointer;

    public void Dispose()
    {
        if (_pointer is null)
        {
            return;
        }

        ((IUnknown*)_pointer)->Release();
        _pointer = null;
    }
}
