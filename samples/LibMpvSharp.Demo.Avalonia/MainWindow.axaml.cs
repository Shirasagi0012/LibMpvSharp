using Avalonia.Controls;
using LibMpvSharp.Avalonia;

namespace LibMpvSharp.Demo.Avalonia;

public partial class MainWindow : Window
{
    private bool _detaching;
    private bool _released;

    public MainWindow() => InitializeComponent();

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _released) return;
        e.Cancel = true;
        if (_detaching) return;

        _detaching = true;
        var player = VideoView.Player;
        try
        {
            await VideoView.DetachAsync();
            // Let this closing notification return before requesting the final close.
            await Task.Yield();
            _released = true;
            Close();
            if (IsVisible)
                VideoView.SetCurrentValue(MpvVideoView.PlayerProperty, player);
        }
        catch (OperationCanceledException) when (VideoView.Player != null)
        {
            // A new player was attached while the previous one was detaching.
        }
        catch (Exception) when (VideoView.LastError != null)
        {
            // The view exposes the teardown error. Keep the owning window alive.
        }
        finally
        {
            _released = false;
            _detaching = false;
        }
    }
}
