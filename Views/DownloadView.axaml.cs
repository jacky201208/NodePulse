using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodePulse.ViewModels;

namespace NodePulse.Views;

public partial class DownloadView : UserControl
{
    private bool _loadTriggered;
    private DownloadViewModel? _hookedVm;

    private readonly Dictionary<DownloadTabKind, Control> _viewCache = new();

    private readonly List<DownloadTabKind> _cacheOrder = new();

    private const int MaxCachedViews = 1;

    public DownloadView()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_loadTriggered) return;
        _loadTriggered = true;

        if (DataContext is DownloadViewModel vm)
        {
            vm.EnsureLoaded();
        }

        ScheduleVersionCardEntrance();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_hookedVm != null)
        {
            _hookedVm.PropertyChanged -= OnVmPropertyChanged;
            _hookedVm = null;
        }

        if (DataContext is not DownloadViewModel vm) return;

        _hookedVm = vm;
        vm.PropertyChanged += OnVmPropertyChanged;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DownloadViewModel.SelectedTab))
            UpdateTabContent();
        else if (e.PropertyName == nameof(DownloadViewModel.VersionList))
            ScheduleVersionCardEntrance();
        else if (e.PropertyName == nameof(DownloadViewModel.IsInstanceTab)
                 && _hookedVm?.IsInstanceTab == true)
            ScheduleVersionCardEntrance();
    }

    private int _entranceToken;

    private void ScheduleVersionCardEntrance()
    {
        var items = VersionItems;
        if (items == null) return;

        int token = ++_entranceToken;
        Dispatcher.UIThread.Post(() => PlayVersionCardEntrance(items, token), DispatcherPriority.Loaded);
    }

    private async void PlayVersionCardEntrance(ItemsControl items, int token)
    {
        try
        {
            List<Border> cards = new();

            for (int attempt = 0; attempt < 5; attempt++)
            {
                cards = items.GetVisualDescendants()
                    .OfType<Border>()
                    .Where(b => b.Classes.Contains("versionCardBorder"))
                    .ToList();

                if (cards.Count > 0) break;

                await Task.Delay(50);
            }

            if (cards.Count == 0) return;

            var settled = TransformOperations.Parse("translateX(0px)");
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

    private void OnTabScrollPointerWheel(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (sender is not ScrollViewer scroll) return;

        var delta = Math.Abs(e.Delta.Y) > 0.001 ? e.Delta.Y : e.Delta.X;
        if (Math.Abs(delta) < 0.001) return;

        var maxOffset = Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
        if (maxOffset <= 0) return;

        var step = Math.Abs(delta) >= 1 ? delta : delta * 50;
        var newOffset = Math.Clamp(scroll.Offset.X - step * 60, 0, maxOffset);

        scroll.Offset = new Avalonia.Vector(newOffset, scroll.Offset.Y);
        e.Handled = true;
    }

    private void UpdateTabContent()
    {
        if (DataContext is not DownloadViewModel vm) return;

        if (vm.SelectedTab == DownloadTabKind.Instance)
        {
            TabContentHost.Content = null;
            return;
        }

        if (_viewCache.TryGetValue(vm.SelectedTab, out var cached))
        {
            _cacheOrder.Remove(vm.SelectedTab);
            _cacheOrder.Add(vm.SelectedTab);
            TabContentHost.Content = cached;
            return;
        }

        Control? view = null;

        switch (vm.SelectedTab)
        {
            case DownloadTabKind.Mod:
                view = new ContentDownloadView { DataContext = vm.ModVm };
                break;
            case DownloadTabKind.Modpack:
                view = new ContentDownloadView { DataContext = vm.ModpackVm };
                break;
            case DownloadTabKind.DataPack:
                view = new ContentDownloadView { DataContext = vm.DatapackVm };
                break;
            case DownloadTabKind.ResourcePack:
                view = new ContentDownloadView { DataContext = vm.ResourcePackVm };
                break;
            case DownloadTabKind.ShaderPack:
                view = new ContentDownloadView { DataContext = vm.ShaderVm };
                break;
            case DownloadTabKind.World:
                view = new ContentDownloadView { DataContext = vm.WorldVm };
                break;
            case DownloadTabKind.CustomDownload:
                view = new CustomDownloadView { DataContext = vm.CustomVm };
                break;
        }

        if (view == null) return;

        if (_viewCache.Count >= MaxCachedViews && _cacheOrder.Count > 0)
        {
            var oldest = _cacheOrder[0];
            _cacheOrder.RemoveAt(0);
            _viewCache.Remove(oldest);
        }

        _viewCache[vm.SelectedTab] = view;
        _cacheOrder.Add(vm.SelectedTab);
        TabContentHost.Content = view;
    }
}