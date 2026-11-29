using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace LibMpvSharp.Avalonia.Tests;

public sealed partial class WindowsPlaybackTests
{
    [WindowsTheory]
    [InlineData(MpvAvaloniaBackend.SkiaCustomVisual)]
    [InlineData(MpvAvaloniaBackend.CompositionSurface)]
    [InlineData(MpvAvaloniaBackend.OpenGl)]
    public Task MapsHdrIntoTheWindowAndRestoresSdr(MpvAvaloniaBackend backend) => desktop.Run(() =>
        WithWindow(backend, async (window, view, client, sdrFile) =>
        {
            var readback = new Readback();
            async Task WaitForOutput(Func<bool> ready, string expected)
            {
                try { await Until(ready, expected, view); }
                catch (TimeoutException)
                {
                    var properties = new[] { "path", "vid", "pause", "current-vo", "video-out-params/gamma", "hdr-compute-peak" }
                        .Select(name => $"{name}={(client.TryGetPropertyString(name, out var value) ? value : "<unavailable>")}");
                    var patches = readback.Pixels?.Select(pixel => pixel.ToString("F3")) ?? [];
                    output.WriteLine($"{backend}, HDR={view.IsHdrOutputActive}, {string.Join(", ", properties)}, patches=[{string.Join(", ", patches)}]");
                    throw;
                }
            }

            window.Content = null;
            var grid = new Grid();
            grid.Children.Add(view);
            grid.Children.Add(readback);
            window.Content = grid;
            await WaitReady(view, backend);
            var originalTrc = client.GetPropertyString("target-trc");
            var originalWhite = client.GetPropertyString("hdr-reference-white");
            // The numeric ladder expectations below describe the BT.2390 curve.
            client.SetProperty("tone-mapping", "bt.2390");
            client.SetProperty("pause", true);
            var volume = window.PlatformImpl?.TryGetFeature<IPlatformSurfaceColorVolumeFeature>()?.PreferredColorVolume;
            var hdrFile = Path.Combine(AppContext.BaseDirectory, "Media", "hdr10-ladder.mkv");
            await Task.Run(() => client.Command("loadfile", hdrFile));
            await Until(() => client.TryGetPropertyString("video-out-params/gamma", out var gamma) && gamma == "pq",
                "PQ source", view);
            if (WindowsDesktop.Extended && volume is { HeadroomRatio: > 1, ReferenceWhiteNits: double white })
            {
                await Until(() => view.IsHdrOutputActive, "FP16 output", view);
                float[]? nits = null;
                // Re-read the retained composition layer until it contains the new paused frame.
                await WaitForOutput(() =>
                {
                    readback.InvalidateVisual();
                    nits = readback.Pixels?.Select(p => p.X * (float)white).ToArray();
                    return nits is { Length: 7 } && nits[0] < 20 && nits[6] > white;
                }, "HDR ladder in the composition layer");
                var peak = white * volume.Value.HeadroomRatio.Value;
                output.WriteLine($"{backend} white {white:F1}, peak {peak:F1} nits. Patches: {string.Join(", ", nits!.Select(n => n.ToString("F1")))}");
                Assert.InRange(nits![0], 8, 12);
                Assert.InRange(nits[6], (float)(Math.Min(peak, 1000) * .94), (float)(Math.Min(peak, 1000) * 1.04));
                if (peak >= 400)
                {
                    Assert.InRange(nits[2], 95, 104);
                    Assert.InRange(nits[3], 194, 209);
                }
                Assert.Equal(nits.Order().ToArray(), nits);
                // mpv submits these ASS overlays after its video output shader.
                await Task.Run(() => client.Command("osd-overlay", "1", "ass-events",
                    @"{\an7\pos(0,0)\bord0\shad0\1c&HFFFFFF&\p1}m 0 0 l 320 0 320 240 0 240", "320", "240"));
                await Until(() =>
                {
                    readback.InvalidateVisual();
                    return readback.Pixels is { } pixels && pixels.All(p => Math.Abs(p.X - 1) < .04);
                }, "mpv overlay at composition reference white", view);
                await Task.Run(() => client.Command("osd-overlay", "1", "none", ""));
                await Task.Run(() => client.Command("loadfile", Path.Combine(AppContext.BaseDirectory, "Media", "hdr10-red.mkv")));
                await WaitForOutput(() =>
                {
                    readback.InvalidateVisual();
                    // The ladder measures luminance. BT.2020 red extends beyond scRGB's primaries with negative G and B.
                    return readback.Pixels?[3] is { X: > 0.05f } red
                        && red.Y < -0.02f * red.X && red.Z < -0.003f * red.X;
                }, "signed BT.2020 red");
                client.SetProperty("tone-mapping", "st2094-40");
                view.HdrMode = MpvHdrMode.Sdr;
                await Until(() => view.IsReady && !view.IsHdrOutputActive,
                    "forced SDR on the paused HDR source", view);
                Assert.Equal("st2094-40", client.GetPropertyString("tone-mapping"));
                view.HdrMode = MpvHdrMode.Auto;
                await Until(() => view.IsHdrOutputActive, "HDR after restoring Auto", view);
                Assert.Equal("st2094-40", client.GetPropertyString("tone-mapping"));
                await Task.Run(() => client.Command("loadfile", Path.Combine(AppContext.BaseDirectory, "Media", "hlg-ladder.mkv")));
                await WaitForOutput(() =>
                {
                    readback.InvalidateVisual();
                    return client.TryGetPropertyString("video-out-params/gamma", out var gamma) && gamma == "hlg"
                        && client.GetPropertyString("hdr-compute-peak") == "auto" && view.IsHdrOutputActive
                        && readback.Pixels is { } pixels && pixels[6].Y > 1 && pixels[6].Y > pixels[0].Y * 3;
                }, "HLG ladder with automatic peak detection");

                Assert.Equal("scrgb", client.GetPropertyString("target-trc"));
                await view.DetachAsync().WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Null(view.Player);
                Assert.False(view.IsHdrOutputActive);
                Assert.Equal(originalTrc, client.GetPropertyString("target-trc"));
                Assert.Equal(originalWhite, client.GetPropertyString("hdr-reference-white"));
                Assert.Equal("st2094-40", client.GetPropertyString("tone-mapping"));

                view.Player = client.Player;
                await WaitReady(view, backend);
                await WaitForOutput(() => view.IsHdrOutputActive, "HDR after reattaching the same player");
            }
            else
            {
                await Until(() =>
                {
                    readback.InvalidateVisual();
                    return readback.Pixels is { } pixels && pixels[0].X < .3 && pixels[6].X > .5;
                }, "tone-mapped SDR ladder", view);
                Assert.False(view.IsHdrOutputActive);
                Assert.Equal("bt.2390", client.GetPropertyString("tone-mapping"));
            }

            var selectedCurve = client.GetPropertyString("tone-mapping");
            await Task.Run(() => client.Command("loadfile", sdrFile));
            await Until(() => !view.IsHdrOutputActive, "SDR settings to be restored", view);
            Assert.Equal(selectedCurve, client.GetPropertyString("tone-mapping"));
            Assert.Equal(originalTrc, client.GetPropertyString("target-trc"));
            Assert.Equal(originalWhite, client.GetPropertyString("hdr-reference-white"));
            await CheckColorBars(view);
        }));

    private sealed class Readback : Control
    {
        public volatile Vector4[]? Pixels;
        public override void Render(DrawingContext context) => context.Custom(new Read(this, new Rect(Bounds.Size)));

        private sealed class Read(Readback owner, Rect bounds) : ICustomDrawOperation
        {
            public Rect Bounds => bounds;
            public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
            public bool HitTest(Point p) => false;
            public void Dispose() { }
            public unsafe void Render(ImmediateDrawingContext context)
            {
                using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
                if (lease?.SkSurface is not { } surface) return;
                using var space = SKColorSpace.CreateSrgbLinear();
                var info = new SKImageInfo(1, 1, SKColorType.RgbaF32, SKAlphaType.Premul, space);
                var values = new Vector4[7];
                for (var i = 0; i < values.Length; ++i)
                {
                    var pos = lease.SkCanvas.TotalMatrix.MapPoint((float)(bounds.Width * (i + .5) / 7), (float)(bounds.Height / 2));
                    Vector4 pixel = default;
                    if (!surface.ReadPixels(info, (nint)(&pixel), info.RowBytes, (int)pos.X, (int)pos.Y)) return;
                    values[i] = pixel;
                }
                owner.Pixels = values;
            }
        }
    }
}
