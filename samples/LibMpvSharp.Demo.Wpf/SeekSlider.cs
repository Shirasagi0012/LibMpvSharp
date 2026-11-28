using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace LibMpvSharp.Demo.Wpf;

public static class SeekSlider
{
    public static readonly DependencyProperty PlayerProperty = DependencyProperty.RegisterAttached(
        "Player", typeof(WpfPlayerViewModel), typeof(SeekSlider), new PropertyMetadata(null, OnPlayerChanged));

    public static WpfPlayerViewModel? GetPlayer(Slider slider) => (WpfPlayerViewModel?)slider.GetValue(PlayerProperty);
    public static void SetPlayer(Slider slider, WpfPlayerViewModel? value) => slider.SetValue(PlayerProperty, value);

    private static void OnPlayerChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var slider = (Slider)sender;
        if (e.OldValue is not null)
        {
            slider.PreviewMouseLeftButtonDown -= OnPressed;
            slider.PreviewMouseLeftButtonUp -= OnReleased;
            slider.PreviewMouseMove -= OnMoved;
            slider.ValueChanged -= OnValueChanged;
            slider.LostMouseCapture -= OnLostCapture;
            slider.RemoveHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(OnDragStarted));
            slider.RemoveHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted));
        }
        if (e.NewValue is not null)
        {
            // Slider handles track clicks in its class handler before instance handlers run.
            slider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnPressed), true);
            slider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnReleased), true);
            slider.PreviewMouseMove += OnMoved;
            slider.ValueChanged += OnValueChanged;
            slider.LostMouseCapture += OnLostCapture;
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(OnDragStarted), true);
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted), true);
        }
    }

    private static Track? TrackOf(Slider slider) => slider.Template.FindName("PART_Track", slider) as Track;

    private static void OnPressed(object sender, MouseButtonEventArgs e)
    {
        var slider = (Slider)sender;
        var player = GetPlayer(slider)!;
        player.BeginSeek();
        player.UpdateSeekPosition(slider.Value);
        if (player.IsSeeking && TrackOf(slider)?.Thumb.IsMouseOver == false)
            slider.CaptureMouse();
    }

    private static void OnMoved(object sender, MouseEventArgs e)
    {
        var slider = (Slider)sender;
        if (!slider.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed || TrackOf(slider) is not { } track)
            return;

        // A track click can move Value before WPF arranges the thumb at its new center.
        // Use the start of the rail as the origin for the captured pointer.
        double distance = e.GetPosition(track).X - track.Thumb.ActualWidth / 2;
        double start = track.IsDirectionReversed ? track.Maximum : track.Minimum;
        GetPlayer(slider)!.UpdateSeekPosition(start + track.ValueFromDistance(distance, 0));
    }

    private static void OnReleased(object sender, MouseButtonEventArgs e)
    {
        var slider = (Slider)sender;
        GetPlayer(slider)!.EndSeek(slider.Value);
        if (slider.IsMouseCaptured)
            slider.ReleaseMouseCapture();
    }

    private static void OnDragStarted(object sender, DragStartedEventArgs e) => GetPlayer((Slider)sender)!.BeginSeek();

    private static void OnDragCompleted(object sender, DragCompletedEventArgs e) => EndSeek((Slider)sender);

    private static void OnLostCapture(object sender, MouseEventArgs e) => EndSeek((Slider)sender);

    private static void EndSeek(Slider slider) => GetPlayer(slider)!.EndSeek(slider.Value);

    private static void OnValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (GetPlayer((Slider)sender) is { IsSeeking: true } player)
            player.UpdateSeekPosition(e.NewValue);
    }
}
