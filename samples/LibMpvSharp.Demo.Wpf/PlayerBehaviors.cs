using System.IO;
using System.Windows;
using System.Windows.Input;
using LibMpvSharp.Wpf;

namespace LibMpvSharp.Demo.Wpf;

public static class PlayerBehaviors
{
    public static readonly DependencyProperty ReadyCommandProperty = DependencyProperty.RegisterAttached(
        "ReadyCommand", typeof(ICommand), typeof(PlayerBehaviors), new PropertyMetadata(null, OnReadyCommandChanged));

    public static ICommand? GetReadyCommand(MpvVideoView view) => (ICommand?)view.GetValue(ReadyCommandProperty);
    public static void SetReadyCommand(MpvVideoView view, ICommand? value) => view.SetValue(ReadyCommandProperty, value);

    private static void OnReadyCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var view = (MpvVideoView)sender;
        view.Ready -= OnReady;
        if (e.NewValue is ICommand)
        {
            view.Ready += OnReady;
            if (view.IsReady)
                OnReady(view, EventArgs.Empty);
        }
    }

    private static void OnReady(object? sender, EventArgs e)
    {
        if (GetReadyCommand((MpvVideoView)sender!) is { } command && command.CanExecute(null))
            command.Execute(null);
    }

    public static readonly DependencyProperty DropFileCommandProperty = DependencyProperty.RegisterAttached(
        "DropFileCommand", typeof(ICommand), typeof(PlayerBehaviors), new PropertyMetadata(null, OnDropFileCommandChanged));

    public static ICommand? GetDropFileCommand(UIElement element) => (ICommand?)element.GetValue(DropFileCommandProperty);
    public static void SetDropFileCommand(UIElement element, ICommand? value) => element.SetValue(DropFileCommandProperty, value);

    private static void OnDropFileCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var element = (UIElement)sender;
        element.PreviewDragOver -= OnFileDrag;
        element.PreviewDrop -= OnFileDrag;
        if (e.NewValue is ICommand)
        {
            element.PreviewDragOver += OnFileDrag;
            element.PreviewDrop += OnFileDrag;
        }
    }

    private static void OnFileDrag(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;

        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if ((e.AllowedEffects & DragDropEffects.Copy) == 0 || paths.FirstOrDefault(File.Exists) is not { } file ||
            GetDropFileCommand((UIElement)sender) is not { } command || !command.CanExecute(file))
            return;

        e.Effects = DragDropEffects.Copy;
        if (e.RoutedEvent == DragDrop.PreviewDropEvent)
            command.Execute(file);
    }
}
