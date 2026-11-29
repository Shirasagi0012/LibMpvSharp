namespace LibMpvSharp.Tests;

internal static class TestPlayer
{
    internal static MpvPlayer Create(string videoOutput = "null") =>
        MpvPlayer.Create(configure =>
        {
            configure.SetOption("vo", videoOutput);
            configure.SetOption("ao", "null");
        });
}
