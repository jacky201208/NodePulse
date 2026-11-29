using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Collections.Generic;

namespace NodePulse.Controls;

public partial class DotsLoading : UserControl
{
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<DotsLoading, string>(nameof(Label), "正在加载...");

    public static readonly StyledProperty<IBrush?> LabelForegroundProperty =
        AvaloniaProperty.Register<DotsLoading, IBrush?>(nameof(LabelForeground));

    public string Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public IBrush? LabelForeground
    {
        get => GetValue(LabelForegroundProperty);
        set => SetValue(LabelForegroundProperty, value);
    }

    private readonly List<Ellipse> _dots = new();
    private DispatcherTimer? _timer;
    private int _frame;

    private static readonly int[][] _waveSequence = new int[][]
    {
        new[] { 0 },
        new[] { 1, 3 },
        new[] { 2, 4, 6 },
        new[] { 5, 7 },
        new[] { 8, 5, 7 },
        new[] { 2, 4, 6 },
        new[] { 1, 3 },
        new[] { 0 },
    };

    private static readonly double[] _opacityLevels = { 1.0, 0.55, 0.2, 0.08 };

    public DotsLoading()
    {
        InitializeComponent();
        InitializeDots();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == LabelProperty)
            PART_Label.Text = Label;
        else if (change.Property == LabelForegroundProperty && LabelForeground != null)
            PART_Label.Foreground = LabelForeground;
    }

    private void InitializeDots()
    {
        _dots.Clear();
        _dots.Add(Dot0!);
        _dots.Add(Dot1!);
        _dots.Add(Dot2!);
        _dots.Add(Dot3!);
        _dots.Add(Dot4!);
        _dots.Add(Dot5!);
        _dots.Add(Dot6!);
        _dots.Add(Dot7!);
        _dots.Add(Dot8!);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        StartAnimation();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        StopAnimation();
    }

    private void StartAnimation()
    {
        StopAnimation();
        _frame = 0;
        AnimateFrame();
        _timer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(140),
            DispatcherPriority.Render,
            OnTick);
        _timer.Start();
    }

    private void StopAnimation()
    {
        _timer?.Stop();
        _timer = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _frame = (_frame + 1) % _waveSequence.Length;
        AnimateFrame();
    }

    private void AnimateFrame()
    {
        var lit = _waveSequence[_frame];

        for (int i = 0; i < _dots.Count; i++)
        {
            int dist = DistanceToPeak(i, lit);
            if (dist < _opacityLevels.Length)
                _dots[i].Opacity = _opacityLevels[dist];
            else
                _dots[i].Opacity = 0.06;
        }
    }

    private static int DistanceToPeak(int dotIndex, int[] peaks)
    {
        int row = dotIndex / 3;
        int col = dotIndex % 3;
        int minDist = int.MaxValue;

        foreach (var p in peaks)
        {
            int pr = p / 3;
            int pc = p % 3;
            int dist = Math.Abs(row - pr) + Math.Abs(col - pc);
            if (dist < minDist) minDist = dist;
        }

        return minDist;
    }
}