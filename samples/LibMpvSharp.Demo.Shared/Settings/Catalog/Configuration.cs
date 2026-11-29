using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Configuration() => Section("configuration", "Configuration and extensions", pages: [
        Page("files", "Configuration files", [
            Group("Configuration sources", [
                Option("config", "Load mpv configuration files", Toggle(), Mpv.BeforeInit)
                    .Description("Disabled by default in embedded players. Enable this to use a dedicated configuration directory."),
                Option("config-dir", "Configuration directory", FolderPicker(), Mpv.BeforeInit),
                Option("include", "Load a configuration file", FilePicker(), Mpv.Action)
                    .Description("An explicit load action calls mpv_load_config_file at runtime."),
                Option("use-filedir-conf", "Load configuration from the media directory", Toggle(), Mpv.OnNextFile),
                Option("player-operation-mode", "Startup mode", Choice(), Mpv.BeforeInit)
            ])
        ]),
        Page("profiles", "Profiles and automatic rules", [
            Group("Profile definition", [
                Option("profile.desc", "Profile description", Text(), new ProfileFieldBinding<string>("profile-desc")),
                Option("profile.condition", "Automatic profile condition", Expression(), new ProfileFieldBinding<string>("profile-cond")),
                Option("profile.restore", "Restore settings when the profile is deactivated", Choice("default", "copy", "copy-equal"),
                    new ProfileFieldBinding<string>("profile-restore"))
            ]),
            Group("Apply and restore", [
                Option("profile", "Apply named profiles", OrderedList(), Mpv.Action)
                    .Description("Profiles apply in list order and can change multiple options at once."),
                Option("load-auto-profiles", "Load automatic profile script", Choice(), Mpv.BeforeInit),
                Option("reset-on-next-file", "Options to reset on the next file", OrderedList(), Mpv.OnNextFile)
            ])
        ]),
        Page("scripts", "Scripts and plugins", [
            Group("Extensions and their options", [
                Option("load-scripts", "Load the scripts directory automatically", Toggle(), Mpv.BeforeInit),
                Option("scripts", "Additional scripts and plugins", FileList(), Mpv.BeforeInit),
                Option("script-opts", "Script options", KeyValues(), Mpv.Live)
                    .Description("Each entry pairs a script-prefixed key with a value. Third-party scripts can define their own keys and decide when to reread them.")
            ])
        ]),
        Page("external", "External control", [
            Group("IPC and startup commands", [
                Option("input-ipc-server", "IPC server address", Text(), Mpv.BeforeInit),
                Option("input-ipc-client", "Existing IPC connection", FormatValue("fd://N"), Mpv.BeforeInit),
                Option("input-commands", "Commands to run at startup", OrderedList(), Mpv.BeforeInit)
            ])
        ])
    ]);
}
