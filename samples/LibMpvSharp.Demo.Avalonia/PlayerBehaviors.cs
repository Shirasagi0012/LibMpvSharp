using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LibMpvSharp.Avalonia;

namespace LibMpvSharp.Demo.Avalonia;

public sealed class PlayerBehaviors : AvaloniaObject
{
    public static readonly AttachedProperty<ICommand?> ReadyCommandProperty =
        AvaloniaProperty.RegisterAttached<PlayerBehaviors, MpvVideoView, ICommand?>("ReadyCommand");
    public static readonly AttachedProperty<AvaloniaPlayerViewModel?> SeekSliderProperty =
        AvaloniaProperty.RegisterAttached<PlayerBehaviors, Slider, AvaloniaPlayerViewModel?>("SeekSlider");
    public static readonly AttachedProperty<ICommand?> DropFileCommandProperty =
        AvaloniaProperty.RegisterAttached<PlayerBehaviors, Control, ICommand?>("DropFileCommand");

    static PlayerBehaviors()
    {
        ReadyCommandProperty.Changed.AddClassHandler<MpvVideoView>((view, change) =>
        {
            view.Ready -= OnReady;
            if (change.NewValue is ICommand)
            {
                view.Ready += OnReady;
                if (view.IsReady)
                    OnReady(view, EventArgs.Empty);
            }
        });
        SeekSliderProperty.Changed.AddClassHandler<Slider>((slider, change) =>
        {
            if (change.OldValue is AvaloniaPlayerViewModel previous)
            {
                previous.EndSeek(slider.Value);
                slider.RemoveHandler(InputElement.PointerPressedEvent, BeginSeek);
                slider.ValueChanged -= UpdateSeek;
                slider.RemoveHandler(InputElement.PointerReleasedEvent, EndSeek);
                slider.PointerCaptureLost -= EndSeek;
            }
            if (change.NewValue is AvaloniaPlayerViewModel)
            {
                // Begin before the track handles a click. The slider maps both clicks and drags to Value.
                slider.AddHandler(InputElement.PointerPressedEvent, BeginSeek, RoutingStrategies.Tunnel);
                slider.ValueChanged += UpdateSeek;
                slider.AddHandler(InputElement.PointerReleasedEvent, EndSeek, RoutingStrategies.Tunnel);
                slider.PointerCaptureLost += EndSeek;
            }
        });
        DropFileCommandProperty.Changed.AddClassHandler<Control>((control, change) =>
        {
            control.RemoveHandler(DragDrop.DragOverEvent, OnDragOver);
            control.RemoveHandler(DragDrop.DropEvent, OnDrop);
            if (change.NewValue is ICommand)
            {
                control.AddHandler(DragDrop.DragOverEvent, OnDragOver);
                control.AddHandler(DragDrop.DropEvent, OnDrop);
            }
        });
    }

    public static ICommand? GetReadyCommand(MpvVideoView view) => view.GetValue(ReadyCommandProperty);
    public static void SetReadyCommand(MpvVideoView view, ICommand? value) => view.SetValue(ReadyCommandProperty, value);
    public static AvaloniaPlayerViewModel? GetSeekSlider(Slider slider) => slider.GetValue(SeekSliderProperty);
    public static void SetSeekSlider(Slider slider, AvaloniaPlayerViewModel? value) => slider.SetValue(SeekSliderProperty, value);
    public static ICommand? GetDropFileCommand(Control control) => control.GetValue(DropFileCommandProperty);
    public static void SetDropFileCommand(Control control, ICommand? value) => control.SetValue(DropFileCommandProperty, value);

    private static void OnReady(object? sender, EventArgs e)
    {
        if (sender is MpvVideoView view && GetReadyCommand(view) is { } command && command.CanExecute(null))
            command.Execute(null);
    }

    private static void BeginSeek(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Slider slider && e.GetCurrentPoint(slider).Properties.IsLeftButtonPressed)
            GetSeekSlider(slider)?.BeginSeek();
    }

    private static void UpdateSeek(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (sender is Slider slider && GetSeekSlider(slider) is { IsSeeking: true } player)
            player.UpdateSeekPosition(e.NewValue);
    }

    private static void EndSeek(object? sender, RoutedEventArgs e)
    {
        if (sender is Slider slider)
            GetSeekSlider(slider)?.EndSeek(slider.Value);
    }

    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects &= e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static void OnDrop(object? sender, DragEventArgs e)
    {
        using var item = e.DataTransfer.TryGetFile();
        if (sender is Control control && item is IStorageFile file && file.TryGetLocalPath() is { } path &&
            GetDropFileCommand(control) is { } command && command.CanExecute(path))
        {
            command.Execute(path);
            e.DragEffects = DragDropEffects.Copy;
        }
        else
            e.DragEffects = DragDropEffects.None;
        e.Handled = true;
    }
}
