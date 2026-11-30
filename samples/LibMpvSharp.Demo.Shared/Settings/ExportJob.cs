namespace LibMpvSharp.Demo.Shared.Settings;

internal static class ExportJob
{
    public static async Task RunAsync(string source, KeyValuePair<string, string> output,
        KeyValuePair<string, string>[] options, CancellationToken token)
    {
        if (File.Exists(output.Value))
            throw new IOException("Choose a new output filename to avoid overwriting an existing file.");
        using var player = MpvPlayer.Create(config =>
        {
            if (output.Key != "o")
            {
                config.SetOption("vo", "null");
                config.SetOption("ao", output.Key == "ao-pcm-file" ? "pcm" : "null");
            }
            foreach (var (key, value) in options)
            {
                if (output.Key == "stream-dump" && key != "stream-dump") continue;
                if (output.Key == "ao-pcm-file" && !key.StartsWith("ao-pcm-", StringComparison.Ordinal)) continue;
                if (output.Key == "o" && (key == "stream-dump" || key.StartsWith("ao-pcm-", StringComparison.Ordinal))) continue;
                OptionText.Set(config, PlayerSettingsCatalog.Catalog.ByKey[key].Option, value);
            }
        });
        var client = player.CreateClient();
        var finished = new TaskCompletionSource<MpvEndFileEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.EndFile += (_, end) =>
        {
            if (end.Reason != MpvEndFileReason.Redirect) finished.TrySetResult(end);
        };
        client.Command("loadfile", source);
        var end = await finished.Task.WaitAsync(token).ConfigureAwait(false);
        if (end.Reason != MpvEndFileReason.EndOfFile || !File.Exists(output.Value))
            throw new IOException($"Export ended with {end.Reason} ({end.Error}).");
    }
}
