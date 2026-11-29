using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodePulse.ViewModels;

namespace NodePulse.Views;

public partial class InstanceView : UserControl
{
    private InstanceViewModel? _hookedVm;
    private int _entranceToken;

    public InstanceView()
    {
        InitializeComponent();

        Loaded += OnViewLoaded;
        DataContextChanged += OnDataContextChanged;
    }

    public InstanceView(InstanceViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }

    private void OnViewLoaded(object? sender, RoutedEventArgs e)
    {
        ScheduleInstanceCardEntrance();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_hookedVm != null)
        {
            _hookedVm.PropertyChanged -= OnVmPropertyChanged;
            _hookedVm.FilteredInstances.CollectionChanged -= OnFilteredInstancesChanged;
            _hookedVm = null;
        }

        if (DataContext is not InstanceViewModel vm) return;

        _hookedVm = vm;
        vm.PropertyChanged += OnVmPropertyChanged;
        vm.FilteredInstances.CollectionChanged += OnFilteredInstancesChanged;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InstanceViewModel.ShowInstanceList)
            && _hookedVm?.ShowInstanceList == true)
            ScheduleInstanceCardEntrance();
    }

    private void OnFilteredInstancesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ScheduleInstanceCardEntrance();
    }

    private void ScheduleInstanceCardEntrance()
    {
        var items = InstanceItems;
        if (items == null) return;

        int token = ++_entranceToken;
        Dispatcher.UIThread.Post(() => PlayInstanceCardEntrance(items, token), DispatcherPriority.Loaded);
    }

    private async void PlayInstanceCardEntrance(ItemsControl items, int token)
    {
        try
        {
            List<Border> cards = new();

            for (int attempt = 0; attempt < 40; attempt++)
            {
                if (token != _entranceToken) return;

                cards = items.GetVisualDescendants()
                    .OfType<Border>()
                    .Where(b => b.Classes.Contains("instanceCard"))
                    .ToList();

                if (cards.Count > 0 && items.IsEffectivelyVisible) break;

                await Task.Delay(50);
            }

            if (cards.Count == 0 || !items.IsEffectivelyVisible) return;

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

    private void OnFolderDialogBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border backdrop &&
            ReferenceEquals(e.Source, backdrop) &&
            DataContext is InstanceViewModel vm)
        {
            vm.CancelFolderCommand.Execute(null);
        }
    }

    private void OnDeleteDialogBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border backdrop &&
            ReferenceEquals(e.Source, backdrop) &&
            DataContext is InstanceViewModel vm)
        {
            vm.CancelDeleteCommand.Execute(null);
        }
    }

    private void OnImportDialogBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border backdrop &&
            ReferenceEquals(e.Source, backdrop) &&
            DataContext is InstanceViewModel vm)
        {
            vm.CancelImportCommand.Execute(null);
        }
    }

    private void OnImportNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (DataContext is not InstanceViewModel vm) return;

        if (vm.ConfirmImportCommand.CanExecute(null))
            vm.ConfirmImportCommand.Execute(null);

        e.Handled = true;
    }

    private void OnBeginRenameFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control ctrl ||
            ctrl.DataContext is not FolderEntry entry ||
            DataContext is not InstanceViewModel vm)
            return;

        vm.BeginRenameFolderCommand.Execute(entry);

        Dispatcher.UIThread.Post(() =>
        {
            var box = ctrl.GetVisualParent()?
                .GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(t => t.IsVisible);

            box?.Focus();
            box?.SelectAll();
        }, DispatcherPriority.Background);
    }

    private void OnCommitRenameFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: FolderEntry entry } &&
            DataContext is InstanceViewModel vm)
            vm.CommitRenameFolderCommand.Execute(entry);
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;

        if (DataContext is InstanceViewModel vm)
            vm.SearchCommand.Execute(null);

        e.Handled = true;
    }

    private void OnRenameBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box ||
            box.DataContext is not FolderEntry entry ||
            DataContext is not InstanceViewModel vm)
            return;

        if (e.Key == Key.Enter)
        {
            vm.CommitRenameFolderCommand.Execute(entry);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelRenameFolderCommand.Execute(entry);
            e.Handled = true;
        }
    }

    private void OnRenameBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box ||
            box.DataContext is not FolderEntry entry ||
            DataContext is not InstanceViewModel vm)
            return;

        if (entry.IsRenaming)
            vm.CommitRenameFolderCommand.Execute(entry);
    }
}