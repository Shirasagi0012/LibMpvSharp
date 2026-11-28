using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Platform;
using Microsoft.Win32.SafeHandles;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using SharedResourceFlags = Vortice.DXGI.SharedResourceFlags;
using static Avalonia.Platform.KnownPlatformGraphicsExternalImageHandleTypes;

namespace LibMpvSharp.Avalonia;

internal sealed class D3dProducer : FrameProducer
{
    private readonly ID3D11Device _device;
    private readonly MpvD3d11RenderContext _context;
    private readonly string _handleType;
    public override MpvRenderContext Context => _context;

    public D3dProducer(MpvClient client, byte[]? luid, string handleType, MpvVideoRenderer renderer)
    {
        if (luid?.Length != 8) throw new PlatformNotSupportedException("The compositor did not supply a DXGI adapter LUID.");
        _handleType = handleType;
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory4>();
        using var adapter = factory.EnumAdapterByLuid<IDXGIAdapter>(MemoryMarshal.Read<Luid>(luid));
        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown,
            DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
            [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out var device).CheckError();
        _device = device!;
        try
        {
            using var multithread = _device.QueryInterface<ID3D11Multithread>();
            multithread.SetMultithreadProtected(true);
            _context = client.CreateD3d11RenderContext(new(_device.NativePointer) { Renderer = renderer });
        }
        catch { _device.Dispose(); throw; }
    }

    public override SharedFrame Allocate(PixelSize size, bool hdr) => new Texture(this, size, hdr);
    public override void Dispose()
    {
        _context.Dispose();
        _device.Dispose();
    }

    private sealed class Texture : SharedFrame
    {
        private readonly D3dProducer _producer;
        private readonly ID3D11Texture2D _texture;
        private readonly IDXGIKeyedMutex _mutex;
        private readonly SafeFileHandle? _ntHandle;
        public override PlatformHandle Handle { get; }
        public override PlatformGraphicsExternalImageProperties Properties { get; }

        public Texture(D3dProducer producer, PixelSize size, bool hdr)
        {
            _producer = producer;
            var nt = producer._handleType == D3D11TextureNtHandle;
            _texture = producer._device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)size.Width, Height = (uint)size.Height,
                MipLevels = 1, ArraySize = 1, Format = hdr ? Format.R16G16B16A16_Float : Format.B8G8R8A8_UNorm,
                SampleDescription = new(1, 0), Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
                MiscFlags = ResourceOptionFlags.SharedKeyedMutex | (nt ? ResourceOptionFlags.SharedNTHandle : 0)
            });
            try
            {
                _mutex = _texture.QueryInterface<IDXGIKeyedMutex>();
                using var resource = _texture.QueryInterface<IDXGIResource1>();
                var handle = nt
                    ? resource.CreateSharedHandle(null, SharedResourceFlags.Read | SharedResourceFlags.Write, null)
                    : resource.SharedHandle;
                if (nt) _ntHandle = new SafeFileHandle(handle, true);
                Handle = new PlatformHandle(handle, producer._handleType);
                Properties = new()
                {
                    Width = size.Width, Height = size.Height,
                    Format = hdr ? PlatformGraphicsExternalImageFormat.R16G16B16A16Float : PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm,
                    ColorSpace = hdr ? PlatformColorSpace.ScRgbLinear : PlatformColorSpace.Unmanaged,
                    TopLeftOrigin = true
                };
            }
            catch { Dispose(); throw; }
        }

        private ID3D11CommandList? _normalize;
        private float _scale;

        public override void Render(float whiteScale)
        {
            _mutex.AcquireSync(MutexKey, Timeout.Infinite);
            try
            {
                _producer._context.Render(new(_texture.NativePointer), new() { DisableTargetTimeBlocking = true });
                if (whiteScale != 1)
                {
                    if (_normalize == null || _scale != whiteScale)
                    {
                        _normalize?.Dispose();
                        _normalize = D3dWhiteScale.Record(_producer._device, _texture, Size, whiteScale);
                        _scale = whiteScale;
                    }
                    _producer._device.ImmediateContext.ExecuteCommandList(_normalize, true);
                }
            }
            finally
            {
                _mutex.ReleaseSync(1);
                MutexKey = 1;
            }
        }

        public override void Dispose()
        {
            _normalize?.Dispose();
            _ntHandle?.Dispose();
            _mutex?.Dispose();
            _texture.Dispose();
        }
    }
}
