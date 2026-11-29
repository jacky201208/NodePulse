using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using NodePulse.ViewModels;

namespace NodePulse.Views;

public partial class GlobalSettingsView : UserControl
{
    public GlobalSettingsView()
    {
        InitializeComponent();
    }

    public GlobalSettingsView(GlobalSettingsViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }

    private void OnTabScrollPointerWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not ScrollViewer scroll) return;

        var delta = Math.Abs(e.Delta.Y) > 0.001 ? e.Delta.Y : e.Delta.X;
        if (Math.Abs(delta) < 0.001) return;

        var maxOffset = Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
        if (maxOffset <= 0) return;

        var step = Math.Abs(delta) >= 1 ? delta : delta * 50;
        var newOffset = Math.Clamp(scroll.Offset.X - step * 60, 0, maxOffset);

        scroll.Offset = new Vector(newOffset, scroll.Offset.Y);
        e.Handled = true;
    }

    private void OnCacheDialogBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border backdrop &&
            ReferenceEquals(e.Source, backdrop) &&
            DataContext is GlobalSettingsViewModel vm)
        {
            vm.CancelClearCacheCommand.Execute(null);
        }
    }
}