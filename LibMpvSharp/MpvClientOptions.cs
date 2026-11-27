namespace LibMpvSharp;

public sealed class MpvClientOptions
{
    public MpvEventPumpMode EventPumpMode { get; init; } = MpvEventPumpMode.Wakeup;

    public IMpvEventDispatcher? EventDispatcher { get; init; }

    public string? DedicatedThreadName { get; init; }

    internal void Validate()
    {
        if (!Enum.IsDefined(EventPumpMode))
            throw new ArgumentOutOfRangeException(nameof(EventPumpMode), EventPumpMode, "Unsupported event pump mode.");

        if (EventDispatcher is not null && EventPumpMode != MpvEventPumpMode.Wakeup)
            throw new ArgumentException("EventDispatcher can only be specified when EventPumpMode is Wakeup.", nameof(EventDispatcher));

        if (DedicatedThreadName is not null)
        {
            if (EventPumpMode != MpvEventPumpMode.DedicatedThread)
                throw new ArgumentException("DedicatedThreadName can only be specified when EventPumpMode is DedicatedThread.", nameof(DedicatedThreadName));

            if (string.IsNullOrWhiteSpace(DedicatedThreadName))
                throw new ArgumentException("DedicatedThreadName cannot be empty or whitespace.", nameof(DedicatedThreadName));
        }
    }
}
