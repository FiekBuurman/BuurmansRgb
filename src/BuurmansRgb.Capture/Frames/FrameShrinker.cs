using BuurmansRgb.Capture.Interop;
using BuurmansRgb.Capture.Monitors;
using BuurmansRgb.Core;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi.Common;

namespace BuurmansRgb.Capture.Frames;

internal sealed unsafe class FrameShrinker : IDisposable
{
    private readonly ID3D11DeviceContext* _context;
    private readonly SmallFrameSize _smallSize;
    private readonly ComPointer<ID3D11Texture2D> _mipTexture;
    private readonly ComPointer<ID3D11ShaderResourceView> _mipView;
    private readonly ComPointer<ID3D11Texture2D> _readableTexture;

    private FrameShrinker(
        ID3D11DeviceContext* context,
        int desktopWidth,
        int desktopHeight,
        ComPointer<ID3D11Texture2D> mipTexture,
        ComPointer<ID3D11ShaderResourceView> mipView,
        ComPointer<ID3D11Texture2D> readableTexture)
    {
        _context = context;
        _smallSize = SmallFrameSize.FromDesktop(desktopWidth, desktopHeight);
        _mipTexture = mipTexture;
        _mipView = mipView;
        _readableTexture = readableTexture;
        DesktopWidth = desktopWidth;
        DesktopHeight = desktopHeight;
    }

    public int DesktopWidth { get; }

    public int DesktopHeight { get; }

    public static HRESULT TryCreate(
        ID3D11Device* device,
        ID3D11DeviceContext* context,
        int desktopWidth,
        int desktopHeight,
        out FrameShrinker? shrinker)
    {
        shrinker = null;
        var smallSize = SmallFrameSize.FromDesktop(desktopWidth, desktopHeight);

        // Without all three flags GenerateMips does nothing, and gives no error.
        var mipDescription = CreateDescription(desktopWidth, desktopHeight);
        mipDescription.MipLevels = (uint)smallSize.MipLevel + 1;
        mipDescription.Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT;
        mipDescription.BindFlags = D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE;
        mipDescription.MiscFlags = D3D11_RESOURCE_MISC_FLAG.D3D11_RESOURCE_MISC_GENERATE_MIPS;
        ID3D11Texture2D* mipTexturePointer;
        var result = device->CreateTexture2D(&mipDescription, null, &mipTexturePointer);
        if (result.Failed)
        {
            return result;
        }

        var mipTexture = new ComPointer<ID3D11Texture2D>(mipTexturePointer);
        ID3D11ShaderResourceView* mipViewPointer;
        result = device->CreateShaderResourceView((ID3D11Resource*)mipTexturePointer, null, &mipViewPointer);
        if (result.Failed)
        {
            mipTexture.Dispose();
            return result;
        }

        var mipView = new ComPointer<ID3D11ShaderResourceView>(mipViewPointer);
        var readableDescription = CreateDescription(smallSize.Width, smallSize.Height);
        readableDescription.MipLevels = 1;
        readableDescription.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
        readableDescription.CPUAccessFlags = D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        ID3D11Texture2D* readableTexturePointer;
        result = device->CreateTexture2D(&readableDescription, null, &readableTexturePointer);
        if (result.Failed)
        {
            mipView.Dispose();
            mipTexture.Dispose();
            return result;
        }

        var readableTexture = new ComPointer<ID3D11Texture2D>(readableTexturePointer);
        shrinker = new FrameShrinker(context, desktopWidth, desktopHeight, mipTexture, mipView, readableTexture);
        return result;
    }

    public HRESULT Shrink(ID3D11Texture2D* desktopTexture, ScreenRotation rotation, long timestamp, ScreenFrame frame)
    {
        var mipResource = (ID3D11Resource*)_mipTexture.Pointer;
        var readableResource = (ID3D11Resource*)_readableTexture.Pointer;
        _context->CopySubresourceRegion(mipResource, 0, 0, 0, 0, (ID3D11Resource*)desktopTexture, 0, null);
        _context->GenerateMips(_mipView.Pointer);
        _context->CopySubresourceRegion(readableResource, 0, 0, 0, 0, mipResource, (uint)_smallSize.MipLevel, null);

        D3D11_MAPPED_SUBRESOURCE mapped;
        var result = _context->Map(readableResource, 0, D3D11_MAP.D3D11_MAP_READ, 0, &mapped);
        if (result.Failed)
        {
            return result;
        }

        var stride = (int)mapped.RowPitch;
        var pixels = new ReadOnlySpan<byte>(mapped.pData, stride * _smallSize.Height);
        new ScreenImage(pixels, stride, _smallSize.Width, _smallSize.Height).CopyTo(frame, rotation, timestamp);
        _context->Unmap(readableResource, 0);
        return result;
    }

    public void Dispose()
    {
        _readableTexture.Dispose();
        _mipView.Dispose();
        _mipTexture.Dispose();
    }

    private static D3D11_TEXTURE2D_DESC CreateDescription(int width, int height)
    {
        var description = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width,
            Height = (uint)height,
            ArraySize = 1,
            Format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        };
        description.SampleDesc.Count = 1;
        return description;
    }
}
