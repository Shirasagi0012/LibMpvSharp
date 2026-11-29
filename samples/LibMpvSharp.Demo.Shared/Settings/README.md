# Demo player settings

`PlayerSettingsCatalog.Catalog` exposes the ordered navigation tree. `Catalog.ByKey["volume"]` returns the section, page, group, and option in a single lookup. Each canonical mpv option has one location. References such as `RelatedTo("volume-max")` connect settings across the tree.

## Pages

| Section | Pages |
| --- | --- |
| Playback | Start and finish, Playlist and looping, Playback range and speed, Seeking and chapters, Tracks and program arrangement, Clocks and synchronization, History and resume |
| Media sources and loading | Files and directories, Associated resources and media information, Online media extraction, Network connections, Cache and read-ahead, Format detection and demuxing, Discs and digital television |
| Video | Video tracks and decoding, Image size and framing, Spatial scaling and image quality, Filters and shaders, Color management and HDR, Frame interpolation and dropping, Rendering and presentation |
| Audio | Tracks and external audio, Volume and loudness, Channels and sample format, Pitch and continuous playback, Output devices, Audio filters, Decoding and queues |
| Subtitles | Tracks and external subtitles, Position and scale, Text styling, Script styling and compatibility, Timing and content, Bitmap subtitles, Compositing and rendering |
| Interface and interaction | Window and fullscreen, Input and shortcuts, On-screen display (OSD), Built-in mpv interface, System integration |
| Screenshots and export | Screenshots, Stream and cache export, Audio file output, Transcoding jobs |
| Configuration and extensions | Configuration files, Profiles and automatic rules, Scripts and plugins, External control |
| Diagnostics | Logging and tracing, Performance and script diagnostics, Input testing, Output testing and simulation, Terminal, Version and build capabilities |

Playback covers the timeline and rules that span tracks. Video, audio, and subtitles cover track preferences, decoding, processing, and output. Sources follows media from opening an input through demuxing. Screenshots and export brings together operations that write media files, including PCM output and transcoding. Each section has a declaration in [Catalog](Catalog/).

## Reading an option

```csharp
Option("volume", "Software volume", SliderWithNumber("%", maxFrom: "volume-max"), Mpv.Live)
    .RelatedTo("volume-max")
```

The editor is a slider with numeric input. It commits at the end of an edit and takes its upper bound from another setting. `Mpv.Live` describes when the player can apply the change. Other editors represent mpv-specific values such as `auto`, `no`, and `inf`, or preserve order, labels, and repeated parameters in a filter chain.

| Binding | Intended behavior |
| --- | --- |
| `Mpv.Live` / `Mpv.OnNextFile` | Apply during playback / use when opening the next file |
| `Mpv.BeforeInit` / `Mpv.RecreateOutput` | Supply before core initialization / coordinate an output change |
| `Mpv.HostManaged` | Let the embedded player coordinate window, presentation, or session state |
| `Mpv.Action` / `Mpv.ExportJob` / `Mpv.InspectOnly` | Run on explicit request / configure an export job / inspect diagnostic information |
| `HostBinding<T>` / `ProfileFieldBinding<T>` / `CommandBinding<T>` | Address a host setting / a profile file field / an mpv command with arguments |

These bindings describe the demo's intended application policy. `EffectiveWhen` stores a condition and its explanation as text. Runtime state, device availability, and uncommitted edits belong to the player integration.
