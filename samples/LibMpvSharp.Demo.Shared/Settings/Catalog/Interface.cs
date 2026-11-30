using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Interface() => Section("interface", "Interface and interaction", pages: [
        Page("window", "Window and fullscreen", [
            Group("Display and window state", [
                Option("fullscreen", "Fullscreen", Toggle(), Mpv.HostManaged),
                Option("screen", "Window display", FormatValue("default / display index"), Mpv.HostManaged),
                Option("screen-name", "Window display name", Text(), Mpv.HostManaged),
                Option("fs-screen", "Fullscreen display", FormatValue("all / current / display index"), Mpv.HostManaged),
                Option("fs-screen-name", "Fullscreen display name", Text(), Mpv.HostManaged),
                Option("window-minimized", "Minimize window", Toggle(), Mpv.HostManaged),
                Option("window-maximized", "Maximize window", Toggle(), Mpv.HostManaged),
                Option("native-fs", "Native fullscreen mode", Toggle(), Mpv.HostManaged),
                Option("force-window", "Force a video window", Choice(), Mpv.HostManaged),
                Option("wid", "Parent window handle", Integer(), Mpv.HostManaged)
                    .Description("The player view supplies the native window handle.")
            ]),
            Group("Size and position", [
                Option("geometry", "Initial window geometry", FormatValue("geometry"), Mpv.HostManaged),
                Option("window-scale", "Window scale relative to video size", Number(), Mpv.HostManaged),
                Option("autofit", "Fit window to size", FormatValue("WxH / percentage"), Mpv.HostManaged),
                Option("autofit-larger", "Maximum window size", FormatValue("WxH / percentage"), Mpv.HostManaged),
                Option("autofit-smaller", "Minimum window size", FormatValue("WxH / percentage"), Mpv.HostManaged),
                Option("auto-window-resize", "Resize window to fit video", Toggle(), Mpv.HostManaged),
                Option("keepaspect-window", "Lock window aspect ratio", Toggle(), Mpv.HostManaged),
                Option("force-window-position", "Force initial window position", Toggle(), Mpv.HostManaged),
                Option("hidpi-window-scale", "Scale window for display DPI", Toggle(), Mpv.HostManaged),
                Option("snap-window", "Snap window to screen edges", Toggle(), Mpv.HostManaged)
            ]),
            Group("Appearance, focus, and dragging", [
                Option("title", "Window title template", Expression(), Mpv.HostManaged),
                Option("title-bar", "Show title bar", Toggle(), Mpv.HostManaged),
                Option("border", "Show window borders", Toggle(), Mpv.HostManaged),
                Option("ontop", "Keep window on top", Toggle(), Mpv.HostManaged),
                Option("ontop-level", "Window stacking level", FormatValue("window / system / desktop / integer level"), Mpv.HostManaged),
                Option("on-all-workspaces", "Show on all workspaces", Toggle(), Mpv.HostManaged),
                Option("focus-on", "When to request focus", Choice(), Mpv.HostManaged),
                Option("window-dragging", "Allow window dragging", Toggle(), Mpv.HostManaged),
                Option("cursor-autohide", "Cursor autohide delay", FormatValue("milliseconds / no / always"), Mpv.HostManaged),
                Option("cursor-autohide-fs-only", "Hide cursor only in fullscreen", Toggle(), Mpv.HostManaged)
            ])
        ]),
        Page("input", "Input and shortcuts", [
            Group("Key bindings", [
                Option("input-conf", "Input configuration file", FilePicker(), Mpv.BeforeInit),
                Option("input-default-bindings", "Enable default-level bindings", Toggle(), Mpv.Live),
                Option("input-builtin-bindings", "Load built-in key bindings", Toggle(), Mpv.BeforeInit),
                Option("native-keyrepeat", "Use system key repeat settings", Toggle(), Mpv.Live),
                Option("input-ar-delay", "Key repeat delay", Integer("ms"), Mpv.Live),
                Option("input-ar-rate", "Key repeat rate", Integer("repeats/s"), Mpv.Live),
                Option("input-key-fifo-size", "Key input buffer size", Integer(), Mpv.Live),
                Option("input-vo-keyboard", "Accept keyboard input from the video window", Toggle(), Mpv.Live),
                Option("input-right-alt-gr", "Treat right Alt as AltGr", Toggle(), Mpv.Live),
                Option("input-ime", "Enable input method editor", Toggle(), Mpv.Live)
            ]),
            Group("Pointer, touch, and gamepad", [
                Option("input-cursor", "Accept pointer events", Toggle(), Mpv.Live),
                Option("input-cursor-passthrough", "Pass mouse events through the window", Toggle(), Mpv.Live),
                Option("input-doubleclick-time", "Double-click interval", Integer("ms"), Mpv.Live),
                Option("input-preprocess-wheel", "Preprocess scroll wheel input", Toggle(), Mpv.Live),
                Option("native-touch", "Use native touch events", Toggle(), Mpv.Live),
                Option("input-touch-emulate-mouse", "Emulate mouse input from touch", Toggle(), Mpv.Live),
                Option("input-tablet-emulate-mouse", "Emulate mouse input from a tablet", Toggle(), Mpv.Live),
                Option("input-gamepad", "Accept gamepad input", Toggle(), Mpv.Live)
            ]),
            Group("Drag and drop", [
                Option("drag-and-drop", "Playlist action for dropped files", Choice(), Mpv.Live),
                Option("input-builtin-dragging", "Enable built-in window dragging", Toggle(), Mpv.Live),
                Option("input-builtin-drag-and-drop", "Enable built-in file drops", Toggle(), Mpv.Live),
                Option("input-dragging-deadzone", "Drag threshold", Integer("px"), Mpv.Live)
            ])
        ]),
        Page("osd", "On-screen display (OSD)", [
            Group("Messages and duration", [
                Option("video-osd", "Show messages over video", Toggle(), Mpv.Live),
                Option("osd-level", "Default OSD level", Choice(), Mpv.Live),
                Option("osd-duration", "Message duration", Integer("ms"), Mpv.Live),
                Option("osd-on-seek", "Seek feedback", Choice(), Mpv.Live),
                Option("osd-fractions", "Show fractional seconds", Toggle(), Mpv.Live),
                Option("osd-msg1", "Level 1 message template", Expression(), Mpv.Live),
                Option("osd-msg2", "Level 2 message template", Expression(), Mpv.Live),
                Option("osd-msg3", "Level 3 message template", Expression(), Mpv.Live),
                Option("osd-status-msg", "Status message template", Expression(), Mpv.Live),
                Option("osd-playing-msg", "Playback start message template", Expression(), Mpv.Live),
                Option("osd-playing-msg-duration", "Playback start message duration", Integer("ms"), Mpv.Live),
                Option("osd-playlist-entry", "Playlist entry display text", Choice(), Mpv.Live)
            ]),
            Group("Progress bar and markers", [
                Option("osd-bar", "Show OSD bar", Toggle(), Mpv.Live),
                Option("osd-bar-align-x", "Bar horizontal alignment", Number(), Mpv.Live),
                Option("osd-bar-align-y", "Bar vertical alignment", Number(), Mpv.Live),
                Option("osd-bar-w", "Bar width", Number("%"), Mpv.Live),
                Option("osd-bar-h", "Bar height", Number("%"), Mpv.Live),
                Option("osd-bar-outline-size", "Bar outline width", Number(), Mpv.Live),
                Option("osd-bar-marker-scale", "Marker scale", Number(), Mpv.Live),
                Option("osd-bar-marker-min-size", "Minimum marker size", Number(), Mpv.Live),
                Option("osd-bar-marker-style", "Marker shape", Choice(), Mpv.Live)
            ]),
            Group("Text style", [
                Option("osd-font", "Font family", Text(), Mpv.Live),
                Option("osd-font-size", "Font size", Number(), Mpv.Live),
                Option("osd-bold", "Bold", Toggle(), Mpv.Live),
                Option("osd-italic", "Italic", Toggle(), Mpv.Live),
                Option("osd-spacing", "Letter spacing", Number(), Mpv.Live),
                Option("osd-color", "Text color", Color(), Mpv.Live),
                Option("osd-selected-color", "Selected text color", Color(), Mpv.Live),
                Option("osd-selected-outline-color", "Selected text outline color", Color(), Mpv.Live),
                Option("osd-back-color", "Background and shadow color", Color(), Mpv.Live),
                Option("osd-outline-color", "Outline color", Color(), Mpv.Live),
                Option("osd-outline-size", "Outline width", Number(), Mpv.Live),
                Option("osd-border-style", "Border style", Choice(), Mpv.Live),
                Option("osd-shadow-offset", "Shadow offset", Number(), Mpv.Live),
                Option("osd-blur", "Blur radius", Number(), Mpv.Live)
            ]),
            Group("Layout, fonts, and cache", [
                Option("osd-align-x", "Horizontal alignment", Choice(), Mpv.Live),
                Option("osd-align-y", "Vertical alignment", Choice(), Mpv.Live),
                Option("osd-justify", "Multiline text alignment", Choice(), Mpv.Live),
                Option("osd-margin-x", "Horizontal margin", Number(), Mpv.Live),
                Option("osd-margin-y", "Vertical margin", Number(), Mpv.Live),
                Option("osd-margin-y-offset", "Temporary vertical offset", Number(), Mpv.HostManaged),
                Option("osd-scale", "Overall scale", Number(), Mpv.Live),
                Option("osd-scale-by-window", "Scale with window size", Toggle(), Mpv.Live),
                Option("osd-font-provider", "Font provider", Choice(), Mpv.Live),
                Option("osd-fonts-dir", "Additional font directory", FolderPicker(), Mpv.Live),
                Option("osd-shaper", "Text shaping", Choice(), Mpv.Live),
                Option("osd-glyph-limit", "Maximum cached glyphs", Integer(), Mpv.Live),
                Option("osd-bitmap-max-size", "Bitmap cache size", Integer("MB"), Mpv.Live),
                Option("osd-prune-delay", "Event cleanup delay", Number("s"), Mpv.Live),
                Option("force-rgba-osd-rendering", "Force RGBA OSD rendering", Toggle(), Mpv.Live)
            ])
        ]),
        Page("builtin", "Built-in mpv interface", [
            Group("Controller and interactive scripts", [
                Option("osc", "Enable on-screen controller", Toggle(), Mpv.BeforeInit),
                Option("load-console", "Load console", Toggle(), Mpv.BeforeInit),
                Option("load-commands", "Load command palette", Toggle(), Mpv.BeforeInit),
                Option("load-select", "Load selection menu", Toggle(), Mpv.BeforeInit),
                Option("load-context-menu", "Load context menu", Toggle(), Mpv.BeforeInit),
                Option("load-positioning", "Load positioning script", Toggle(), Mpv.BeforeInit)
            ])
        ]),
        Page("system", "System integration", [
            Group("System media controls and clipboard", [
                Option("input-media-keys", "Listen for system media keys", Toggle(), Mpv.Live),
                Option("media-controls", "Register system media controls", Toggle(), Mpv.Live),
                Option("clipboard-backends", "Clipboard backend priority", ObjectList(), Mpv.Live),
                Option("clipboard-monitor", "Monitor clipboard changes", Toggle(), Mpv.Live),
                Option("clipboard-xwayland", "Allow X11 clipboard access on Wayland", Toggle(), Mpv.Live),
                Option("stop-screensaver", "Inhibit screensaver", Choice(), Mpv.Live)
            ]),
            Group("Windows integration", [
                Option("window-corners", "Window corner style", Choice(), Mpv.HostManaged)
                    .EffectiveWhen("platform=windows", "Applies when mpv manages the native window on Windows."),
                Option("backdrop-type", "Window backdrop material", Choice(), Mpv.HostManaged)
                    .EffectiveWhen("platform=windows", "Applies when mpv manages the native window on Windows."),
                Option("window-affinity", "Screen capture policy", Choice(), Mpv.HostManaged)
                    .EffectiveWhen("platform=windows", "Applies when mpv manages the native window on Windows."),
                Option("taskbar-progress", "Show playback progress in the taskbar", Toggle(), Mpv.HostManaged)
                    .EffectiveWhen("platform=windows", "Applies when mpv manages the native window on Windows."),
                Option("show-in-taskbar", "Show window in the taskbar", Toggle(), Mpv.HostManaged)
                    .EffectiveWhen("platform=windows", "Applies when mpv manages the native window on Windows.")
            ]),
            Group("X11 windows", [
                Option("x11-name", "X11 window class", Text(), Mpv.HostManaged)
                    .EffectiveWhen("window-system=x11", "Handled by the native X11 video window."),
                Option("x11-netwm", "Use extended window manager hints", Choice("auto", "no", "yes"), Mpv.HostManaged)
                    .EffectiveWhen("window-system=x11", "Handled by the native X11 video window."),
                Option("x11-bypass-compositor", "Request compositor bypass", Choice("no", "yes", "fs-only", "never"), Mpv.HostManaged)
                    .EffectiveWhen("window-system=x11", "Handled by the native X11 video window."),
                Option("x11-wid-title", "Set embedded window title", Toggle(), Mpv.HostManaged)
                    .EffectiveWhen("window-system=x11", "Handled by the native X11 video window.")
            ]),
            Group("Wayland windows", [
                Option("wayland-app-id", "Wayland application ID", Text(), Mpv.HostManaged)
                    .EffectiveWhen("window-system=wayland", "Handled by the native Wayland video window."),
                Option("wayland-configure-bounds", "Respect compositor size bounds", Choice("auto", "no", "yes"), Mpv.HostManaged)
                    .EffectiveWhen("window-system=wayland", "Handled by the native Wayland video window."),
                Option("wayland-edge-pixels-pointer", "Pointer resize border width", Integer("px"), Mpv.HostManaged)
                    .EffectiveWhen("window-system=wayland", "Handled by the native Wayland video window."),
                Option("wayland-edge-pixels-touch", "Touch resize border width", Integer("px"), Mpv.HostManaged)
                    .EffectiveWhen("window-system=wayland", "Handled by the native Wayland video window."),
                Option("wayland-session", "Wayland session ID", Text(), Mpv.HostManaged)
                    .EffectiveWhen("window-system=wayland", "Handled by the native Wayland video window.")
            ]),
            Group("macOS windows", [
                Option("macos-title-bar-appearance", "Title bar appearance", Choice(
                    "auto", "aqua", "darkAqua", "vibrantLight", "vibrantDark", "aquaHighContrast",
                    "darkAquaHighContrast", "vibrantLightHighContrast", "vibrantDarkHighContrast"), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-title-bar-material", "Title bar material", Choice(
                    "titlebar", "selection", "menu", "popover", "sidebar", "headerView", "sheet",
                    "windowBackground", "hudWindow", "fullScreen", "toolTip", "contentBackground",
                    "underWindowBackground", "underPageBackground", "dark", "light", "mediumLight",
                    "ultraDark"), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-title-bar-color", "Title bar color", Color(), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-fs-animation-duration", "Fullscreen transition duration", FormatValue("default / milliseconds"), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-app-activation-policy", "Application activation policy", Choice("regular", "accessory", "prohibited"), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-geometry-calculation", "Screen area for window placement", Choice("visible", "whole"), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-menu-shortcuts", "Enable system menu shortcuts", Toggle(), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration."),
                Option("macos-bundle-path", "Additional app bundle search paths", FileList(), Mpv.HostManaged)
                    .EffectiveWhen("platform=macos", "Applies to mpv's macOS app and window integration.")
            ])
        ])
    ]);
}
