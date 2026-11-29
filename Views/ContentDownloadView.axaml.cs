using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodePulse.ViewModels;

namespace NodePulse.Views;

public partial class ContentDownloadView : UserControl
{
    private bool _initialLoadDone;
    private int _entranceToken;
    private ContentDownloadViewModel? _hookedVm;

    private static readonly TransformOperations DetailHidden =
        TransformOperations.Parse("translateX(40px)");

    private static readonly TransformOperations DetailSettled =
        TransformOperations.Parse("translateX(0px)");

    public ContentDownloadView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnViewLoaded;
    }

    private async void OnViewLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        await EnsureInitialLoadAsync();
        ScheduleCardEntrance();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_hookedVm != null)
        {
            _hookedVm.ResultsUpdated -= OnVmResultsUpdated;
            _hookedVm.PropertyChanged -= OnVmPropertyChanged;
            _hookedVm = null;
        }

        if (DataContext is not ContentDownloadViewModel vm) return;

        _hookedVm = vm;
        vm.ResultsUpdated += OnVmResultsUpdated;
        vm.PropertyChanged += OnVmPropertyChanged;
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ContentDownloadViewModel.IsDetailView)) return;

        PlayDetailEntrance(_hookedVm?.IsDetailView == true);
    }

    private void PlayDetailEntrance(bool show)
    {
        var host = DetailHost;
        if (host == null) return;

        var transitions = host.Transitions;
        host.Transitions = null;

        if (!show)
        {
            host.Opacity = 1;
            host.RenderTransform = DetailSettled;
            host.Transitions = transitions;
            return;
        }

        host.Opacity = 0;
        host.RenderTransform = DetailHidden;
        host.Transitions = transitions;

        Dispatcher.UIThread.Post(() =>
        {
            host.Opacity = 1;
            host.RenderTransform = DetailSettled;
        }, DispatcherPriority.Render);
    }

    private async Task EnsureInitialLoadAsync()
    {
        if (_initialLoadDone) return;
        if (DataContext is not ContentDownloadViewModel vm) return;

        _initialLoadDone = true;

        try
        {
            await vm.LoadInstancesAsync();

            if (vm.SearchResults.Count == 0)
                await vm.LoadPopularAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[ContentDownloadView] 初始加载失败：{ex.Message}");
        }
    }

    private void OnVmResultsUpdated()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try { ResultScroll.Offset = new Avalonia.Vector(0, 0); }
            catch { }
        }, DispatcherPriority.Background);

        ScheduleCardEntrance();
    }

    private void ScheduleCardEntrance()
    {
        var items = ResultItems;
        if (items == null) return;

        int token = ++_entranceToken;
        Dispatcher.UIThread.Post(
            () => PlayCardEntrance(items, token), DispatcherPriority.Loaded);
    }

    private async void PlayCardEntrance(ItemsControl items, int token)
    {
        try
        {
            List<Border> cards = new();

            for (int attempt = 0; attempt < 40; attempt++)
            {
                if (token != _entranceToken) return;

                cards = items.GetVisualDescendants()
                    .OfType<Border>()
                    .Where(b => b.Classes.Contains("cardBorder"))
                    .ToList();

                if (cards.Count > 0 && items.IsEffectivelyVisible) break;

                await Task.Delay(50);
            }

            if (cards.Count == 0) return;

            var settled = TransformOperations.Parse("translateX(0px)");

            if (!items.IsEffectivelyVisible)
            {
                foreach (var card in cards)
                {
                    card.Opacity = 1;
                    card.RenderTransform = settled;
                }
                return;
            }

            var sw = Stopwatch.StartNew();

            for (int i = 0; i < cards.Count; i++)
            {
                if (token != _entranceToken || !items.IsAttachedToVisualTree()) return;

                double waitMs = Math.Min(i * 34.0, 420.0) - sw.Elapsed.TotalMilliseconds;

                if (waitMs > 0)
                    await Task.Delay((int)waitMs);

                if (token != _entranceToken) return;

                cards[i].Opacity = 1;
                cards[i].RenderTransform = settled;
            }
        }
        catch (Exception)
        {
        }
    }

    private async void OnCopyNameClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not ContentDownloadViewModel vm) return;

        var text = vm.CurrentProject?.TitleText;
        if (string.IsNullOrWhiteSpace(text)) return;

        if (await TryCopyAsync(text))
            vm.StatusMessage = "已复制名称";
    }

    private async void OnCopyLinkClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not ContentDownloadViewModel vm) return;

        var text = vm.CurrentProject?.PageUrl;
        if (string.IsNullOrWhiteSpace(text)) return;

        if (await TryCopyAsync(text))
            vm.StatusMessage = "已复制链接";
    }

    private async Task<bool> TryCopyAsync(string text)
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard == null) return false;

            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ContentDownloadView] 复制失败：{ex.Message}");
            return false;
        }
    }
}