using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodePulse.Helpers;
using NodePulse.Models;
using NodePulse.Services;
using NodePulse.ViewModels;
using NodePulse.Views;
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace NodePulse;

public partial class MainWindow : Window
{
    private readonly IDialogService _dialogService;
    private readonly MainWindowViewModel _mainVm;
    private readonly SemaphoreSlim _switchSemaphore = new SemaphoreSlim(1, 1);
    private CancellationTokenSource? _toastCts;
    private LaunchViewModel? _launchVm;
    private InstanceViewModel? _instanceVm;
    private AccountViewModel? _accountVm;
    private GlobalSettingsViewModel? _globalSettingsVm;

    private static readonly Avalonia.Media.Transformation.TransformOperations
        ToastHidden = Avalonia.Media.Transformation.TransformOperations
            .Parse("translateY(20px)");

    private static readonly Avalonia.Media.Transformation.TransformOperations
        ToastVisible = Avalonia.Media.Transformation.TransformOperations
            .Parse("translateY(0px)");

    private static readonly Avalonia.Media.Transformation.TransformOperations
        PageIncoming = Avalonia.Media.Transformation.TransformOperations
            .Parse("translateY(40px)");

    private static readonly Avalonia.Media.Transformation.TransformOperations
        PageSettled = Avalonia.Media.Transformation.TransformOperations
            .Parse("translateY(0px)");

    private Border? _rootBorder;

    public MainWindow()
    {
        InitializeComponent();

        RestoreWindowSize();

        _rootBorder = this.FindControl<Border>("RootBorder");

        _dialogService = new AvaloniaDialogService(this);

        _mainVm = new MainWindowViewModel(_dialogService);
        _mainVm.NavigationRequested += async (view) => await SwitchPageAsync(view);

        DataContext = DownloadViewModel.Instance;

        DownloadViewModel.Instance.NotificationRequested += ShowToast;
        DownloadViewModel.Instance.PropertyChanged += OnDownloadVmPropertyChanged;

        DownloadViewModel.Instance.InjectDialogService(_dialogService);
        DownloadViewModel.Instance.InjectNotificationHandler(ShowToast);

        TitleBarDragArea.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

            if (e.Source is Control control)
            {
                var btn = control.FindAncestorOfType<Button>();
                if (btn != null) return;
            }

            BeginMoveDrag(e);
        };

        BtnMin.Click += async (_, _) => await MinimizeWithAnimationAsync();
        BtnClose.Click += (_, _) => Close();

        UpdateLaterBtn.Click += OnUpdateLaterClick;
        UpdateNotesBtn.Click += OnUpdateNotesClick;
        UpdateNowBtn.Click += OnUpdateNowClick;

        Closing += OnWindowClosing;

        NavLaunch.Click += async (_, _) => await SwitchPageAsync(nameof(LaunchView));
        NavInstance.Click += async (_, _) => await SwitchPageAsync(nameof(InstanceView));
        NavDownload.Click += async (_, _) => await SwitchPageAsync(nameof(DownloadView));
        NavMultiplayer.Click += async (_, _) => await SwitchPageAsync(nameof(MultiplayerView));
        NavAccount.Click += async (_, _) => await SwitchPageAsync(nameof(AccountView));
        NavGlobalSettings.Click += async (_, _) => await SwitchPageAsync(nameof(GlobalSettingsView));
        NavAbout.Click += async (_, _) => await SwitchPageAsync(nameof(AboutView));

        _ = SwitchPageAsync(nameof(LaunchView));

        Loaded += OnMainWindowLoaded;
    }

    private void OnDownloadVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DownloadViewModel.IsContentFullscreen))
            ApplyContentAreaLayout();
        else if (e.PropertyName == nameof(DownloadViewModel.IsConfiguring))
            PlayConfigOverlayEntrance();
    }

    private int _configOverlayToken;

    private void PlayConfigOverlayEntrance()
    {
        var overlay = ConfigOverlay;
        if (overlay == null) return;

        var hidden = TransformOperations.Parse("translateX(56px)");
        var settled = TransformOperations.Parse("translateX(0px)");

        if (DownloadViewModel.Instance.IsConfiguring != true)
        {
            _configOverlayToken++;
            overlay.Opacity = 0;
            overlay.RenderTransform = hidden;
            return;
        }

        overlay.Opacity = 0;
        overlay.RenderTransform = hidden;

        int token = ++_configOverlayToken;
        Dispatcher.UIThread.Post(() =>
        {
            if (token != _configOverlayToken) return;

            overlay.Opacity = 1;
            overlay.RenderTransform = settled;
        }, DispatcherPriority.Loaded);
    }

    private void ApplyContentAreaLayout()
    {
        if (ContentArea == null) return;

        bool fullscreen = DownloadViewModel.Instance.IsContentFullscreen;

        // 详情页全屏时让内容区横向铺满整个窗口（覆盖左侧侧边栏）
        Grid.SetColumn(ContentArea, fullscreen ? 0 : 1);
        Grid.SetColumnSpan(ContentArea, fullscreen ? 2 : 1);
    }

    private async void OnMainWindowLoaded(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        Loaded -= OnMainWindowLoaded;

        if (_rootBorder != null)
        {
            _rootBorder.Opacity = 1;
            _rootBorder.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("scale(1)");
        }

        DownloadPanel?.Classes.Add("animReady");
        FloatingProgressBtn?.Classes.Add("animReady");

        await CheckUpdateOnStartupAsync();
    }

    private UpdateInfo? _pendingUpdateInfo;

    private async Task CheckUpdateOnStartupAsync()
    {
        try
        {
            if (!GlobalSettings.Load().AutoCheckUpdate) return;

            var info = await UpdateService.CheckForUpdatesAsync();
            if (info == null) return;

            _pendingUpdateInfo = info;

            UpdateVersionText.Text =
                $"新版本 v{info.Version} 已发布（当前版本 v{UpdateService.CurrentVersion}）";

            var notes = info.ReleaseNotes?.Trim();
            UpdateNotesText.Text = string.IsNullOrEmpty(notes) ? "该版本暂无更新说明。" : notes;

            UpdateNotesPanel.IsVisible = false;
            UpdateNotesBtn.Content = "查看更新日志";
            UpdateButtonPanel.IsVisible = true;
            UpdateProgressPanel.IsVisible = false;
            UpdateProgressBar.Value = 0;
            UpdateNowBtn.Content = "更新";

            UpdateOverlay.IsVisible = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Update] 检查更新异常: {ex.Message}");
        }
    }

    private void OnUpdateLaterClick(object? sender, RoutedEventArgs e)
    {
        UpdateOverlay.IsVisible = false;
    }

    private void OnUpdateNotesClick(object? sender, RoutedEventArgs e)
    {
        var show = !UpdateNotesPanel.IsVisible;
        UpdateNotesPanel.IsVisible = show;
        UpdateNotesBtn.Content = show ? "收起更新日志" : "查看更新日志";
    }

    private async void OnUpdateNowClick(object? sender, RoutedEventArgs e)
    {
        if (_pendingUpdateInfo == null) return;

        UpdateButtonPanel.IsVisible = false;
        UpdateProgressPanel.IsVisible = true;
        UpdateProgressText.Text = "正在准备下载...";

        UpdateService.StageChanged += OnUpdateStageChanged;
        UpdateService.DownloadProgressChanged += OnUpdateProgressChanged;

        try
        {
            await UpdateService.DownloadAndApplyUpdateAsync(_pendingUpdateInfo);
        }
        catch (Exception ex)
        {
            UpdateProgressText.Text = $"更新失败：{ex.Message}";
            UpdateProgressPanel.IsVisible = false;
            UpdateButtonPanel.IsVisible = true;
            UpdateNowBtn.Content = "重试";
        }
        finally
        {
            UpdateService.StageChanged -= OnUpdateStageChanged;
            UpdateService.DownloadProgressChanged -= OnUpdateProgressChanged;
        }
    }

    private void OnUpdateStageChanged(UpdateStage stage, string message)
    {
        Dispatcher.UIThread.Post(() => UpdateProgressText.Text = message);
    }

    private void OnUpdateProgressChanged(double percent)
    {
        Dispatcher.UIThread.Post(() => UpdateProgressBar.Value = percent);
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        SaveWindowSize();

        try
        {
            MultiplayerViewModel.Current?.Shutdown();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void RestoreWindowSize()
    {
        try
        {
            var g = GlobalSettings.Load();

            double maxWidth = 3840;
            double maxHeight = 2160;

            var screen = Screens.Primary;
            if (screen != null)
            {
                maxWidth = screen.WorkingArea.Width / screen.Scaling;
                maxHeight = screen.WorkingArea.Height / screen.Scaling;
            }

            Width = Math.Clamp(g.WindowWidth, MinWidth, Math.Max(MinWidth, maxWidth));
            Height = Math.Clamp(g.WindowHeight, MinHeight, Math.Max(MinHeight, maxHeight));
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private void SaveWindowSize()
    {
        try
        {
            if (WindowState != WindowState.Normal)
                return;

            double width = Width;
            double height = Height;

            if (double.IsNaN(width) || width <= 0)
                width = ClientSize.Width;
            if (double.IsNaN(height) || height <= 0)
                height = ClientSize.Height;

            if (width <= 0 || height <= 0)
                return;

            var g = GlobalSettings.Load();
            g.WindowWidth = width;
            g.WindowHeight = height;
            g.Save();
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private bool _minimizing;

    private async Task MinimizeWithAnimationAsync()
    {
        if (_minimizing)
            return;

        if (_rootBorder == null || WindowState != WindowState.Normal)
        {
            WindowState = WindowState.Minimized;
            return;
        }

        _minimizing = true;
        var originalTransitions = _rootBorder.Transitions;
        var startPosition = Position;

        try
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            var client = ClientSize;

            if (screen == null || client.Width <= 0 || client.Height <= 0)
            {
                WindowState = WindowState.Minimized;
                return;
            }

            double scaling = screen.Scaling > 0 ? screen.Scaling : 1.0;

            double windowWidth = client.Width * scaling;
            double windowHeight = client.Height * scaling;
            double centerX = startPosition.X + windowWidth / 2.0;
            double centerY = startPosition.Y + windowHeight / 2.0;

            var screenBounds = screen.Bounds;
            var workArea = screen.WorkingArea;

            double screenLeft = screenBounds.X;
            double screenTop = screenBounds.Y;
            double screenRight = screenBounds.X + screenBounds.Width;
            double screenBottom = screenBounds.Y + screenBounds.Height;

            double workLeft = workArea.X;
            double workTop = workArea.Y;
            double workRight = workArea.X + workArea.Width;
            double workBottom = workArea.Y + workArea.Height;

            double gapBottom = screenBottom - workBottom;
            double gapTop = workTop - screenTop;
            double gapLeft = workLeft - screenLeft;
            double gapRight = screenRight - workRight;

            double maxGap = Math.Max(Math.Max(gapBottom, gapTop), Math.Max(gapLeft, gapRight));

            double targetX = centerX;
            double targetY = centerY;

            if (maxGap == gapBottom && gapBottom > 0)
                targetY = workBottom + gapBottom / 2.0;
            else if (maxGap == gapTop && gapTop > 0)
                targetY = screenTop + gapTop / 2.0;
            else if (maxGap == gapLeft && gapLeft > 0)
                targetX = screenLeft + gapLeft / 2.0;
            else if (maxGap == gapRight && gapRight > 0)
                targetX = screenRight - gapRight / 2.0;
            else
                targetY = screenBottom;

            targetX = Math.Clamp(targetX, workLeft + 24, workRight - 24);
            targetY = Math.Clamp(targetY, screenTop + 24, screenBottom - 24);

            double offsetX = targetX - centerX;
            double offsetY = targetY - centerY;

            _rootBorder.Transitions = null;
            _rootBorder.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

            const double durationMs = 420.0;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            while (true)
            {
                double t = Math.Clamp(sw.ElapsedMilliseconds / durationMs, 0, 1);
                double e = t * t * t;

                Position = new PixelPoint(
                    (int)Math.Round(startPosition.X + offsetX * e),
                    (int)Math.Round(startPosition.Y + offsetY * e));

                _rootBorder.Opacity = 1 - e;
                _rootBorder.RenderTransform = TransformOperations.Parse(
                    $"scale({(1 - 0.25 * e).ToString("0.####", CultureInfo.InvariantCulture)})");

                if (t >= 1)
                    break;

                await Task.Delay(16);
            }

            Position = startPosition;
            WindowState = WindowState.Minimized;
        }
        catch (Exception ex)
        {
            LogError(ex);
            Position = startPosition;
            WindowState = WindowState.Minimized;
        }
        finally
        {
            _rootBorder.Transitions = null;
            _rootBorder.Opacity = 1;
            _rootBorder.RenderTransform = TransformOperations.Parse("scale(1)");
            _rootBorder.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            _rootBorder.Transitions = originalTransitions;
            _minimizing = false;
        }
    }

    private async void ShowToast(string message)
    {
        try
        {
            _toastCts?.Cancel();
            _toastCts = new CancellationTokenSource();
            var token = _toastCts.Token;

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                ToastText.Text = message;
                ToastHost.Opacity = 1;
                ToastHost.RenderTransform = ToastVisible;
            });

            await Task.Delay(3000, token);

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
            {
                ToastHost.Opacity = 0;
                ToastHost.RenderTransform = ToastHidden;
            });
        }
        catch (TaskCanceledException)
        {
        }
        catch (Exception ex)
        {
            LogError(ex);
        }
    }

    private static void LogError(Exception ex)
    {
        try
        {
            var logPath = Path.Combine(PathHelper.LogsDirectory, "ui.log");
            File.AppendAllText(logPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]{Environment.NewLine}{ex}{Environment.NewLine}");
        }
        catch { }
    }

    private void OnFloatingButtonPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border border)
            return;

        if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
            return;

        border.Classes.Add("pressed");
        e.Pointer.Capture(border);
        e.Handled = true;
    }

    private async void OnFloatingButtonReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Border border)
            return;

        bool wasPressed = border.Classes.Contains("pressed");
        border.Classes.Remove("pressed");
        e.Pointer.Capture(null);

        if (!wasPressed)
            return;

        await Task.Delay(120);
        DownloadViewModel.Instance.OpenPanelCommand.Execute(null);
    }

    private void OnFloatingButtonCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (sender is Border border)
            border.Classes.Remove("pressed");
    }

    private void OnResizeGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control)
            return;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (control.Tag is not string edgeName)
            return;

        if (!Enum.TryParse<WindowEdge>(edgeName, out var edge))
            return;

        BeginResizeDrag(edge, e);
        e.Handled = true;
    }

    private async Task SwitchPageAsync(string viewName)
    {
        await _switchSemaphore.WaitAsync();
        try
        {
            await SwitchPageCoreAsync(viewName);
        }
        finally
        {
            _switchSemaphore.Release();
        }
    }

    public Task NavigateToLaunchAsync() => SwitchPageAsync(nameof(LaunchView));

    private async Task OpenSettingsAsync(string versionName, string returnToView)
    {
        var svm = new SettingsViewModel(_dialogService);
        svm.ReturnRequested += async () =>
        {
            await SwitchPageAsync(returnToView);
        };

        SetMainContent(new SettingsView { DataContext = svm });
        await svm.LoadDataAsync();
        await svm.SelectVersionAsync(versionName);
    }

    private void SetMainContent(object content)
    {
        MainContent.Content = content;
        MainContent.Classes.Set("flush", content is LaunchView or InstanceView or AccountView);
    }

    private async Task SwitchPageCoreAsync(string viewName)
    {
        UpdateNavSelection(viewName);

        if (viewName != nameof(DownloadView))
            DownloadViewModel.Instance.ExitDetailViews();

        try
        {
            MainContent.Opacity = 0;
            MainContent.RenderTransform = PageIncoming;
        }
        catch (Exception ex) { LogError(ex); }

        await Task.Delay(240);

        switch (viewName)
        {
            case nameof(LaunchView):
            {
                if (_launchVm == null)
                {
                    _launchVm = new LaunchViewModel(_dialogService);
                    _launchVm.NotificationRequested += ShowToast;
                    _launchVm.SettingsRequested +=
                        async (versionName) => await OpenSettingsAsync(versionName, nameof(LaunchView));
                    _launchVm.LaunchRequested += OnLaunchRequested;
                }

                await _launchVm.LoadDataAsync();

                SetMainContent(new LaunchView { DataContext = _launchVm });
                break;
            }
            case nameof(InstanceView):
            {
                if (_instanceVm == null)
                {
                    _instanceVm = new InstanceViewModel(_dialogService);
                    _instanceVm.SettingsRequested +=
                        async (versionName) => await OpenSettingsAsync(versionName, nameof(InstanceView));
                }
                else
                {
                    await _instanceVm.ReloadAsync();
                }

                SetMainContent(new InstanceView { DataContext = _instanceVm });
                break;
            }
            case nameof(DownloadView):
            {
                SetMainContent(new DownloadView
                {
                    DataContext = DownloadViewModel.Instance
                });
                break;
            }
            case nameof(MultiplayerView):
            {
                SetMainContent(new MultiplayerView());
                break;
            }
            case nameof(AccountView):
            {
                _accountVm ??= new AccountViewModel(_dialogService);
                SetMainContent(new AccountView { DataContext = _accountVm });
                break;
            }
            case nameof(GlobalSettingsView):
            {
                if (_globalSettingsVm == null)
                {
                    _globalSettingsVm = new GlobalSettingsViewModel(_dialogService);
                    _globalSettingsVm.NotificationRequested += ShowToast;
                }
                _globalSettingsVm.LoadCurrent();
                SetMainContent(new GlobalSettingsView { DataContext = _globalSettingsVm });
                break;
            }
            case nameof(AboutView):
            {
                SetMainContent(new AboutView());
                break;
            }
            default:
            {
                SetMainContent(new TextBlock
                {
                    Text = $"页面 {viewName} 不存在",
                    Foreground = Brushes.Red
                });
                break;
            }
        }

        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { },
            Avalonia.Threading.DispatcherPriority.Render);

        try
        {
            MainContent.Opacity = 1;
            MainContent.RenderTransform = PageSettled;
        }
        catch (Exception ex) { LogError(ex); }
    }

    private void UpdateNavSelection(string viewName)
    {
        var all = new Button[] { NavLaunch, NavInstance, NavDownload,
            NavMultiplayer, NavAccount, NavGlobalSettings, NavAbout };

        foreach (var btn in all)
        {
            btn.Classes.Remove("selected");
            SetAccentVisible(btn, false);
        }

        Button? target = viewName switch
        {
            nameof(LaunchView) => NavLaunch,
            nameof(InstanceView) => NavInstance,
            nameof(DownloadView) => NavDownload,
            nameof(MultiplayerView) => NavMultiplayer,
            nameof(AccountView) => NavAccount,
            nameof(GlobalSettingsView) => NavGlobalSettings,
            nameof(AboutView) => NavAbout,
            _ => null
        };

        target?.Classes.Add("selected");
        if (target != null) SetAccentVisible(target, true);
    }

    private static void SetAccentVisible(Button btn, bool visible)
    {
        if (btn.Content is Grid grid
            && grid.Children.Count > 0
            && grid.Children[0] is Border accent)
        {
            accent.IsVisible = visible;
        }
    }

    private async void OnLaunchRequested(LaunchProgressViewModel vm)
    {
        vm.BackRequested += async () =>
        {
            await SwitchPageAsync(nameof(LaunchView));
        };

        try
        {
            MainContent.Opacity = 0;
            MainContent.RenderTransform = PageIncoming;
        }
        catch (Exception ex) { LogError(ex); }

        await Task.Delay(240);

        SetMainContent(new LaunchProgressView { DataContext = vm });

        try
        {
            MainContent.Opacity = 1;
            MainContent.RenderTransform = PageSettled;
        }
        catch (Exception ex) { LogError(ex); }
    }
}