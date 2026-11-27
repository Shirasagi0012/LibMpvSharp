using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

internal sealed class MpvCoreResourceTracker
{
    private readonly Lock _handlesLock = new();
    private List<GCHandle>? _coreLifetimeHandles;
    private int _activeHandles = 1;
    private int _hasActiveRenderContext;

    public void AddHandle() => Interlocked.Increment(ref _activeHandles);

    public void TrackCoreLifetimeHandle(GCHandle handle)
    {
        lock (_handlesLock)
        {
            _coreLifetimeHandles ??= [];
            _coreLifetimeHandles.Add(handle);
        }
    }

    public bool TryAcquireRenderContextSlot() =>
        Interlocked.CompareExchange(ref _hasActiveRenderContext, 1, 0) == 0;

    public void ReleaseRenderContextSlot() =>
        Volatile.Write(ref _hasActiveRenderContext, 0);

    public void ReleaseHandle()
    {
        if (Interlocked.Decrement(ref _activeHandles) != 0)
            return;

        List<GCHandle>? handles;
        lock (_handlesLock)
        {
            handles = _coreLifetimeHandles;
            _coreLifetimeHandles = null;
        }

        if (handles is null)
            return;

        foreach (GCHandle handle in handles)
        {
            if (handle.IsAllocated)
                handle.Free();
        }
    }
}

internal sealed unsafe class SafeMpvHandle : SafeHandle
{
    private readonly bool _terminateOnDestroy;
    private readonly MpvCoreResourceTracker? _coreTracker;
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

    internal SafeMpvHandle(mpv_handle* handle, bool terminateOnDestroy, MpvCoreResourceTracker? coreTracker = null)
        : base(invalidHandleValue: IntPtr.Zero, ownsHandle: true)
    {
        ArgumentNullException.ThrowIfNull(handle);
        _terminateOnDestroy = terminateOnDestroy;
        _coreTracker = coreTracker;
        SetHandle((nint)handle);
    }

    protected override bool ReleaseHandle()
    {
        var ctx = (mpv_handle*)handle;
        handle = IntPtr.Zero;

        try
        {
            if (_terminateOnDestroy)
                NativeMethods.mpv_terminate_destroy(ctx);
            else
                NativeMethods.mpv_destroy(ctx);
        }
        finally
        {
            _coreTracker?.ReleaseHandle();
        }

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
