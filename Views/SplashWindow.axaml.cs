using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace NodePulse.Views;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        TryLoadLogo();
        Loaded += OnLoaded;
    }

    private void TryLoadLogo()
    {
        try
        {
            LogoImage.Source = new Bitmap(
                AssetLoader.Open(new Uri("avares://NodePulse/Assets/Logo.png")));
        }
        catch
        {
            try
            {
                LogoImage.Source = new Bitmap(
                    AssetLoader.Open(new Uri("avares://NodePulse/Assets/app.ico")));
            }
            catch { }
        }
    }

    private void OnLoaded(object? sender, EventArgs e)
    {
        _ = RunSplashAsync();
    }

    public event Action? SplashFinished;

    private async Task RunSplashAsync()
    {
        if (LogoImage.Source is null)
        {
            Dispatcher.UIThread.Post(() => SplashFinished?.Invoke());
            return;
        }

        await Task.Delay(1500);

        Dispatcher.UIThread.Post(() => SplashFinished?.Invoke());
    }
}