using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

internal sealed unsafe class SafeMpvHandle : SafeHandle
{
    private readonly bool _terminateOnDestroy;
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override bool IsInvalid => handle == IntPtr.Zero;
    public Task Released => _released.Task;

    public Lease Acquire() => new(this);

    public bool TryAcquire(out Lease lease)
    {
        try
        {
            lease = Acquire();
            return true;
        }
        catch (ObjectDisposedException)
        {
            lease = default;
            return false;
        }
    }

    internal SafeMpvHandle(mpv_handle* pointer, bool terminateOnDestroy)
        : base(IntPtr.Zero, ownsHandle: true)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        _terminateOnDestroy = terminateOnDestroy;
        SetHandle((nint)pointer);
    }

    protected override bool ReleaseHandle()
    {
        // The last lease can be returned on a UI, render or finalizer thread.
        ThreadPool.UnsafeQueueUserWorkItem(static owner => owner.ReleaseNative(), this, preferLocal: false);
        return true;
    }

    private void ReleaseNative()
    {
        try
        {
            var pointer = (mpv_handle*)handle;
            if (_terminateOnDestroy)
                NativeMethods.mpv_terminate_destroy(pointer);
            else
                NativeMethods.mpv_destroy(pointer);
            handle = IntPtr.Zero;
            _released.TrySetResult();
        }
        catch (Exception ex)
        {
            _released.TrySetException(ex);
        }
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
