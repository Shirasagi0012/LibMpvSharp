using System.Collections.Immutable;
using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    // Explicit catalog for the pinned mpv source. Backend-specific entries remain
    // visible on other platforms; runtime capability discovery decides availability.
    private static SettingSection Video() => Section("video", "Video", pages:
    [
        Page("decode", "Video tracks and decoding",
        [
            Group("Video track selection",
            [
                Option("vid", "Video track", FormatValue("auto | no | track ID"), Mpv.HostManaged)
                    .Description("The player coordinates track changes with the presenter lifecycle. Preserve the auto request in options/vid rather than replacing it with the resolved track ID."),
                Option("vlang", "Preferred video languages", OrderedList(), Mpv.OnNextFile),
            ]),
            Group("Software decoding",
            [
                Option("vd", "Video decoder priority", OrderedList(','), Mpv.OnNextFile),
                Option("vd-lavc-threads", "Software decoding threads", Integer("threads"), Mpv.OnNextFile),
                Option("vd-lavc-fast", "Allow faster, less accurate decoding", Toggle(), Mpv.OnNextFile),
                Option("vd-lavc-bitexact", "Bit-exact decoding", Toggle(), Mpv.OnNextFile),
                Option("vd-lavc-show-all", "Show frames before the first keyframe", Toggle(), Mpv.OnNextFile),
                Option("vd-lavc-assume-old-x264", "Legacy x264 compatibility", Toggle(), Mpv.OnNextFile),
                Option("vd-apply-cropping", "Apply bitstream cropping", Toggle(), Mpv.OnNextFile),
                Option("vd-lavc-film-grain", "Film grain synthesis location", Choice("auto", "cpu", "gpu"), Mpv.OnNextFile),
                Option("vd-lavc-dr", "Decoder direct rendering", Choice("auto", "yes", "no"), Mpv.OnNextFile),
                Option("vd-lavc-o", "FFmpeg video decoder options", KeyValues(), Mpv.OnNextFile),
            ]),
            Group("Hardware decoding and devices",
            [
                Option("hwdec", "Hardware decoding priority", OrderedList(), Mpv.Live)
                    .Description("Accepts no, auto, auto-copy, and specific hardware decoding methods. The method actually used depends on the device and stream."),
                Option("hwdec-codecs", "Codecs allowed for hardware decoding", OrderedList(','), Mpv.OnNextFile),
                Option("hwdec-extra-frames", "Extra hardware decoding frames", FormatValue("auto | frame count"), Mpv.OnNextFile)
                    .RelatedTo("interpolation").RelatedTo("deinterlace"),
                Option("hwdec-image-format", "Hardware decoding pixel format", Text(), Mpv.RecreateOutput),
                Option("hwdec-threads", "Hardware decoding threads", Integer("threads"), Mpv.OnNextFile),
                Option("hwdec-software-fallback", "Software fallback after hardware decoding failure", FormatValue("yes | no | failure count"), Mpv.Live),
                Option("vd-lavc-check-hw-profile", "Check supported hardware decoding profiles", Toggle(), Mpv.OnNextFile),
                Option("gpu-hwdec-interop", "Hardware decoder GPU interoperability", Text(), Mpv.RecreateOutput),
                Option("cuda-decode-device", "CUDA decoding device", FormatValue("auto | device index"), Mpv.OnNextFile),
                Option("vaapi-device", "VA-API decoding device", Text(), Mpv.OnNextFile),
                Option("d3d11va-zero-copy", "Sample D3D11VA decoding surfaces directly", Toggle(), Mpv.RecreateOutput)
                    .EffectiveWhen("gpu-api=d3d11", "Only affects D3D11 outputs that support this interoperability path."),
            ]),
            Group("Decoding compatibility and frame skipping",
            [
                Option("vd-lavc-skiploopfilter", "Frames to skip loop filtering", Choice(), Mpv.OnNextFile),
                Option("vd-lavc-skipidct", "Frames to skip IDCT", Choice(), Mpv.OnNextFile),
                Option("vd-lavc-skipframe", "Frames to skip decoding", Choice(), Mpv.OnNextFile),
                Option("vd-lavc-framedrop", "Frames to skip during decoder frame dropping", Choice(), Mpv.OnNextFile)
                    .RelatedTo("framedrop"),
            ]),
            Group("Separate decoding queue",
            [
                Option("vd-queue-enable", "Enable a separate video decoding queue", Toggle(), Mpv.OnNextFile)
                    .Description("Takes effect after complete decoder reinitialization. The manual advises against combining this with hardware decoding."),
                Option("vd-queue-max-bytes", "Decoding queue memory limit", Size(), Mpv.Live),
                Option("vd-queue-max-samples", "Decoding queue frame limit", Integer("frames"), Mpv.Live),
                Option("vd-queue-max-secs", "Decoding queue duration limit", Number("s"), Mpv.Live),
            ]),
        ]),
        Page("framing", "Image size and framing",
        [
            Group("Aspect ratio and fitting",
            [
                Option("video-aspect-override", "Video aspect ratio override", FormatValue("no | ratio | width:height"), Mpv.Live),
                Option("video-aspect-method", "Video aspect ratio source", Choice("bitstream", "container", "ignore"), Mpv.Live),
                Option("keepaspect", "Preserve image aspect ratio", Toggle(), Mpv.Live),
                Option("video-unscaled", "Display at original pixel size", Choice("no", "yes", "downscale-big"), Mpv.Live),
                Option("panscan", "Panscan crop amount", Slider(0, 1, 0.01), Mpv.Live),
                Option("monitoraspect", "Display aspect ratio override", Number(), Mpv.Live),
                Option("monitorpixelaspect", "Display pixel aspect ratio", Number(), Mpv.Live),
            ]),
            Group("Cropping and rotation",
            [
                Option("video-crop", "Video crop rectangle", FormatValue("[width[xheight]][+x+y] | x:y"), Mpv.Live),
                Option("video-rotate", "Video rotation", FormatValue("no | 0-359 degrees"), Mpv.Live),
            ]),
            Group("Scaling, panning, and alignment",
            [
                Option("video-zoom", "Image zoom exponent", Number(), Mpv.Live),
                Option("video-scale-x", "Horizontal scale factor", Number("x"), Mpv.Live),
                Option("video-scale-y", "Vertical scale factor", Number("x"), Mpv.Live),
                Option("video-pan-x", "Horizontal pan", Number(), Mpv.Live),
                Option("video-pan-y", "Vertical pan", Number(), Mpv.Live),
                Option("video-align-x", "Horizontal alignment", Slider(-1, 1, 0.01), Mpv.Live),
                Option("video-align-y", "Vertical alignment", Slider(-1, 1, 0.01), Mpv.Live),
                Option("video-recenter", "Automatically recenter the image", Toggle(), Mpv.Live),
            ]),
            Group("Image margins",
            [
                Option("video-margin-ratio-left", "Left margin ratio", Slider(0, 1, 0.01), Mpv.Live),
                Option("video-margin-ratio-right", "Right margin ratio", Slider(0, 1, 0.01), Mpv.Live),
                Option("video-margin-ratio-top", "Top margin ratio", Slider(0, 1, 0.01), Mpv.Live),
                Option("video-margin-ratio-bottom", "Bottom margin ratio", Slider(0, 1, 0.01), Mpv.Live),
            ]),
            Group("Transparency and border fill",
            [
                Option("background", "Background for transparent images", Choice("none", "color", "tiles"), Mpv.Live),
                Option("background-color", "Background color", Color(), Mpv.Live),
                Option("background-tile-color-0", "Checkerboard color 1", Color(), Mpv.Live),
                Option("background-tile-color-1", "Checkerboard color 2", Color(), Mpv.Live),
                Option("background-tile-size", "Checkerboard tile size", Integer("px"), Mpv.Live),
                Option("border-background", "Border fill", Choice("none", "color", "tiles", "blur"), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("background-blur-radius", "Border background blur radius", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("corner-rounding", "Image corner rounding", Slider(0, 1, 0.01), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
            ]),
        ]),
        Page("scaling", "Spatial scaling and image quality",
        [
            Group("Upscaling",
            [
                Option("scale", "Upscaling filter", Choice(), Mpv.Live),
                Option("scale-param1", "Upscaling filter parameter 1", FormatValue("default | number"), Mpv.Live),
                Option("scale-param2", "Upscaling filter parameter 2", FormatValue("default | number"), Mpv.Live),
                Option("scale-blur", "Upscaling kernel blur", Number(), Mpv.Live),
                Option("scale-clamp", "Upscaling negative weight clamp", Slider(0, 1, 0.01), Mpv.Live),
                Option("scale-taper", "Upscaling kernel taper", Slider(0, 1, 0.01), Mpv.Live),
                Option("scale-radius", "Upscaling kernel radius", Number(), Mpv.Live),
                Option("scale-antiring", "Upscaling antiringing strength", Slider(0, 1, 0.01), Mpv.Live),
                Option("scale-window", "Upscaling window function", Choice(), Mpv.Live),
                Option("scale-wparam", "Upscaling window parameter", FormatValue("default | number"), Mpv.Live),
                Option("scale-wtaper", "Upscaling window taper", Slider(0, 1, 0.01), Mpv.Live),
            ]),
            Group("Downscaling",
            [
                Option("dscale", "Downscaling filter", Choice(), Mpv.Live),
                Option("dscale-param1", "Downscaling filter parameter 1", FormatValue("default | number"), Mpv.Live),
                Option("dscale-param2", "Downscaling filter parameter 2", FormatValue("default | number"), Mpv.Live),
                Option("dscale-blur", "Downscaling kernel blur", Number(), Mpv.Live),
                Option("dscale-clamp", "Downscaling negative weight clamp", Slider(0, 1, 0.01), Mpv.Live),
                Option("dscale-taper", "Downscaling kernel taper", Slider(0, 1, 0.01), Mpv.Live),
                Option("dscale-radius", "Downscaling kernel radius", Number(), Mpv.Live),
                Option("dscale-antiring", "Downscaling antiringing strength", Slider(0, 1, 0.01), Mpv.Live),
                Option("dscale-window", "Downscaling window function", Choice(), Mpv.Live),
                Option("dscale-wparam", "Downscaling window parameter", FormatValue("default | number"), Mpv.Live),
                Option("dscale-wtaper", "Downscaling window taper", Slider(0, 1, 0.01), Mpv.Live),
            ]),
            Group("Chroma reconstruction",
            [
                Option("cscale", "Chroma reconstruction filter", Choice(), Mpv.Live),
                Option("cscale-param1", "Chroma filter parameter 1", FormatValue("default | number"), Mpv.Live),
                Option("cscale-param2", "Chroma filter parameter 2", FormatValue("default | number"), Mpv.Live),
                Option("cscale-blur", "Chroma kernel blur", Number(), Mpv.Live),
                Option("cscale-clamp", "Chroma negative weight clamp", Slider(0, 1, 0.01), Mpv.Live),
                Option("cscale-taper", "Chroma kernel taper", Slider(0, 1, 0.01), Mpv.Live),
                Option("cscale-radius", "Chroma kernel radius", Number(), Mpv.Live),
                Option("cscale-antiring", "Chroma antiringing strength", Slider(0, 1, 0.01), Mpv.Live),
                Option("cscale-window", "Chroma window function", Choice(), Mpv.Live),
                Option("cscale-wparam", "Chroma window parameter", FormatValue("default | number"), Mpv.Live),
                Option("cscale-wtaper", "Chroma window taper", Slider(0, 1, 0.01), Mpv.Live),
            ]),
            Group("Scaling color space and curves",
            [
                Option("scaler-resizes-only", "Use scaling filters only when resizing", Toggle(), Mpv.Live),
                Option("correct-downscaling", "Expand the kernel when downscaling", Toggle(), Mpv.Live),
                Option("linear-downscaling", "Downscale in linear light", Toggle(), Mpv.Live),
                Option("linear-upscaling", "Upscale in linear light", Toggle(), Mpv.Live),
                Option("sigmoid-upscaling", "Use sigmoidal upscaling", Toggle(), Mpv.Live)
                    .Description("Replaces linear-upscaling. These two effects cannot be combined."),
                Option("sigmoid-center", "Sigmoid center", Slider(0, 1, 0.01), Mpv.Live),
                Option("sigmoid-slope", "Sigmoid slope", Slider(1, 20, 0.1), Mpv.Live),
            ]),
            Group("Debanding and sharpening",
            [
                Option("deband", "Enable debanding", Toggle(), Mpv.Live),
                Option("deband-iterations", "Debanding iterations", Integer("iterations"), Mpv.Live),
                Option("deband-threshold", "Debanding threshold", Number(), Mpv.Live),
                Option("deband-range", "Debanding sampling range", Number(), Mpv.Live),
                Option("deband-grain", "Grain added after debanding", Number(), Mpv.Live),
                Option("sharpen", "Sharpening strength", Number(), Mpv.Live),
            ]),
            Group("Quantization and dithering",
            [
                Option("dither-depth", "Dithering target bit depth", FormatValue("no | auto | bit depth"), Mpv.Live),
                Option("dither", "Dithering algorithm", Choice(), Mpv.Live),
                Option("dither-size-fruit", "Fruit dither matrix size exponent", Integer(), Mpv.Live),
                Option("temporal-dither", "Enable temporal dithering", Toggle(), Mpv.Live),
                Option("temporal-dither-period", "Temporal dithering period", Integer("frames"), Mpv.Live),
                Option("error-diffusion", "Error diffusion kernel", Text(), Mpv.Live),
            ]),
        ]),
        Page("processing", "Filters and shaders",
        [
            Group("Interlaced video",
            [
                Option("deinterlace", "Deinterlacing", Choice("no", "yes", "auto"), Mpv.Live)
                    .Description("May insert a deinterlacing filter. Avoid duplicating a filter added manually."),
                Option("deinterlace-field-parity", "Field order", Choice("auto", "tff", "bff"), Mpv.Live),
            ]),
            Group("Video filter chain",
            [
                Option("vf", "Ordered video filter chain", FilterChain(), Mpv.Live)
                    .Description("Supports format, lavfi, vapoursynth, hardware postprocessing, and other nodes with their parameters. Order and repeated nodes matter. Correcting source color tags belongs to the format node, not a separate top-level option."),
            ]),
            Group("User shader chain",
            [
                Option("glsl-shaders", "Ordered GLSL shader files", FileList(), Mpv.Live),
                Option("glsl-shader-opts", "Shader parameters", KeyValues(), Mpv.Live),
            ]),
        ]),
        Page("color", "Color management and HDR",
        [
            Group("Basic color adjustments",
            [
                Option("brightness", "Brightness offset", Slider(-100, 100), Mpv.Live),
                Option("contrast", "Contrast", Slider(-100, 100), Mpv.Live),
                Option("saturation", "Saturation", Slider(-100, 100), Mpv.Live),
                Option("gamma", "Gamma adjustment", Slider(-100, 100), Mpv.Live),
                Option("hue", "Hue", Slider(-100, 100), Mpv.Live),
                Option("gamma-factor", "Additional gamma factor", Number(), Mpv.Live),
                Option("gamma-auto", "Adjust gamma for ambient light (deprecated)", Toggle(), Mpv.Live)
                    .EffectiveWhen("platform=macos && renderer=gpu", "Only implemented by the gpu renderer on macOS. Deprecated upstream."),
            ]),
            Group("Target color and brightness",
            [
                Option("video-output-levels", "RGB output levels", Choice("auto", "limited", "full"), Mpv.Live),
                Option("target-prim", "Target RGB primaries", Choice(), Mpv.Live),
                Option("target-trc", "Target transfer curve", Choice(), Mpv.Live),
                Option("target-peak", "Target peak brightness", FormatValue("auto | nits"), Mpv.Live),
                Option("target-contrast", "Target contrast", FormatValue("auto | inf | contrast ratio"), Mpv.Live),
                Option("target-gamut", "Target gamut limit", FormatValue("primary set name | Rx,Ry,Gx,Gy,Bx,By,Wx,Wy"), Mpv.Live),
                Option("hdr-reference-white", "SDR reference white", FormatValue("auto | nits"), Mpv.Live),
                Option("sdr-adjust-gamma", "SDR viewing environment gamma compensation", Choice("auto", "yes", "no"), Mpv.Live),
                Option("treat-srgb-as-power22", "Treat sRGB as a 2.2 power curve", Choice("no", "input", "output", "both", "auto"), Mpv.Live),
                Option("sub-hdr-peak", "Text subtitle peak brightness", FormatValue("auto | sdr | nits"), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("image-subs-hdr-peak", "Bitmap subtitle peak brightness", FormatValue("sdr | video | video-static | video-dynamic | nits"), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
            ]),
            Group("HDR tone mapping",
            [
                Option("tone-mapping", "Tone mapping algorithm", Choice(), Mpv.Live)
                    .Description("Auto follows mpv's default. With gpu-next, choose st2094-40 to use HDR10+ curves when available."),
                Option("tone-mapping-param", "Tone mapping algorithm parameter", FormatValue("default | number"), Mpv.Live),
                Option("inverse-tone-mapping", "Enable inverse tone mapping", Toggle(), Mpv.Live),
                Option("tone-mapping-max-boost", "Maximum brightness boost", Number("x"), Mpv.Live),
                Option("tone-mapping-knee-adaptation", "Knee adaptation strength", Slider(0, 1, 0.01), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-knee-minimum", "Minimum knee point", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-knee-maximum", "Maximum knee point", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-knee-default", "Default knee point", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-knee-offset", "Knee offset factor", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-slope-tuning", "Slope tuning factor", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-slope-offset", "Slope offset", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-spline-contrast", "Spline tone mapping contrast", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-reinhard-contrast", "Reinhard tone mapping contrast", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-linear-knee", "Linear tone mapping knee", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-exposure", "Tone mapping exposure", Number(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tone-mapping-visualize", "Show tone mapping visualization", Toggle(), Mpv.Live),
            ]),
            Group("HDR peak detection and detail recovery",
            [
                Option("hdr-compute-peak", "Compute HDR peaks dynamically", Choice("auto", "yes", "no"), Mpv.Live),
                Option("allow-delayed-peak-detect", "Allow delayed peak detection", Toggle(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("hdr-peak-percentile", "Peak detection percentile", Number("%"), Mpv.Live),
                Option("hdr-peak-decay-rate", "Peak detection decay rate", Number(), Mpv.Live),
                Option("hdr-scene-threshold-low", "Low scene change threshold", Number(), Mpv.Live),
                Option("hdr-scene-threshold-high", "High scene change threshold", Number(), Mpv.Live),
                Option("hdr-contrast-recovery", "Local contrast recovery strength", Number(), Mpv.Live),
                Option("hdr-contrast-smoothness", "Local contrast recovery smoothness", Number(), Mpv.Live),
                Option("hdr-mastering-clip", "Mastering peak clipping strength", Number(), Mpv.Live),
                Option("hdr-film-strength", "Filmic tone mapping strength", Number(), Mpv.Live),
            ]),
            Group("Gamut mapping and ICC calibration",
            [
                Option("gamut-mapping-mode", "Out-of-gamut mapping", Choice(), Mpv.Live),
                Option("use-embedded-icc-profile", "Use embedded image ICC profiles", Toggle(), Mpv.Live),
                Option("icc-profile", "Display ICC profile", FilePicker(), Mpv.Live),
                Option("icc-profile-auto", "Detect the display ICC profile automatically", Toggle(), Mpv.Live)
                    .Description("Native outputs obtain the profile from the system. With the Render API, the host must supply the ICC profile data."),
                Option("icc-intent", "ICC rendering intent", Integer(), Mpv.Live),
                Option("icc-3dlut-size", "ICC 3D LUT size", FormatValue("auto | RxGxB"), Mpv.Live),
                Option("icc-force-contrast", "ICC contrast override", FormatValue("no | inf | contrast ratio"), Mpv.Live),
                Option("icc-use-luma", "Use ICC luminance information", Toggle(), Mpv.Live),
                Option("icc-cache", "Cache ICC conversions", Toggle(), Mpv.Live),
                Option("icc-cache-dir", "ICC cache directory", FolderPicker(), Mpv.Live),
            ]),
            Group("LUT processing stages",
            [
                Option("image-lut", "Input decoding LUT", FilePicker(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("image-lut-type", "Input LUT interpretation", Choice(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("lut", "Color conversion LUT", FilePicker(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("lut-type", "Conversion LUT interpretation", Choice(), Mpv.Live)
                    .Description("The conversion mode takes over color conversion, overriding ICC, tone mapping, and target colorimetry settings.")
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("target-lut", "LUT after target encoding", FilePicker(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
            ]),
        ]),
        Page("motion", "Frame interpolation and dropping",
        [
            Group("Frame interpolation",
            [
                Option("interpolation", "Enable frame interpolation", Toggle(), Mpv.Live)
                    .EffectiveWhen("video-sync=display-*", "Requires a display-sync mode. Otherwise, mpv silently disables interpolation.")
                    .RelatedTo("video-sync").RelatedTo("hwdec-extra-frames"),
                Option("interpolation-threshold", "Interpolation activation threshold", Number(), Mpv.Live),
                Option("interpolation-preserve", "Preserve interpolated results when settings change", Toggle(), Mpv.Live)
                    .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
                Option("tscale", "Temporal interpolation filter", Choice(), Mpv.Live),
                Option("tscale-param1", "Temporal filter parameter 1", FormatValue("default | number"), Mpv.Live),
                Option("tscale-param2", "Temporal filter parameter 2", FormatValue("default | number"), Mpv.Live),
                Option("tscale-blur", "Temporal kernel blur", Number(), Mpv.Live),
                Option("tscale-clamp", "Temporal negative weight clamp", Slider(0, 1, 0.01), Mpv.Live),
                Option("tscale-taper", "Temporal kernel taper", Slider(0, 1, 0.01), Mpv.Live),
                Option("tscale-radius", "Temporal kernel radius", Number(), Mpv.Live),
                Option("tscale-antiring", "Temporal antiringing strength", Slider(0, 1, 0.01), Mpv.Live),
                Option("tscale-window", "Temporal window function", Choice(), Mpv.Live),
                Option("tscale-wparam", "Temporal window parameter", FormatValue("default | number"), Mpv.Live),
                Option("tscale-wtaper", "Temporal window taper", Slider(0, 1, 0.01), Mpv.Live),
            ]),
            Group("Frame dropping and low latency",
            [
                Option("framedrop", "Frame dropping when playback falls behind", Choice(), Mpv.Live),
                Option("video-latency-hacks", "Enable experimental video latency optimizations", Toggle(), Mpv.Live)
                    .Description("May disrupt interpolation and other features. This controls a different source of latency from network caching and decoding queues."),
            ]),
        ]),
        Page("render", "Rendering and presentation",
        [
            .. VideoRendererEntries(),
            .. VideoSoftwareScalingEntries(),
            .. VideoPlatformPresentationEntries(),
            .. VideoOtherOutputEntries(),
        ]),
    ]);

    private static ImmutableArray<PageEntry> VideoRendererEntries() =>
    [
        Group("Video outputs and GPU contexts",
        [
            Option("player.video-backend", "Player presentation backend", Choice(), new HostBinding<string>("SelectedBackend"))
                .Description("Choices come from the backends currently available in each UI framework. This is a player setting, not a libmpv option."),
            Option("vo", "Video output driver priority", ObjectList(), Mpv.HostManaged)
                .Description("The host view selects the embedding path. The Render API normally fixes vo to libmpv. Preserve the instance structure: a final instance with an empty name enables automatic fallback and must not be discarded."),
            Option("gpu-context", "Native GPU context priority", ObjectList(), Mpv.RecreateOutput)
                .Description("Preserve instance order. A final instance with an empty name enables automatic fallback. The auto value must be used alone.")
                .EffectiveWhen("presentation=native", "The host creates the Render API graphics backend. This option does not select it."),
            Option("gpu-api", "Native graphics API priority", ObjectList(), Mpv.RecreateOutput)
                .Description("Preserve instance order. A final instance with an empty name enables automatic fallback. The auto value must be used alone.")
                .EffectiveWhen("presentation=native", "The host selects the Render API type when creating the context."),
            Option("gpu-sw", "Allow software GPU implementations", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-api=opengl || gpu-api=vulkan)", "Controls automatic probing of mpv's native context. The Render API uses the device provided by the host."),
            Option("gpu-dumb-mode", "Simplified GPU rendering", Choice("auto", "yes", "no"), Mpv.Live),
            Option("fbo-format", "Intermediate rendering texture format", Text(), Mpv.Live)
                .Description("Controls internal rendering precision, not the format of the host texture or system swapchain.")
                .EffectiveWhen("renderer=gpu", "The legacy gpu renderer uses this intermediate texture format. With gpu-next, libplacebo manages the format."),
            Option("spirv-compiler", "GLSL to SPIR-V compiler", Choice(), Mpv.RecreateOutput),
        ]),
        Group("Texture resources and caches",
        [
            Option("gpu-tex-pad-x", "Horizontal texture padding", Integer("px"), Mpv.Live)
                .EffectiveWhen("renderer=gpu", "Only affects texture allocation in the legacy gpu renderer."),
            Option("gpu-tex-pad-y", "Vertical texture padding", Integer("px"), Mpv.Live)
                .EffectiveWhen("renderer=gpu", "Only affects texture allocation in the legacy gpu renderer."),
            Option("gpu-shader-cache", "Cache compiled shaders", Toggle(), Mpv.Live),
            Option("gpu-shader-cache-dir", "Shader cache directory", FolderPicker(), Mpv.Live),
        ]),
        Group("Backend extensions and checks",
        [
            Option("libplacebo-opts", "Raw libplacebo rendering options", KeyValues(), Mpv.Live)
                .Description("Intended for debugging upstream. May override regular mpv options. Requires the gpu-next renderer.")
                .EffectiveWhen("renderer=gpu-next", "Requires the gpu-next renderer. The software backend does not use this rendering option."),
            Option("opengl-check-pattern-a", "OpenGL vsync check pattern A", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
            Option("opengl-check-pattern-b", "OpenGL vsync check pattern B", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
        ]),
    ];

    private static ImmutableArray<PageEntry> VideoSoftwareScalingEntries() =>
    [
        Group("libswscale",
        [
            Option("sws-scaler", "Software scaling algorithm", Choice(), Mpv.Live),
            Option("sws-lgb", "Luma Gaussian blur", Slider(0, 100), Mpv.Live),
            Option("sws-cgb", "Chroma Gaussian blur", Slider(0, 100), Mpv.Live),
            Option("sws-ls", "Luma sharpening", Slider(-100, 100), Mpv.Live),
            Option("sws-cs", "Chroma sharpening", Slider(-100, 100), Mpv.Live),
            Option("sws-chs", "Horizontal chroma offset", Integer(), Mpv.Live),
            Option("sws-cvs", "Vertical chroma offset", Integer(), Mpv.Live),
            Option("sws-bitexact", "Bit-exact software conversion", Toggle(), Mpv.Live),
            Option("sws-fast", "Allow faster, less accurate conversion", Toggle(), Mpv.Live),
            Option("sws-allow-zimg", "Allow automatic selection of zimg", Toggle(), Mpv.Live)
                .Description("Selects zimg only when formats and other conditions permit. Once selected, sws options do not affect that conversion."),
        ]),
        Group("zimg",
        [
            Option("zimg-scaler", "zimg luma scaling algorithm", Choice(), Mpv.Live),
            Option("zimg-scaler-param-a", "zimg luma scaling parameter A", FormatValue("default | number"), Mpv.Live),
            Option("zimg-scaler-param-b", "zimg luma scaling parameter B", FormatValue("default | number"), Mpv.Live),
            Option("zimg-scaler-chroma", "zimg chroma scaling algorithm", Choice(), Mpv.Live),
            Option("zimg-scaler-chroma-param-a", "zimg chroma scaling parameter A", FormatValue("default | number"), Mpv.Live),
            Option("zimg-scaler-chroma-param-b", "zimg chroma scaling parameter B", FormatValue("default | number"), Mpv.Live),
            Option("zimg-dither", "zimg dithering algorithm", Choice(), Mpv.Live),
            Option("zimg-threads", "zimg maximum threads", FormatValue("auto | thread count"), Mpv.Live),
            Option("zimg-fast", "Allow simplified zimg conversions", Toggle(), Mpv.Live),
        ]),
    ];

    private static ImmutableArray<PageEntry> VideoPlatformPresentationEntries() =>
    [
        Group("Swapchain and color space negotiation",
        [
            Option("swapchain-depth", "Swapchain depth", Integer("frames"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native", "The host manages the swapchain with the Render API."),
            Option("target-colorspace-hint", "Hint the target color space to the system", Choice("auto", "yes", "no"), Mpv.Live)
                .EffectiveWhen("presentation=native && renderer=gpu-next", "Requires a supported native GPU context. The Render API does not own a display swapchain to send these hints to."),
            Option("target-colorspace-hint-mode", "Color space hint source", Choice("target", "source", "source-dynamic"), Mpv.Live)
                .EffectiveWhen("presentation=native && renderer=gpu-next", "Depends on color space negotiation between the native GPU context and system swapchain."),
            Option("target-colorspace-hint-strict", "Strict system color space hints", Toggle(), Mpv.Live)
                .EffectiveWhen("presentation=native && renderer=gpu-next", "Depends on color space negotiation between the native GPU context and system swapchain."),
            Option("vo-mmcss-profile", "Windows video thread MMCSS profile", Text(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && platform=windows", "Only affects native Windows presentation threads managed by mpv."),
        ]),
        Group("Direct3D 11",
        [
            Option("d3d11-adapter", "D3D11 adapter name", Text(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "The Render API uses the D3D11 device supplied by the host."),
            Option("d3d11-warp", "D3D11 software WARP implementation", Choice("auto", "yes", "no"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "For the native D3D11 context. With the Render API, the host manages the device and swapchain."),
            Option("d3d11-feature-level", "D3D11 feature level", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "For the native D3D11 context. With the Render API, the host manages the device and swapchain."),
            Option("d3d11-exclusive-fs", "D3D11 exclusive fullscreen", Toggle(), Mpv.RecreateOutput)
                .RelatedTo("fullscreen")
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "For the native D3D11 context. With the Render API, the host manages the device and swapchain."),
            Option("d3d11-output-mode", "D3D11 output mode", Choice("auto", "window", "composition"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "For the native D3D11 context. With the Render API, the host manages the device and swapchain."),
            Option("d3d11-flip", "D3D11 flip presentation", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "For the native D3D11 context. With the Render API, the host manages the device and swapchain."),
            Option("d3d11-sync-interval", "D3D11 vsync interval", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "For the native D3D11 context. With the Render API, the host manages the device and swapchain."),
            Option("d3d11-output-format", "D3D11 swapchain pixel format", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "The host specifies the Render API output texture format when creating the texture."),
            Option("d3d11-output-csp", "D3D11 swapchain color space", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=d3d11", "The host manages the system color space with the Render API."),
            Option("d3d11-composition-size", "D3D11 composition surface size", Size(), Mpv.HostManaged),
        ]),
        Group("OpenGL and EGL",
        [
            Option("opengl-es", "Allowed OpenGL context types", Choice("auto", "yes", "no"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
            Option("opengl-pbo", "Use PBOs for texture uploads", Toggle(), Mpv.Live)
                .EffectiveWhen("renderer=gpu && gpu-api=opengl", "Only applies to the OpenGL implementation of the legacy gpu renderer."),
            Option("opengl-swapinterval", "OpenGL vsync interval", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native", "The Render API does not change SwapInterval on the host's OpenGL context."),
            Option("opengl-glfinish", "Wait for GPU completion before swapping", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
            Option("opengl-waitvsync", "Wait for vsync using GLX", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
            Option("opengl-dwmflush", "Windows DWM synchronization", Choice("no", "windowed", "yes", "auto"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
            Option("opengl-rectangle-textures", "Use rectangle textures", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("renderer=gpu && gpu-api=opengl", "Only applies to the OpenGL implementation of the legacy gpu renderer."),
            Option("opengl-early-flush", "Flush OpenGL rendering early", Choice("auto", "yes", "no"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=opengl", "Requires a native OpenGL context and presentation loop managed by mpv."),
            Option("egl-config-id", "EGL configuration ID", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && context-provider=egl", "Requires an EGL context created by mpv. Does not configure a host-supplied Render API context."),
            Option("egl-output-format", "EGL output pixel format", Choice(
                "auto", "rgb8", "rgba8", "rgb10", "rgb10_a2", "rgb16", "rgba16", "rgb16f",
                "rgba16f", "rgb32f", "rgba32f"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && context-provider=egl", "Requires an EGL context created by mpv. Does not configure a host-supplied Render API context."),
        ]),
        Group("ANGLE",
        [
            Option("angle-renderer", "ANGLE renderer", Choice("auto", "d3d11"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=angle", "Only affects ANGLE contexts created by mpv, not ANGLE used internally by the UI framework."),
            Option("angle-d3d11-feature-level", "ANGLE D3D11 feature level", Choice("11_0", "10_1", "10_0", "9_3"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=angle", "Only affects ANGLE contexts created by mpv, not ANGLE used internally by the UI framework."),
            Option("angle-d3d11-warp", "ANGLE software WARP implementation", Choice("auto", "yes", "no"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=angle", "Only affects ANGLE contexts created by mpv, not ANGLE used internally by the UI framework."),
            Option("angle-egl-windowing", "Use ANGLE's built-in window swapchain", Choice("auto", "yes", "no"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=angle", "Only affects ANGLE contexts created by mpv, not ANGLE used internally by the UI framework."),
            Option("angle-flip", "ANGLE flip presentation", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=angle", "Only affects ANGLE contexts created by mpv, not ANGLE used internally by the UI framework."),
        ]),
        Group("Vulkan",
        [
            Option("vulkan-device", "Vulkan device name or UUID", Text(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=vulkan", "Requires a native Vulkan presentation context. The current Render API has no Vulkan target backend."),
            Option("vulkan-swap-mode", "Vulkan swapchain presentation mode", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=vulkan", "Requires a native Vulkan presentation context. The current Render API has no Vulkan target backend."),
            Option("vulkan-queue-count", "Vulkan queue count", Integer("queues"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=vulkan", "Requires a native Vulkan presentation context. The current Render API has no Vulkan target backend."),
            Option("vulkan-async-transfer", "Vulkan asynchronous transfers", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=vulkan", "Requires a native Vulkan presentation context. The current Render API has no Vulkan target backend."),
            Option("vulkan-async-compute", "Vulkan asynchronous compute", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-api=vulkan", "Requires a native Vulkan presentation context. The current Render API has no Vulkan target backend."),
            Option("vulkan-display-display", "Vulkan direct display index", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=displayvk", "Only for the VK_KHR_display direct display context."),
            Option("vulkan-display-mode", "Vulkan direct display mode index", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=displayvk", "Only for the VK_KHR_display direct display context."),
            Option("vulkan-display-plane", "Vulkan direct display plane index", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=displayvk", "Only for the VK_KHR_display direct display context."),
        ]),
        Group("Wayland and X11 presentation",
        [
            Option("wayland-content-type", "Wayland content type hint", Choice("auto", "none", "photo", "video", "game"), Mpv.Live)
                .EffectiveWhen("presentation=native && window-system=wayland", "Only affects mpv's native Wayland windows and presentation protocols."),
            Option("wayland-internal-vsync", "Wayland internal vsync", Choice("no", "auto", "yes"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && window-system=wayland", "Only affects mpv's native Wayland windows and presentation protocols."),
            Option("wayland-present", "Use Wayland presentation feedback", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && window-system=wayland", "Only affects mpv's native Wayland windows and presentation protocols."),
            Option("wayland-disable-vsync", "Disable Wayland vsync (deprecated)", Toggle(), Mpv.RecreateOutput)
                .Description("Replaced by wayland-internal-vsync=no.")
                .EffectiveWhen("presentation=native && window-system=wayland", "Only affects mpv's native Wayland windows and presentation protocols."),
            Option("x11-present", "X11 presentation feedback", Choice("no", "auto", "yes"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && window-system=x11", "Only affects mpv's native X11 presentation."),
        ]),
        Group("DRM direct display",
        [
            Option("drm-device", "DRM device file", FilePicker(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-connector", "DRM display connector", Text(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-mode", "DRM display mode", FormatValue("preferred | highest | mode index | widthxheight[@refresh rate]"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-draw-plane", "DRM drawing plane", FormatValue("primary | overlay | plane index"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-drmprime-video-plane", "DRM PRIME video plane", FormatValue("primary | overlay | plane index"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-format", "DRM framebuffer format", Choice("xrgb8888", "xrgb2101010", "xbgr8888", "xbgr2101010", "rgb565", "yuyv"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-draw-surface-size", "DRM drawing surface size", Size(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
            Option("drm-vrr-enabled", "DRM variable refresh rate", Choice("no", "yes", "auto"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && (gpu-context=drm || vo=drm)", "For DRM/KMS direct display paths."),
        ]),
        Group("macOS and Android rendering",
        [
            Option("macos-force-dedicated-gpu", "Force the dedicated GPU on macOS", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("platform=macos", "Only affects graphics device selection on macOS."),
            Option("cocoa-cb-sw-renderer", "Cocoa software rendering fallback", Choice("auto", "yes", "no"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=cocoa-cb", "Only for mpv's macOS Cocoa callback output, not Render API configuration in other hosts."),
            Option("cocoa-cb-10bit-context", "Cocoa high-precision rendering context", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=cocoa-cb", "Only for mpv's macOS Cocoa callback output, not Render API configuration in other hosts."),
            Option("cocoa-cb-output-csp", "Cocoa layer color space", Choice(
                "auto", "display-p3", "display-p3-hlg", "display-p3-pq", "display-p3-linear",
                "dci-p3", "bt.2020", "bt.2020-linear", "bt.2100-hlg", "bt.2100-pq", "bt.709",
                "srgb", "srgb-linear", "rgb-linear", "adobe"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=cocoa-cb", "Only for mpv's macOS Cocoa callback output, not Render API configuration in other hosts."),
            Option("cocoa-cb-renderer", "Cocoa renderer", Choice("gpu", "gpu-next"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=cocoa-cb", "Only for mpv's macOS Cocoa callback output, not Render API configuration in other hosts."),
            Option("macos-render-timer", "macOS Vulkan frame synchronization timer", Choice("callback", "precise", "system", "feedback"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && gpu-context=macvk", "Only for native Vulkan presentation on macOS."),
            Option("android-surface-size", "Android rendering surface size", Size(), Mpv.HostManaged),
        ]),
    ];

    private static ImmutableArray<PageEntry> VideoOtherOutputEntries() =>
    [
        Group("XVideo",
        [
            Option("xv-adaptor", "XVideo adapter index", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=xv", "Only for the X11 XVideo output driver."),
            Option("xv-port", "XVideo port", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=xv", "Only for the X11 XVideo output driver."),
            Option("xv-ck", "XVideo color key source", Choice("cur", "use", "set"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=xv", "Only for the X11 XVideo output driver."),
            Option("xv-ck-method", "XVideo color key drawing method", Choice("none", "man", "bg", "auto"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=xv", "Only for the X11 XVideo output driver."),
            Option("xv-colorkey", "XVideo color key value", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=xv", "Only for the X11 XVideo output driver."),
            Option("xv-buffers", "XVideo image buffer count", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=xv", "Only for the X11 XVideo output driver."),
        ]),
        Group("VDPAU",
        [
            Option("vo-vdpau-sharpen", "VDPAU sharpening strength", Number(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-denoise", "VDPAU denoising strength", Number(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-chroma-deint", "VDPAU chroma deinterlacing", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-pullup", "VDPAU inverse telecine", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-hqscaling", "VDPAU high-quality scaling level", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-fps", "VDPAU refresh rate override", Number("Hz"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-composite-detect", "VDPAU compositor detection", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-queuetime-windowed", "VDPAU windowed queue time", Integer("ms"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-queuetime-fs", "VDPAU fullscreen queue time", Integer("ms"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-output-surfaces", "VDPAU output surface count", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-colorkey", "VDPAU color key", Color(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
            Option("vo-vdpau-force-yuv", "VDPAU force YUV surfaces", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vdpau", "Only for the X11 VDPAU output driver."),
        ]),
        Group("Legacy Direct3D, SDL, and VA-API",
        [
            Option("vo-direct3d-disable-texture-align", "Direct3D disable texture alignment", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=direct3d", "Only for the legacy Direct3D output driver, distinct from the D3D11 GPU context."),
            Option("vo-direct3d-force-power-of-2", "Direct3D force power-of-two textures", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=direct3d", "Only for the legacy Direct3D output driver, distinct from the D3D11 GPU context."),
            Option("vo-direct3d-texture-memory", "Direct3D texture memory mode", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=direct3d", "Only for the legacy Direct3D output driver, distinct from the D3D11 GPU context."),
            Option("vo-direct3d-swap-discard", "Direct3D discard swap effect", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=direct3d", "Only for the legacy Direct3D output driver, distinct from the D3D11 GPU context."),
            Option("vo-direct3d-exact-backbuffer", "Direct3D exact backbuffer size", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=direct3d", "Only for the legacy Direct3D output driver, distinct from the D3D11 GPU context."),
            Option("sdl-sw", "SDL allow software rendering", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=sdl", "Only for the SDL video output driver."),
            Option("sdl-switch-mode", "SDL switch display mode in fullscreen", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=sdl", "Only for the SDL video output driver."),
            Option("sdl-vsync", "SDL vsync", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=sdl", "Only for the SDL video output driver."),
            Option("vo-vaapi-scaling", "VA-API output scaling algorithm", Choice("default", "fast", "hq", "nla"), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vaapi", "Only for the VA-API video output driver, not general VA-API decoding settings."),
            Option("vo-vaapi-scaled-osd", "VA-API scale OSD to the video size", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("presentation=native && vo=vaapi", "Only for the VA-API video output driver, not general VA-API decoding settings."),
            Option("vo-null-fps", "Null output simulated frame rate", Number("fps"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=null", "Only for the null video output driver."),
        ]),
        Group("True-color terminal output",
        [
            Option("vo-tct-algo", "True-color terminal pixel drawing method", Choice("plain", "half-blocks"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=tct", "Only for the true-color terminal video output driver."),
            Option("vo-tct-width", "True-color terminal output width", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=tct", "Only for the true-color terminal video output driver."),
            Option("vo-tct-height", "True-color terminal output height", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=tct", "Only for the true-color terminal video output driver."),
            Option("vo-tct-256", "Limit true-color terminal output to 256 colors", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=tct", "Only for the true-color terminal video output driver."),
            Option("vo-tct-buffering", "True-color terminal buffering (deprecated)", Choice("pixel", "line", "frame"), Mpv.RecreateOutput)
                .Description("Upstream now writes complete frames to the terminal. This compatibility option is deprecated.")
                .EffectiveWhen("vo=tct", "Only for the true-color terminal video output driver."),
        ]),
        Group("Kitty terminal image output",
        [
            Option("vo-kitty-cols", "Kitty terminal columns", Integer("columns"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-rows", "Kitty terminal rows", Integer("rows"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-width", "Kitty image width", Integer("px"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-height", "Kitty image height", Integer("px"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-left", "Kitty starting column", Integer("columns"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-top", "Kitty starting row", Integer("rows"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-config-clear", "Kitty clear screen on initialization", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-alt-screen", "Kitty alternate screen", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-use-shm", "Kitty shared memory", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
            Option("vo-kitty-auto-multiplexer-passthrough", "Kitty automatic multiplexer passthrough", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=kitty", "Only for the Kitty terminal image output driver."),
        ]),
        Group("Sixel terminal image output",
        [
            Option("vo-sixel-cols", "Sixel terminal columns", Integer("columns"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-rows", "Sixel terminal rows", Integer("rows"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-width", "Sixel image width", Integer("px"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-height", "Sixel image height", Integer("px"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-left", "Sixel starting column", Integer("columns"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-top", "Sixel starting row", Integer("rows"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-pad-x", "Sixel horizontal padding", Integer("px"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-pad-y", "Sixel vertical padding", Integer("px"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-config-clear", "Sixel clear screen on initialization", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-alt-screen", "Sixel alternate screen", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-dither", "Sixel dithering algorithm", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-fixedpalette", "Sixel fixed palette", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-reqcolors", "Sixel requested colors", Integer("colors"), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-threshold", "Sixel palette refresh threshold", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
            Option("vo-sixel-buffered", "Sixel buffered writes (deprecated)", Toggle(), Mpv.RecreateOutput)
                .Description("Upstream now writes complete frames to the terminal. This compatibility option is deprecated.")
                .EffectiveWhen("vo=sixel", "Only for the Sixel terminal image output driver."),
        ]),
        Group("Frame image output driver",
        [
            Option("vo-image-format", "Frame image format", Choice(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-outdir", "Frame image output directory", FolderPicker(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-high-bit-depth", "Preserve high bit depth in frame images", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-tag-colorspace", "Tag frame images with the color space", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-jpeg-quality", "Frame JPEG quality", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-jpeg-source-chroma", "Preserve source chroma sampling in frame JPEGs", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-png-compression", "Frame PNG compression level", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-png-filter", "Frame PNG filter", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-webp-lossless", "Frame WebP lossless encoding", Toggle(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-webp-quality", "Frame WebP quality", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-webp-compression", "Frame WebP compression level", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-jxl-distance", "Frame JPEG XL perceptual distance", Number(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-jxl-effort", "Frame JPEG XL encoding effort", Integer(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-avif-encoder", "Frame AVIF encoder", Text(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-avif-pixfmt", "Frame AVIF pixel format", Text(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
            Option("vo-image-avif-opts", "Frame AVIF encoder options", KeyValues(), Mpv.RecreateOutput)
                .EffectiveWhen("vo=image", "Only configures the frame image video output driver. Regular screenshots use screenshot options."),
        ]),
    ];
}
