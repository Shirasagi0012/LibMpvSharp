using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LibMpvSharp.Wpf;

internal sealed class SoftwarePresenter(MpvVideoView view, MpvPlayer player) : IVideoPresenter
{
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private MpvSoftwareRenderContext? _context;
    private WriteableBitmap? _bitmap;

    public FrameworkElement Visual => _image;

    public void Attach()
    {
        _context = player.CreateSoftwareRenderContext();
        _ = view.ObserveUpdates(this, _context.SetUpdateCallback(new RenderDispatcher(view.Dispatcher), Redraw));
    }

    public void Redraw()
    {
        if (_context is null)
            return;
        try
        {
            _context.Update();
            var (width, height) = view.PixelSize;
            DpiScale dpi = VisualTreeHelper.GetDpi(view);
            if (_bitmap is null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height ||
                _bitmap.DpiX != dpi.PixelsPerInchX || _bitmap.DpiY != dpi.PixelsPerInchY)
            {
                _bitmap = new WriteableBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Bgr32, null);
                _image.Source = _bitmap;
            }
            _bitmap.Lock();
            try
            {
                _context.Render(new(width, height, _bitmap.BackBufferStride, MpvSoftwarePixelFormat.Bgr0, _bitmap.BackBuffer),
                    new() { DisableTargetTimeBlocking = true });
                _bitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));
            }
            finally { _bitmap.Unlock(); }
            _context.ReportSwap();
        }
        catch (Exception error)
        {
            view.PresenterFailed(this, error);
        }
    }

    public void Dispose()
    {
        _context?.Dispose();
        _context = null;
        _image.Source = null;
        _bitmap = null;
    }
}
