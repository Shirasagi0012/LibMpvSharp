using Avalonia.Platform;

namespace LibMpvSharp.Avalonia.Tests;

public sealed class HdrTargetTests
{
    [Fact]
    public void WindowKeepsItsHintUntilTheLastHdrViewIsHidden()
    {
        var window = new WindowHint();
        var first = new HdrContentHint(window);
        var second = new HdrContentHint(window);
        first.SetVisible(true);
        second.SetVisible(true);
        first.SetVisible(false);
        first.SetVisible(false);
        Assert.Equal([true], window.Changes);
        second.SetVisible(false);
        Assert.Equal([true, false], window.Changes);
    }

    private sealed class WindowHint : IPlatformHdrContentFeature
    {
        public List<bool> Changes { get; } = [];
        public void SetHdrContent(bool hasHdrContent, PlatformHdrContentMetadata? metadata) => Changes.Add(hasHdrContent);
    }

    [Fact]
    public void RelativeIntentUsesCurrentGrantedHeadroom()
    {
        var volume = new PlatformSurfaceColorVolume(ReferenceWhiteNits: 200, TargetLuminance: new(0, 1000))
        {
            HeadroomRatio = 2, MaximumHeadroomRatio = 5, ToneMapping = PlatformToneMappingMode.Client
        };
        Assert.Equal(new HdrTarget(200, 400, false), HdrTarget.Resolve(volume, true));
        Assert.Null(HdrTarget.Resolve(volume with { HeadroomRatio = 1 }, true));
        Assert.Null(HdrTarget.Resolve(volume with { HeadroomRatio = null }, true));
        Assert.Null(HdrTarget.Resolve(volume with { ToneMapping = PlatformToneMappingMode.Unknown }, true));
    }

    [Fact]
    public void PerceptualIntentPreservesTheSourceRangeAtKnownRelativeWhite()
    {
        var volume = new PlatformSurfaceColorVolume { ReferenceWhiteScale = 1, ToneMapping = PlatformToneMappingMode.Platform };
        Assert.Equal(new HdrTarget(203, 10000, true), HdrTarget.Resolve(volume, false));
        Assert.Null(HdrTarget.Resolve(volume with { ReferenceWhiteScale = null }, false));
        Assert.Null(HdrTarget.Resolve(null, false));
    }
}
