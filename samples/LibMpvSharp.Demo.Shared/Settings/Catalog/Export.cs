using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Export() => Section("export", "Screenshots and export", pages: [
        Page("screenshots", "Screenshots", [
            Group("Location and naming", [
                Option("screenshot-dir", "Screenshot directory", FolderPicker(), Mpv.Live),
                Option("screenshot-template", "Filename template", Expression(), Mpv.Live),
                Option("screenshot-format", "Image format", Choice(), Mpv.Live)
            ]),
            Group("Pixels and color", [
                Option("screenshot-tag-colorspace", "Tag images with their color space", Toggle(), Mpv.Live),
                Option("screenshot-high-bit-depth", "Use high bit depth", Toggle(), Mpv.Live),
                Option("screenshot-sw", "Use software screenshot capture", Toggle(), Mpv.Live)
            ]),
            Group("JPEG", [
                Option("screenshot-jpeg-quality", "JPEG quality", Integer(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=jpg/jpeg", "Used for JPEG screenshots."),
                Option("screenshot-jpeg-source-chroma", "Preserve source chroma subsampling", Toggle(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=jpg/jpeg", "Used for JPEG screenshots.")
            ]),
            Group("PNG", [
                Option("screenshot-png-compression", "PNG compression level", Integer(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=png", "Used for PNG screenshots."),
                Option("screenshot-png-filter", "PNG row filter", Integer(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=png", "Used for PNG screenshots.")
            ]),
            Group("WebP", [
                Option("screenshot-webp-lossless", "Lossless WebP", Toggle(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=webp", "Used for WebP screenshots."),
                Option("screenshot-webp-quality", "WebP quality", Integer(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=webp", "Used for WebP screenshots."),
                Option("screenshot-webp-compression", "WebP compression level", Integer(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=webp", "Used for WebP screenshots.")
            ]),
            Group("JPEG XL", [
                Option("screenshot-jxl-distance", "Target perceptual distance from source", Number(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=jxl", "Used for JPEG XL screenshots."),
                Option("screenshot-jxl-effort", "Encoding effort", Integer(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=jxl", "Used for JPEG XL screenshots.")
            ]),
            Group("AVIF", [
                Option("screenshot-avif-encoder", "AVIF encoder", Text(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=avif", "Used for AVIF screenshots."),
                Option("screenshot-avif-pixfmt", "Pixel format", Text(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=avif", "Used for AVIF screenshots."),
                Option("screenshot-avif-opts", "Additional encoder options", KeyValues(), Mpv.Live)
                    .EffectiveWhen("screenshot-format=avif", "Used for AVIF screenshots.")
            ])
        ]),
        Page("stream", "Stream and cache export", [
            Group("Export cached ranges", [
                Option("export.dump-cache", "Export a cached time range", ActionEditor(),
                    new CommandBinding<string>("dump-cache", ["start", "end", "filename"])),
                Option("export.dump-ab-cache", "Export the current A–B loop", ActionEditor(),
                    new CommandBinding<string>("ab-loop-dump-cache", ["filename"]))
                    .RelatedTo("ab-loop-a").RelatedTo("ab-loop-b")
            ]),
            Group("Recording and dumping", [
                Option("stream-record", "Record the current media stream", FilePicker(), Mpv.Action)
                    .Description("Records packets from the main input. Seeking or switching tracks can introduce discontinuities. External audio tracks are excluded."),
                Option("stream-dump", "Dump the input byte stream", FilePicker(), Mpv.ExportJob)
                    .Description("Writes the input stream to the destination file when the media opens.")
            ])
        ]),
        Page("pcm", "Audio file output", [
            Group("PCM and WAVE", [
                Option("ao-pcm-file", "Audio output path", FilePicker(), Mpv.ExportJob)
                    .EffectiveWhen("ao=pcm", "Used by the PCM file output driver."),
                Option("ao-pcm-waveheader", "Write a WAVE header", Toggle(), Mpv.ExportJob)
                    .EffectiveWhen("ao=pcm", "Used by the PCM file output driver."),
                Option("ao-pcm-append", "Append to an existing file", Toggle(), Mpv.ExportJob)
                    .EffectiveWhen("ao=pcm", "Used by the PCM file output driver.")
            ])
        ]),
        Page("encoding", "Transcoding jobs", [
            Group("Output container", [
                Option("o", "Output file", FilePicker(), Mpv.ExportJob)
                    .Description("Set before creating the encoding instance. Encoding mode uses dedicated audio and video outputs."),
                Option("of", "Container format", Text(), Mpv.ExportJob),
                Option("ofopts", "Muxer options", KeyValues(), Mpv.ExportJob)
            ]),
            Group("Encoders", [
                Option("ovc", "Video encoder", Text(), Mpv.ExportJob),
                Option("ovcopts", "Video encoder options", KeyValues(), Mpv.ExportJob),
                Option("oac", "Audio encoder", Text(), Mpv.ExportJob),
                Option("oacopts", "Audio encoder options", KeyValues(), Mpv.ExportJob)
            ]),
            Group("Timestamps and metadata", [
                Option("orawts", "Preserve input timestamps", Toggle(), Mpv.ExportJob),
                Option("ocopy-metadata", "Copy input metadata", Toggle(), Mpv.ExportJob),
                Option("oset-metadata", "Metadata fields to write", KeyValues(), Mpv.ExportJob),
                Option("oremove-metadata", "Metadata fields to exclude", OrderedList(), Mpv.ExportJob)
            ])
        ])
    ]);
}
