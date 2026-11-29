using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using NodePulse.ViewModels;
using System;
using System.Threading.Tasks;

namespace NodePulse.Views;

public partial class LaunchView : UserControl
{
    private bool _pulseUp = true;
    private bool _pulseRunning;

    public LaunchView()
    {
        InitializeComponent();
        Loaded += OnLoaded;

        if (LaunchMainBtn != null)
        {
            LaunchMainBtn.PointerPressed += (_, _) => SetLaunchBtnPressed(true);
            LaunchMainBtn.PointerReleased += (_, _) => SetLaunchBtnPressed(false);
            LaunchMainBtn.PointerCaptureLost += (_, _) => SetLaunchBtnPressed(false);
        }
    }

    private void SetLaunchBtnPressed(bool pressed)
    {
        if (LaunchBtnWrap == null) return;

        if (pressed)
        {
            LaunchBtnWrap.RenderTransform =
                Avalonia.Media.Transformation.TransformOperations.Parse(
                    "translateY(0px) scale(0.97)");
        }
        else
        {
            LaunchBtnWrap.ClearValue(Avalonia.Visual.RenderTransformProperty);
        }
    }

    private void OnLoaded(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _ = StartPulseAsync();
    }

    private async Task StartPulseAsync()
    {
        _pulseRunning = true;
        while (_pulseRunning)
        {
            await Task.Delay(1800);
            if (!_pulseRunning) break;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (LaunchBtnWrap?.BoxShadow == null) return;
                var shadows = Avalonia.Media.BoxShadows.Parse(
                    _pulseUp
                        ? "0 12 30 0 #704A90E2"
                        : "0 4 14 0 #304A90E2");
                LaunchBtnWrap.BoxShadow = shadows;
                _pulseUp = !_pulseUp;
            }, DispatcherPriority.Background);
        }
    }

    public LaunchView(LaunchViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }

    private void OnAccountPickerOverlayPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source == sender && DataContext is LaunchViewModel vm)
            vm.CloseAccountPickerCommand.Execute(null);
    }

    private void OnLaunchErrorBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border backdrop &&
            ReferenceEquals(e.Source, backdrop) &&
            DataContext is LaunchViewModel vm)
        {
            vm.CloseLaunchErrorCommand.Execute(null);
        }
    }
}