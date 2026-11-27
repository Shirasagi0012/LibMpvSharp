using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

internal sealed unsafe class SafeMpvHandle : SafeHandle
{
    private readonly bool _terminateOnDestroy;
    public override bool IsInvalid => handle == IntPtr.Zero;

    public Lease Acquire() => new(this);

    internal bool TryAddRef()
    {
        if (IsClosed || IsInvalid)
            return false;

        bool addedRef = false;
        try
        {
            DangerousAddRef(ref addedRef);
            return addedRef;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    internal void ReleaseRef() => DangerousRelease();

    public bool TryAcquire(out Lease lease)
    {
        if (IsClosed || IsInvalid)
        {
            lease = default;
            return false;
        }

        try
        {
            lease = new Lease(this);
            return true;
        }
        catch (ObjectDisposedException)
        {
            lease = default;
            return false;
        }
    }

    internal SafeMpvHandle(mpv_handle* handle, bool terminateOnDestroy) : base(invalidHandleValue: IntPtr.Zero, ownsHandle: true)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _terminateOnDestroy = terminateOnDestroy;
        SetHandle((nint)handle);
    }

    protected override bool ReleaseHandle()
    {
        var ctx = (mpv_handle*)handle;
        handle = IntPtr.Zero;

        if (_terminateOnDestroy)
            NativeMethods.mpv_terminate_destroy(ctx);
        else
            NativeMethods.mpv_destroy(ctx);

        return true;
    }


    public ref struct Lease : IDisposable
    {
        private SafeMpvHandle? _owner;

        public mpv_handle* Pointer =>
            _owner is not null
                ? (mpv_handle*)_owner.DangerousGetHandle()
                : throw new ObjectDisposedException(nameof(Lease));

        internal Lease(SafeMpvHandle owner)
        {
            var addedRef = false;
            owner.DangerousAddRef(ref addedRef);
            _owner = addedRef ? owner : null;
        }

        public void Dispose()
        {
            var owner = _owner;
            if (owner is null) return;
            _owner = null;
            owner.DangerousRelease();
        }
    }
}
