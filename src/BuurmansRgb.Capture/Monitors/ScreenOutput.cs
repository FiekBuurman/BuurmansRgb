using BuurmansRgb.Capture.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dxgi;

namespace BuurmansRgb.Capture.Monitors;

internal sealed unsafe class ScreenOutput : IDisposable
{
    private ScreenOutput(ComPointer<IDXGIAdapter1> adapter, ComPointer<IDXGIOutput6> output, DXGI_OUTPUT_DESC1 description)
    {
        Adapter = adapter;
        Output = output;
        Description = description;
    }

    public ComPointer<IDXGIAdapter1> Adapter { get; }

    public ComPointer<IDXGIOutput6> Output { get; }

    public DXGI_OUTPUT_DESC1 Description { get; }

    public string GdiDeviceName => Description.DeviceName.ToString();

    public static ScreenOutput? Find(string gdiDeviceName)
    {
        ScreenOutput? match = null;
        foreach (var output in GetOutputs())
        {
            if (match is null && output.GdiDeviceName == gdiDeviceName)
            {
                match = output;
            }
            else
            {
                output.Dispose();
            }
        }

        return match;
    }

    public static List<ScreenOutput> GetOutputs()
    {
        var outputs = new List<ScreenOutput>();

        // A DXGI factory keeps the monitors it saw when it was made, so every search needs a new one.
        if (PInvoke.CreateDXGIFactory1(out IDXGIFactory1* factoryPointer).Failed)
        {
            return outputs;
        }

        using var factory = new ComPointer<IDXGIFactory1>(factoryPointer);
        IDXGIAdapter1* adapterPointer;
        for (uint index = 0; factory.Pointer->EnumAdapters1(index, &adapterPointer).Succeeded; index++)
        {
            using var adapter = new ComPointer<IDXGIAdapter1>(adapterPointer);
            AddOutputs(adapter.Pointer, outputs);
        }

        return outputs;
    }

    public void Dispose()
    {
        Output.Dispose();
        Adapter.Dispose();
    }

    private static void AddOutputs(IDXGIAdapter1* adapter, List<ScreenOutput> outputs)
    {
        IDXGIOutput* outputPointer;
        for (uint index = 0; adapter->EnumOutputs(index, &outputPointer).Succeeded; index++)
        {
            using var output = new ComPointer<IDXGIOutput>(outputPointer);
            IDXGIOutput6* output6;
            var interfaceId = IDXGIOutput6.IID_Guid;
            if (output.Pointer->QueryInterface(&interfaceId, (void**)&output6).Failed)
            {
                continue;
            }

            var output6Reference = new ComPointer<IDXGIOutput6>(output6);
            DXGI_OUTPUT_DESC1 description;
            if (output6->GetDesc1(&description).Failed)
            {
                output6Reference.Dispose();
                continue;
            }

            adapter->AddRef();
            outputs.Add(new ScreenOutput(new ComPointer<IDXGIAdapter1>(adapter), output6Reference, description));
        }
    }
}
