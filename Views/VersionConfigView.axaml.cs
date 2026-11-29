using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NodePulse.ViewModels;

namespace NodePulse.Views;

public partial class VersionConfigView : UserControl
{
    private int _entranceToken;

    private static readonly TransformOperations CardHidden =
        TransformOperations.Parse("translateX(28px)");

    private static readonly TransformOperations CardSettled =
        TransformOperations.Parse("translateX(0px)");

    public VersionConfigView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnViewLoaded;
    }

    public VersionConfigView(VersionConfigViewModel vm) : this()
    {
        DataContext = vm;
    }

    private void OnViewLoaded(object? sender, RoutedEventArgs e)
    {
        ScheduleCardEntrance();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        ScheduleCardEntrance();
    }

    private void ScheduleCardEntrance()
    {
        var items = LoaderItems;
        if (items == null) return;

        ResetCards(items);

        int token = ++_entranceToken;
        Dispatcher.UIThread.Post(() => PlayCardEntrance(items, token), DispatcherPriority.Loaded);
    }

    private void ResetCards(ItemsControl items)
    {
        foreach (var card in FindCards(items))
        {
            card.Opacity = 0;
            card.RenderTransform = CardHidden;
        }
    }

    private static List<Button> FindCards(ItemsControl items) =>
        items.GetVisualDescendants()
            .OfType<Button>()
            .Where(b => b.Classes.Contains("loaderBtn"))
            .ToList();

    private async void PlayCardEntrance(ItemsControl items, int token)
    {
        try
        {
            List<Button> cards = new();

            for (int attempt = 0; attempt < 40; attempt++)
            {
                if (token != _entranceToken) return;

                cards = FindCards(items);

                if (cards.Count > 0 && items.IsEffectivelyVisible) break;

                await Task.Delay(50);
            }

            if (cards.Count == 0 || !items.IsEffectivelyVisible) return;

            var sw = Stopwatch.StartNew();

            for (int i = 0; i < cards.Count; i++)
            {
                if (token != _entranceToken || !items.IsAttachedToVisualTree()) return;

                double waitMs = Math.Min(i * 70.0, 560.0) - sw.Elapsed.TotalMilliseconds;

                if (waitMs > 0)
                    await Task.Delay((int)waitMs);

                if (token != _entranceToken) return;

                cards[i].Opacity = 1;
                cards[i].RenderTransform = CardSettled;
            }
        }
        catch (Exception)
        {
        }
    }
}