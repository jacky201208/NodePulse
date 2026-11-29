using Avalonia.Controls;
using Avalonia.Interactivity;
using NodePulse.ViewModels;
using System;

namespace NodePulse.Views;

public partial class MultiplayerView : UserControl
{
    public MultiplayerView()
    {
        InitializeComponent();

        DataContext = MultiplayerViewModel.Instance;
        MultiplayerViewModel.Instance.RefreshCoreState();
        MultiplayerViewModel.Instance.DeclineRequested += OnDeclineRequested;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MultiplayerViewModel vm)
            await vm.EnsureStartedAsync();
    }

    private void OnDetachedFromVisualTree(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        MultiplayerViewModel.Instance.DeclineRequested -= OnDeclineRequested;
    }

    private async void OnDeclineRequested(object? sender, EventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is NodePulse.MainWindow window)
            await window.NavigateToLaunchAsync();
    }

    private async void OnCopyRoomClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MultiplayerViewModel vm) return;
        if (string.IsNullOrEmpty(vm.RoomCode)) return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard != null)
                await clipboard.SetTextAsync(vm.RoomCode);
        }
        catch { }
    }
}