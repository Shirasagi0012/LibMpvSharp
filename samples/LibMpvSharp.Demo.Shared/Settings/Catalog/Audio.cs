using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Audio() => Section("audio", "Audio", pages:
    [
        Page("tracks", "Tracks and external audio",
        [
            Group("Track selection",
            [
                Option("alang", "Preferred audio languages", OrderedList(), Mpv.OnNextFile)
                    .Description("List IETF language tags in priority order, such as zh-Hans, ja, en."),
                Option("aid", "Audio track", FormatValue("auto|no|track ID"), Mpv.Live)
                    .Description("auto selects a track; no disables audio. During playback, the reported value is the active track and should not be saved automatically as a global preference.")
                    .RelatedTo("alang"),
            ]),
            Group("External tracks",
            [
                Option("audio-files", "External audio files", FileList(), Mpv.OnNextFile),
                Option("audio-file-auto", "Automatically load matching audio", Choice("no", "exact", "fuzzy", "all"), Mpv.OnNextFile)
                    .Description("Match the exact filename, filenames containing the media name, or all audio in the search directories.")
                    .RelatedTo("audio-exts"),
                Option("audio-file-paths", "Audio search directories", FileList(), Mpv.OnNextFile)
                    .Description("List directories in search order. Relative paths are resolved against the media file."),
                Option("audio-demuxer", "External audio demuxer", Text(), Mpv.OnNextFile)
                    .Description("Applies only to external audio. Prefix the name with + to force the demuxer and skip some detection checks."),
            ]),
        ]),
        Page("loudness", "Volume and loudness",
        [
            Group("Volume and gain",
            [
                Option("volume", "Software volume", SliderWithNumber("%", maxFrom: "volume-max"), Mpv.Live)
                    .Description("100 applies no attenuation or amplification. This controls mpv's internal mixer.")
                    .RelatedTo("volume-max"),
                Option("mute", "Mute", Toggle(), Mpv.Live),
                Option("volume-max", "Maximum software volume", Number("%"), Mpv.Live),
                Option("volume-gain", "Additional gain", Number("dB"), Mpv.Live)
                    .Description("Applied on top of volume and other gain adjustments."),
                Option("volume-gain-min", "Minimum gain", Number("dB"), Mpv.Live),
                Option("volume-gain-max", "Maximum gain", Number("dB"), Mpv.Live),
            ]),
            Group("ReplayGain",
            [
                Option("replaygain", "ReplayGain mode", Choice("no", "track", "album"), Mpv.Live)
                    .Description("Adjust loudness using track or album ReplayGain metadata. Album mode falls back to track gain when album tags are missing."),
                Option("replaygain-preamp", "ReplayGain preamp", Number("dB"), Mpv.Live)
                    .EffectiveWhen("replaygain != no", "Used when ReplayGain is enabled."),
                Option("replaygain-clip", "Allow ReplayGain clipping", Toggle(), Mpv.Live)
                    .Description("When disabled, mpv lowers the gain to prevent clipping.")
                    .EffectiveWhen("replaygain != no", "Used when ReplayGain is enabled."),
                Option("replaygain-fallback", "Gain without ReplayGain tags", Number("dB"), Mpv.Live),
            ]),
            Group("Dynamic range",
            [
                Option("ad-lavc-ac3drc", "AC-3 dynamic range compression", Number(), Mpv.Live)
                    .Description("0 disables compression; 1 applies full compression. Values above 1 up to 6 are experimental. Changes may reinitialize the audio decoder.")
                    .EffectiveWhen("audio-codec == ac3", "Requires an AC-3 track with dynamic range compression metadata."),
            ]),
        ]),
        Page("format", "Channels and sample format",
        [
            Group("Channel layout and mixing",
            [
                Option("audio-channels", "Allowed output channel layouts", FormatValue("auto-safe|auto|layout1,layout2,..."), Mpv.RecreateOutput)
                    .Description("auto-safe uses the system preference or stereo when unavailable. You can list layouts such as 7.1, 5.1, stereo in priority order. The device may select a different layout."),
                Option("ad-lavc-downmix", "Allow decoder downmixing", Toggle(), Mpv.Live)
                    .Description("Ask supported decoders to mix directly to the target channel layout. Changes may reinitialize the decoder.")
                    .RelatedTo("audio-channels"),
                Option("audio-normalize-downmix", "Normalize stereo downmix", Toggle(), Mpv.RecreateOutput)
                    .Description("Reduce clipping when mpv downmixes surround audio to stereo. Does not affect downmixing by the decoder or system mixer."),
            ]),
            Group("Output format",
            [
                Option("audio-samplerate", "Output sample rate", Integer("Hz"), Mpv.RecreateOutput)
                    .Description("0 selects automatically. mpv resamples when the output rate differs from the source."),
                Option("audio-format", "Output sample format", FormatValue("audio sample format supported by the runtime"), Mpv.RecreateOutput)
                    .Description("Set the format passed from the filter chain to the output device. Device compatibility may change the final format."),
            ]),
            Group("Resampling quality",
            [
                Option("audio-resample-filter-size", "Resampling filter length", Integer(), Mpv.RecreateOutput),
                Option("audio-resample-phase-shift", "Polyphase table size exponent", Integer(), Mpv.RecreateOutput)
                    .Description("The table contains 2 raised to this value entries."),
                Option("audio-resample-cutoff", "Resampling cutoff", Number(), Mpv.RecreateOutput)
                    .Description("A fraction of the sample rate. The default depends on the filter length."),
                Option("audio-resample-linear", "Interpolate polyphase entries", Toggle(), Mpv.RecreateOutput),
                Option("audio-swresample-o", "FFmpeg resampler options", KeyValues(), Mpv.RecreateOutput)
                    .Description("AVOptions passed to SwrContext. Affects only resampling performed by mpv."),
                Option("audio-resample-max-output-size", "Maximum resampling batch duration", Number("ms"), Mpv.RecreateOutput)
                    .Description("Limit each batch's audio duration to improve speed-change response. This debugging option does not change the resampling algorithm."),
            ]),
        ]),
        Page("tempo", "Pitch and continuous playback",
        [
            Group("Pitch",
            [
                Option("audio-pitch-correction", "Preserve pitch when changing speed", Toggle(), Mpv.Live)
                    .Description("Automatically insert a pitch-correction filter when playback speed changes. A custom filter chain can replace the default scaletempo2 filter.")
                    .RelatedTo("speed"),
                Option("pitch", "Pitch multiplier", Number("x"), Mpv.Live)
                    .Description("Change pitch without changing playback speed. 2 raises it one octave; 0.5 lowers it one octave. The effective range also depends on the pitch filter.")
                    .RelatedTo("af"),
            ]),
            Group("File transitions",
            [
                Option("gapless-audio", "Gapless audio", Choice("no", "yes", "weak"), Mpv.Live)
                    .Description("yes keeps the first file's device format; weak reopens the device when the decoded format changes. Transitions also depend on buffering and how quickly the next file opens.")
                    .RelatedTo("audio-samplerate"),
            ]),
        ]),
        Page("output", "Output devices",
        [
            Group("Device selection",
            [
                Option("audio-device", "Audio output device", DevicePicker("audio-device-list"), Mpv.RecreateOutput)
                    .Description("auto selects automatically. Choosing a device usually makes forcing an ao driver unnecessary.")
                    .RelatedTo("ao"),
                Option("audio-exclusive", "Exclusive output", Toggle(), Mpv.RecreateOutput)
                    .Description("Only some backends support exclusive mode. Enabling this option does not confirm that the device opened exclusively."),
                Option("audio-fallback-to-null", "Continue silently if the device is unavailable", Toggle(), Mpv.Live)
                    .Description("Fall back to Null audio output if the device cannot be opened."),
                Option("ao", "Force audio output backends", ObjectList(), Mpv.RecreateOutput)
                    .Description("List output drivers in priority order. A trailing comma allows fallback to other drivers. Avoid forcing both ao and audio-device.")
                    .RelatedTo("audio-device"),
            ]),
            Group("Compressed audio passthrough",
            [
                Option("audio-spdif", "Codecs allowed for passthrough", OrderedList(','), Mpv.RecreateOutput)
                    .Description("Codecs: ac3, dts, dts-hd, eac3, truehd, dsd. Used for S/PDIF or HDMI. DSD also requires exclusive output and a DoP-compatible device."),
            ]),
            Group("Buffering and device keepalive",
            [
                Option("audio-buffer", "Minimum output buffer", Number("s"), Mpv.RecreateOutput)
                    .Description("The device may use a larger buffer. Large values slow volume and speed changes; small values may cause dropouts. Intended for diagnosis."),
                Option("audio-stream-silence", "Stream silence while paused or seeking", Toggle(), Mpv.RecreateOutput)
                    .Description("Keep supported devices active to reduce lost audio at startup. Not all backends support this, and it changes synchronization behavior."),
                Option("audio-wait-open", "Delay after opening the device", Number("s"), Mpv.RecreateOutput)
                    .EffectiveWhen("audio-stream-silence == yes", "Used with silence streaming to allow devices that discard initial audio to wake up."),
            ]),
            Group("System audio session",
            [
                Option("audio-client-name", "Audio client name", Text(), Mpv.RecreateOutput),
                Option("audio-set-media-role", "Report media role to the system", Toggle(), Mpv.RecreateOutput)
                    .Description("Tell supported audio servers whether audio or video is playing. This may affect system volume settings saved by media role."),
            ]),
            Group("WASAPI (Windows)",
            [
                Option("wasapi-exclusive-buffer", "Exclusive-mode buffer period", FormatValue("default|min|1–2000000 us"), Mpv.RecreateOutput)
                    .EffectiveWhen("current-ao == wasapi && audio-exclusive == yes", "Used only by WASAPI exclusive output."),
            ]),
            Group("ALSA (Linux)",
            [
                Option("alsa-resample", "Enable ALSA resampling", Toggle(), Mpv.RecreateOutput),
                Option("alsa-mixer-device", "Hardware mixer device", Text(), Mpv.RecreateOutput),
                Option("alsa-mixer-name", "Hardware mixer control name", Text(), Mpv.RecreateOutput),
                Option("alsa-mixer-index", "Hardware mixer control index", Integer(), Mpv.RecreateOutput),
                Option("alsa-non-interleaved", "Use non-interleaved samples", Toggle(), Mpv.RecreateOutput),
                Option("alsa-ignore-chmap", "Ignore device channel mapping", Toggle(), Mpv.RecreateOutput),
                Option("alsa-buffer-time", "Device buffer duration", Integer("us"), Mpv.RecreateOutput),
                Option("alsa-periods", "Device buffer periods", Integer(), Mpv.RecreateOutput),
            ]),
            Group("JACK",
            [
                Option("jack-port", "Target port expression", Text(), Mpv.RecreateOutput),
                Option("jack-name", "JACK client name", Text(), Mpv.RecreateOutput),
                Option("jack-autostart", "Start the JACK server automatically", Toggle(), Mpv.RecreateOutput),
                Option("jack-connect", "Connect output ports automatically", Toggle(), Mpv.RecreateOutput),
                Option("jack-std-channel-layout", "Standard channel layout", Choice("waveext", "any"), Mpv.RecreateOutput),
            ]),
            Group("PulseAudio",
            [
                Option("pulse-host", "PulseAudio server", Text(), Mpv.RecreateOutput),
                Option("pulse-buffer", "PulseAudio buffer duration", FormatValue("native|1–2000 ms"), Mpv.RecreateOutput),
                Option("pulse-latency-hacks", "Enable latency workarounds", Toggle(), Mpv.RecreateOutput),
                Option("pulse-allow-suspended", "Allow suspended outputs", Toggle(), Mpv.RecreateOutput),
            ]),
            Group("PipeWire",
            [
                Option("pipewire-buffer", "PipeWire buffer duration", FormatValue("native|1–2000 ms"), Mpv.RecreateOutput),
                Option("pipewire-remote", "PipeWire remote", Text(), Mpv.RecreateOutput),
                Option("pipewire-volume-mode", "System volume mode", Choice("channel", "global"), Mpv.RecreateOutput),
            ]),
            Group("CoreAudio (macOS)",
            [
                Option("coreaudio-change-physical-format", "Allow changes to the physical device format", Toggle(), Mpv.RecreateOutput),
                Option("coreaudio-spdif-hack", "S/PDIF passthrough workaround", Toggle(), Mpv.RecreateOutput),
            ]),
            Group("AAudio (Android)",
            [
                Option("aaudio-device-id", "Device ID", FormatValue("auto or a 32-bit integer"), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=aaudio", "Used by the AAudio output driver."),
                Option("aaudio-session-id", "Audio session ID", FormatValue("none or a 32-bit integer"), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=aaudio", "Used by the AAudio output driver."),
                Option("aaudio-buffer-capacity", "Buffer capacity", FormatValue("auto or 1–2147483647 frames"), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=aaudio", "Used by the AAudio output driver."),
                Option("aaudio-performance-mode", "Performance mode", Choice("none", "low-latency", "power-saving"), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=aaudio", "Used by the AAudio output driver."),
            ]),
            Group("AudioTrack (Android)",
            [
                Option("audiotrack-pcm-float", "Use floating-point PCM", Toggle(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=audiotrack", "Used by the AudioTrack output driver."),
                Option("audiotrack-session-id", "Audio session ID", Integer(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=audiotrack", "Used by the AudioTrack output driver."),
            ]),
            Group("OpenSL ES (Android)",
            [
                Option("opensles-frames-per-enqueue", "Frames per enqueue", Integer("frames", min: 1, max: 96000), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=opensles", "Used by the OpenSL ES output driver."),
                Option("opensles-buffer-size-in-ms", "Buffer duration", Integer("ms", min: 0, max: 500), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=opensles", "Used by the OpenSL ES output driver."),
            ]),
            Group("OpenAL",
            [
                Option("openal-num-buffers", "OpenAL buffer count", Integer(), Mpv.RecreateOutput),
                Option("openal-num-samples", "Samples per buffer", Integer("samples"), Mpv.RecreateOutput),
                Option("openal-direct-channels", "Map channels directly", Toggle(), Mpv.RecreateOutput),
            ]),
            Group("SDL",
            [
                Option("sdl-buflen", "SDL audio buffer duration", Number("s"), Mpv.RecreateOutput)
                    .Description("A request only. 0 uses the audio system's default."),
            ]),
        ]),
        Page("filters", "Audio filters",
        [
            Group("Processing chain",
            [
                Option("af", "Ordered audio filter chain", FilterChain(), Mpv.Live)
                    .Description("Process filter instances and their parameters in order. Use lavfi for FFmpeg filters. Available filters depend on the runtime build."),
            ]),
        ]),
        Page("decode", "Decoding and queues",
        [
            Group("Audio decoder",
            [
                Option("ad", "Preferred audio decoders", OrderedList(','), Mpv.Live)
                    .Description("List decoder names in priority order. Automatic selection is usually preferable. Changes reinitialize the audio decoder."),
                Option("ad-lavc-threads", "Audio decoding threads", Integer("threads"), Mpv.Live)
                    .Description("0 selects automatically. Threading support depends on the codec. Changes may reinitialize the decoder."),
                Option("ad-lavc-o", "FFmpeg audio decoder options", KeyValues(), Mpv.Live)
                    .Description("AVOptions passed to libavcodec. Changes may reinitialize the decoder."),
            ]),
            Group("Asynchronous decoding queue",
            [
                Option("ad-queue-enable", "Enable the audio decoding queue", Toggle(), Mpv.OnNextFile)
                    .Description("Takes effect after full decoder reinitialization. Queuing increases memory use and may slow seeking."),
                Option("ad-queue-max-bytes", "Maximum queue size", Size(), Mpv.Live),
                Option("ad-queue-max-samples", "Maximum queued samples", Integer("samples"), Mpv.Live),
                Option("ad-queue-max-secs", "Maximum queue duration", Number("s"), Mpv.Live)
                    .Description("0 sets no duration limit. The first queue limit reached takes effect."),
            ]),
        ]),
    ]);
}
