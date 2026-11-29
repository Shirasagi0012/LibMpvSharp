namespace LibMpvSharp.Tests;

public sealed class MpvStreamCancellationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task CancellationReturnsBeforeUserCodeFinishesAndCloseDisposesAfterwards()
    {
        using var allowCancelToFinish = new ManualResetEventSlim();
        var cancelEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancelFinished = false;
        var stream = new TrackingStream(
            cancel: () =>
            {
                cancelEntered.SetResult();
                if (!allowCancelToFinish.Wait(Timeout))
                    throw new TimeoutException("The test did not release cancellation.");
                Volatile.Write(ref cancelFinished, true);
            },
            dispose: () => Assert.True(Volatile.Read(ref cancelFinished)));
        var instance = new MpvStreamCallbackBridge.StreamInstance(stream);

        Task notify = Task.Run(instance.Cancel);
        Task close;
        try
        {
            await cancelEntered.Task.WaitAsync(Timeout);
            await notify.WaitAsync(Timeout);
            instance.Cancel();
            Assert.Equal(-1, instance.Read(new byte[1]));
            Assert.True(instance.Seek(0) < 0);
            close = Task.Run(() =>
            {
                closeStarted.SetResult();
                instance.Close();
            });
            await closeStarted.Task.WaitAsync(Timeout);
            Assert.False(close.IsCompleted);
        }
        finally
        {
            allowCancelToFinish.Set();
        }

        await close.WaitAsync(Timeout);
        instance.Cancel();
        instance.Close();
        Assert.Equal(1, stream.CancelCalls);
        Assert.Equal(1, stream.DisposeCalls);
    }

    [Fact]
    public void ClosingBeforeCancellationIgnoresLaterNotifications()
    {
        var stream = new TrackingStream();
        var instance = new MpvStreamCallbackBridge.StreamInstance(stream);
        Assert.Equal(0, instance.Read([]));
        instance.Close();
        instance.Cancel();
        instance.Close();
        Assert.Equal(-1, instance.Read([]));
        Assert.Equal(-1, instance.Read(new byte[1]));
        Assert.True(instance.Seek(0) < 0);
        Assert.Equal(0, stream.CancelCalls);
        Assert.Equal(1, stream.DisposeCalls);
    }

    private sealed class TrackingStream(Action? cancel = null, Action? dispose = null) : IMpvCustomStream
    {
        public int CancelCalls;
        public int DisposeCalls;
        public bool CanSeek => true;
        public long? Size => null;
        public int Read(Span<byte> buffer) => throw new InvalidOperationException("Read reached a stopped stream.");
        public long Seek(long offset) => throw new InvalidOperationException("Seek reached a stopped stream.");

        public void Cancel()
        {
            Interlocked.Increment(ref CancelCalls);
            cancel?.Invoke();
        }

        public void Dispose()
        {
            Interlocked.Increment(ref DisposeCalls);
            dispose?.Invoke();
        }
    }
}
