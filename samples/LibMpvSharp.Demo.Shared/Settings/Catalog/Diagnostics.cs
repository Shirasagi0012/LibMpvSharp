using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Diagnostics() => Section("diagnostics", "Diagnostics", pages: [
        Page("log", "Logging and tracing", [
            Group("Log output", [
                Option("log-file", "Log file", FilePicker(), Mpv.Live),
                Option("msg-level", "Log levels by module", KeyValues(), Mpv.Live),
                Option("msg-module", "Show module names", Toggle(), Mpv.Live),
                Option("msg-time", "Show log timestamps", Toggle(), Mpv.Live)
            ])
        ]),
        Page("performance", "Performance and script diagnostics", [
            Group("Statistics and scheduling", [
                Option("dump-stats", "Raw performance statistics file", FilePicker(), Mpv.Live),
                Option("load-stats-overlay", "Load statistics overlay", Toggle(), Mpv.BeforeInit),
                Option("js-memory-report", "Report script memory usage", Toggle(), Mpv.Live),
                Option("gpu-debug", "Enable GPU debug output", Toggle(), Mpv.RecreateOutput),
                Option("force-render", "Render while the window is hidden", Toggle(), Mpv.Live)
                    .EffectiveWhen("vo=x11/wayland/macvk", "Applies to video outputs that can skip rendering when the window is hidden."),
                Option("priority", "Process scheduling priority", Choice(), Mpv.Live)
            ])
        ]),
        Page("input", "Input testing", [
            Group("Key and command inspection", [
                Option("input-test", "Start in input test mode", Toggle(), Mpv.BeforeInit),
                Option("input-keylist", "List supported keys", ActionEditor(), Mpv.InspectOnly),
                Option("input-cmdlist", "List input commands", ActionEditor(), Mpv.InspectOnly)
            ])
        ]),
        Page("output", "Output testing and simulation", [
            Group("Simulated audio device", [
                Option("ao-null-untimed", "Disable clock throttling", Toggle(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-buffer", "Simulated device buffer duration", Number("s"), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-outburst", "Samples per batch", Integer(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-speed", "Simulated clock speed", Number(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-latency", "Simulated latency", Number("s"), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-broken-eof", "Simulate broken end-of-file handling", Toggle(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-broken-delay", "Simulate incorrect latency reports", Toggle(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-channel-layouts", "Supported channel layouts", OrderedList(','), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior."),
                Option("ao-null-format", "Simulated device sample format", Text(), Mpv.RecreateOutput)
                    .EffectiveWhen("ao=null", "The null audio output uses this setting to simulate device behavior.")
            ])
        ]),
        Page("terminal", "Terminal", [
            Group("Console and text output", [
                Option("terminal", "Enable terminal output", Toggle(), Mpv.Live),
                Option("input-terminal", "Read terminal input", Toggle(), Mpv.BeforeInit),
                Option("quiet", "Reduce terminal output", Toggle(), Mpv.Live),
                Option("really-quiet", "Suppress terminal output", Toggle(), Mpv.Live),
                Option("msg-color", "Colorize log output", Toggle(), Mpv.Live),
                Option("term-osd", "Show OSD in the terminal", Choice(), Mpv.Live),
                Option("term-osd-bar", "Show a terminal progress bar", Toggle(), Mpv.Live),
                Option("term-osd-bar-chars", "Progress bar characters", Text(), Mpv.Live),
                Option("term-show-tracks", "Print track list", Choice(), Mpv.Live),
                Option("term-show-editions", "Print edition list", Choice(), Mpv.Live),
                Option("term-playing-msg", "Playback start message", Expression(), Mpv.Live),
                Option("term-status-msg", "Terminal status line template", Expression(), Mpv.Live),
                Option("term-title", "Terminal window title", Expression(), Mpv.Live)
            ])
        ]),
        Page("capabilities", "Version and build capabilities", [
            Group("Command-line queries", [
                Option("v", "Increase command-line verbosity", ActionEditor(), Mpv.InspectOnly),
                Option("version", "Show mpv version", ActionEditor(), Mpv.InspectOnly),
                Option("help", "Show command-line help", Text(), Mpv.InspectOnly),
                Option("list-options", "List options supported by this build", ActionEditor(), Mpv.InspectOnly),
                Option("list-properties", "List player properties", ActionEditor(), Mpv.InspectOnly),
                Option("list-protocols", "List stream protocols", ActionEditor(), Mpv.InspectOnly),
                Option("show-profile", "Show contents of a named profile", Text(), Mpv.InspectOnly)
            ]),
            Group("Windows player registration", [
                Option("register", "Register the mpv command-line player", ActionEditor(), Mpv.InspectOnly)
                    .EffectiveWhen("platform=windows", "Available through the mpv command-line player's Windows registration facility."),
                Option("register-rpath", "Additional DLL search path for registration", Text(), Mpv.InspectOnly)
                    .EffectiveWhen("platform=windows", "Available through the mpv command-line player's Windows registration facility."),
                Option("unregister", "Unregister the player", ActionEditor(), Mpv.InspectOnly)
                    .EffectiveWhen("platform=windows", "Available through the mpv command-line player's Windows registration facility.")
            ])
        ])
    ]);
}
