using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using NodePulse.Services;
using NodePulse.Views;

namespace NodePulse;

public class AppBoot : Application
{
    public override void Initialize()
    {
        try
        {
            var uri = new Uri("avares://NodePulse/Themes/Styles.axaml");
            var dict = (ResourceDictionary)AvaloniaXamlLoader.Load(uri);
            Resources.MergedDictionaries.Add(dict);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[AppBoot] 加载 Themes/Styles.axaml 失败: {ex.Message}");
        }

        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());

        try
        {
            var gUri = new Uri("avares://NodePulse/Themes/GlobalStyles.axaml");
            var gStyles = (Styles)AvaloniaXamlLoader.Load(gUri);
            Styles.Add(gStyles);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[AppBoot] 加载 Themes/GlobalStyles.axaml 失败: {ex.Message}");
        }

        ThemeManager.LoadFromSettings();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        NodePulse.Helpers.PathHelper.EnsureCreated(NodePulse.Helpers.PathHelper.DataDirectory);
        NodePulse.Helpers.PathHelper.EnsureCreated(NodePulse.Helpers.PathHelper.LogsDirectory);
        CurseForgeService.Configure(null);
        MicrosoftAuth.Configure(null);
        VersionScanner.PrepareDefaultFolderOnStartup();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                var splash = new SplashWindow();
                desktop.MainWindow = splash;

                splash.SplashFinished += () =>
                {
                    splash.Hide();
                    var mainWindow = new MainWindow();
                    desktop.MainWindow = mainWindow;
                    mainWindow.Show();
                    mainWindow.Activate();
                    splash.Close();
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[AppBoot] 启动画面加载失败: {ex.Message}");
                desktop.MainWindow = new MainWindow();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}