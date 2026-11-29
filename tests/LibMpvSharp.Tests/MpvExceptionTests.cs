namespace LibMpvSharp.Tests;

public sealed class MpvExceptionTests
{
    [Fact]
    public void PublicConstructorDescribesTheManagedCodeAndPreservesCallerDetails()
    {
        var error = new MpvException(MpvError.PropertyNotFound);
        Assert.Equal(MpvError.PropertyNotFound, error.ErrorCode);
        Assert.Contains(nameof(MpvError.PropertyNotFound), error.Message);
        Assert.Null(error.NativeErrorMessage);

        var custom = new MpvException(MpvError.PropertyError, "No title is available.", error);
        Assert.Equal("No title is available.", custom.Message);
        Assert.Same(error, custom.InnerException);
        Assert.Null(custom.NativeErrorMessage);
    }
}
