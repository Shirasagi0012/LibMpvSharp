using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LibMpvSharp.Wpf;

internal sealed partial class NativeWindowPresenter(MpvClient client, string vo) : HwndHost, IVideoPresenter
{
    private bool _ownsWid;

    public FrameworkElement Visual => this;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        const uint child = 0x40000000, clipChildren = 0x02000000, visible = 0x10000000;
        nint hwnd = CreateWindowExW(0, "STATIC", "", child | clipChildren | visible, 0, 0, 1, 1,
            hwndParent.Handle, 0, 0, 0);
        if (hwnd == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return new HandleRef(this, hwnd);
    }

    public void Attach()
    {
        var hwnd = Handle;
        if (hwnd == 0)
            throw new InvalidOperationException("The video host has no parent HWND.");
        WithWindowMessages(() =>
        {
            client.SetProperty("wid", (long)(uint)(nuint)hwnd);
            _ownsWid = true;
            client.SetProperty("vo", vo);
        });
    }

    public void Redraw() { } // mpv sizes and repaints its own child window.

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        try
        {
            if (_ownsWid && !client.IsDisposed)
            {
                WithWindowMessages(() =>
                {
                    try
                    {
                        client.SetProperty("vid", "no");
                        client.SetProperty("vo", "libmpv");
                    }
                    finally { client.SetProperty("wid", -1L); }
                });
            }
        }
        finally
        {
            _ownsWid = false;
            DestroyWindow(hwnd.Handle);
        }
    }

    // Creating or destroying mpv's child on its VO thread can send messages to
    // this STA. Dispatch only sent window messages, never queued layout or input.
    internal static unsafe void WithWindowMessages(Action action)
    {
        using var work = Task.Run(action);
        if (!work.IsCompleted)
        {
            var wait = ((IAsyncResult)work).AsyncWaitHandle;
            nint handle = wait.SafeWaitHandle.DangerousGetHandle();
            const uint sentMessages = 0x0040;
            // MSG includes a trailing private DWORD beyond the public WPF MSG fields.
            byte* message = stackalloc byte[sizeof(MSG) + sizeof(uint)];
            while (MsgWaitForMultipleObjectsEx(1, &handle, uint.MaxValue, sentMessages, 4 /* MWMO_INPUTAVAILABLE */) == 1)
                PeekMessageW(message, 0, 0, 0, sentMessages << 16);
            GC.KeepAlive(wait);
        }
        work.GetAwaiter().GetResult();
    }

    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint exStyle, string className, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32")]
    private static partial int DestroyWindow(nint hwnd);
    [LibraryImport("user32")]
    private static unsafe partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint timeout, uint mask, uint flags);
    [LibraryImport("user32")]
    private static unsafe partial int PeekMessageW(void* msg, nint hwnd, uint first, uint last, uint remove);
}
