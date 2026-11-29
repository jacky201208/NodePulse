using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Styling;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Threading;
using NodePulse.ViewModels;

namespace NodePulse.Views
{
    public partial class LaunchProgressView : UserControl
    {
        private DispatcherTimer? _waveTimer;
        private DispatcherTimer? _dotPulseTimer;
        private DispatcherTimer? _progressTimer;
        private double _displayProgress;
        private double _targetProgress;
        private Ellipse? _pulsingDot;
        private LaunchProgressViewModel? _vm;
        private readonly ScaleTransform _dotPulseTransform = new(1, 1);
        private readonly ScaleTransform[] _blockTransforms = new ScaleTransform[9];
        private Border[] _blocks = Array.Empty<Border>();
        private double _wavePhase;
        private bool _isFinished;

        public LaunchProgressView()
        {
            InitializeComponent();
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);

            if (_vm != null)
                _vm.PropertyChanged -= OnVmPropertyChanged;

            _vm = DataContext as LaunchProgressViewModel;

            if (_vm != null)
            {
                _vm.PropertyChanged += OnVmPropertyChanged;
                StartBlockWave();

                _progressTimer?.Stop();
                _progressTimer = null;
                _displayProgress = 0;
                _targetProgress = 0;
                if (LaunchProgressBar != null)
                    LaunchProgressBar.Value = 0;
                if (PercentText != null)
                    PercentText.Text = "0%";
            }
        }

        // ---- pixel block wave ----

        private void StartBlockWave()
        {
            if (_waveTimer != null || _isFinished) return;

            _blocks = new[]
            {
                B00, B01, B02,
                B10, B11, B12,
                B20, B21, B22
            };

            for (int i = 0; i < 9; i++)
            {
                _blockTransforms[i] = new ScaleTransform(1, 1);
                if (_blocks[i] != null)
                    _blocks[i].RenderTransform = _blockTransforms[i];
            }

            _wavePhase = 0;

            _waveTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(30),
                DispatcherPriority.Render,
                (_, _) =>
                {
                    if (_isFinished) return;
                    _wavePhase = (_wavePhase + 0.10) % (Math.PI * 2);

                    for (int i = 0; i < 9; i++)
                    {
                        var block = _blocks[i];
                        if (block == null) continue;

                        int row = i / 3, col = i % 3;
                        double delay = (row + col) * 0.45;
                        double v = 0.5 + 0.5 * Math.Sin(_wavePhase - delay);

                        double sc = 0.55 + 0.45 * v;
                        _blockTransforms[i].ScaleX = sc;
                        _blockTransforms[i].ScaleY = sc;
                        block.Opacity = 0.2 + 0.8 * v;
                    }
                });
            _waveTimer.Start();
        }

        private void StopBlockWave()
        {
            _isFinished = true;
            _waveTimer?.Stop();
            _waveTimer = null;
        }

        private void ResetBlocks()
        {
            for (int i = 0; i < 9; i++)
            {
                var block = _blocks.Length > i ? _blocks[i] : null;
                if (block == null) continue;
                _blockTransforms[i].ScaleX = 1;
                _blockTransforms[i].ScaleY = 1;
                block.Opacity = 1;
            }
        }

        // ---- view-model events ----

        private void OnVmPropertyChanged(object? sender,
            System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (_vm == null) return;

            switch (e.PropertyName)
            {
                case nameof(LaunchProgressViewModel.Progress):
                    _targetProgress = Math.Clamp(_vm.Progress, 0, 100);
                    StartProgressAnimation();
                    break;
                case nameof(LaunchProgressViewModel.IsComplete):
                    if (_vm.IsComplete)
                        ShowCompleteState();
                    break;
                case nameof(LaunchProgressViewModel.IsFailed):
                    if (_vm.IsFailed)
                        ShowFailedState();
                    break;
                case nameof(LaunchProgressViewModel.Stage):
                    AnimateStageIndicators();
                    break;
            }
        }

        private void StartProgressAnimation()
        {
            if (_progressTimer != null || LaunchProgressBar == null) return;

            _progressTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(16),
                DispatcherPriority.Render,
                (_, _) => TickProgress());
            _progressTimer.Start();
        }

        private void TickProgress()
        {
            double gap = _targetProgress - _displayProgress;

            if (Math.Abs(gap) <= 0.05)
            {
                _displayProgress = _targetProgress;
                ApplyDisplayProgress();
                _progressTimer?.Stop();
                _progressTimer = null;
                return;
            }

            double step = Math.Max(0.08, Math.Abs(gap) * 0.028);
            if (step > Math.Abs(gap))
                step = Math.Abs(gap);

            _displayProgress += gap > 0 ? step : -step;
            ApplyDisplayProgress();
        }

        private void ApplyDisplayProgress()
        {
            if (LaunchProgressBar != null)
                LaunchProgressBar.Value = _displayProgress;

            if (PercentText != null)
                PercentText.Text = $"{_displayProgress:F0}%";
        }

        private void StopProgressAnimation()
        {
            _progressTimer?.Stop();
            _progressTimer = null;
        }

        // ---- stage indicators ----

        private async void AnimateStageIndicators()
        {
            if (_vm == null || StageIndicatorGrid == null) return;

            try
            {
                var fadeIn = new Animation
                {
                    Duration = TimeSpan.FromSeconds(0.35),
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
                    Children =
                    {
                        new KeyFrame
                        {
                            Setters = { new Setter(OpacityProperty, 0.0) },
                            Cue = new Cue(0.0)
                        },
                        new KeyFrame
                        {
                            Setters = { new Setter(OpacityProperty, 1.0) },
                            Cue = new Cue(1.0)
                        }
                    }
                };

                StageIndicatorGrid.Opacity = 0;
                await fadeIn.RunAsync(StageIndicatorGrid);
            }
            catch { }

            UpdateStageStyles(_vm.Stage);
        }

        private void UpdateStageStyles(LaunchStage stage)
        {
            if (Dot1 == null || Stage1 == null) return;

            ResetStageStyles();

            switch (stage)
            {
                case LaunchStage.Validating:
                    Dot1.Classes.Add("active");
                    Stage1.Classes.Add("active");
                    StartDotPulse(Dot1);
                    break;
                case LaunchStage.Launching:
                    SetStageStyle(Dot1, Stage1, "done");
                    SetStageStyle(Dot2, Stage2, "active");
                    StartDotPulse(Dot2);
                    break;
                case LaunchStage.WaitingWindow:
                    SetStageStyle(Dot1, Stage1, "done");
                    SetStageStyle(Dot2, Stage2, "done");
                    SetStageStyle(Dot3, Stage3, "active");
                    StartDotPulse(Dot3);
                    break;
                case LaunchStage.Complete:
                    SetStageStyle(Dot1, Stage1, "done");
                    SetStageStyle(Dot2, Stage2, "done");
                    SetStageStyle(Dot3, Stage3, "done");
                    StopAllDotPulse();
                    break;
            }
        }

        private void StartDotPulse(Ellipse dot)
        {
            StopAllDotPulse();
            _pulsingDot = dot;

            if (_pulsingDot != null)
                _pulsingDot.RenderTransform = _dotPulseTransform;

            double phase = 0;
            _dotPulseTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(30),
                DispatcherPriority.Render,
                (_, _) =>
                {
                    if (_pulsingDot == null) return;
                    phase = (phase + 0.08) % (Math.PI * 2);
                    double sc = 1.0 + Math.Abs(Math.Sin(phase)) * 0.6;
                    _dotPulseTransform.ScaleX = sc;
                    _dotPulseTransform.ScaleY = sc;
                });
            _dotPulseTimer.Start();
        }

        private void StopAllDotPulse()
        {
            _dotPulseTimer?.Stop();
            _dotPulseTimer = null;
            _pulsingDot = null;
        }

        private void ResetStageStyles()
        {
            Dot1?.Classes.Clear();
            Dot2?.Classes.Clear();
            Dot3?.Classes.Clear();
            Stage1?.Classes.Clear();
            Stage2?.Classes.Clear();
            Stage3?.Classes.Clear();
        }

        private static void SetStageStyle(Ellipse? dot, TextBlock? label, string style)
        {
            dot?.Classes.Clear();
            dot?.Classes.Add(style);
            label?.Classes.Clear();
            label?.Classes.Add(style);
        }

        // ---- complete / failed ----

        private void ShowCompleteState()
        {
            StopBlockWave();
            StopAllDotPulse();
            ResetBlocks();

            var green = new SolidColorBrush(Color.Parse("#4ADE80"));

            if (AnimContainer != null)
                AnimContainer.Opacity = 1.0;

            SetBlockColors(green);

            if (PercentText != null)
                PercentText.Foreground = green;
            if (LaunchProgressBar != null)
                LaunchProgressBar.Foreground = green;

            if (CloseBtn == null) return;
            _ = ShowButtonWithAnimation(CloseBtn, "success");
        }

        private void ShowFailedState()
        {
            StopBlockWave();
            StopAllDotPulse();
            ResetBlocks();

            var red = new SolidColorBrush(Color.Parse("#EF4444"));

            if (AnimContainer != null)
                AnimContainer.Opacity = 1.0;

            SetBlockColors(red);

            if (PercentText != null)
                PercentText.Foreground = red;
            if (LaunchProgressBar != null)
            {
                LaunchProgressBar.Foreground = red;
                StopProgressAnimation();
                _displayProgress = 0;
                _targetProgress = 0;
                LaunchProgressBar.Value = 0;
            }

            if (CloseBtn == null) return;
            _ = ShowButtonWithAnimation(CloseBtn, "failed");
        }

        private void SetBlockColors(IBrush brush)
        {
            for (int i = 0; i < _blocks.Length && i < 9; i++)
            {
                if (_blocks[i] != null)
                    _blocks[i].Background = brush;
            }
        }

        private static async Task ShowButtonWithAnimation(Button btn, string className)
        {
            try
            {
                btn.Classes.Add(className);
                btn.IsVisible = false;

                var anim = new Animation
                {
                    Duration = TimeSpan.FromSeconds(0.35),
                    Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
                    Children =
                    {
                        new KeyFrame
                        {
                            Setters = { new Setter(OpacityProperty, 0.0) },
                            Cue = new Cue(0.0)
                        },
                        new KeyFrame
                        {
                            Setters = { new Setter(OpacityProperty, 1.0) },
                            Cue = new Cue(1.0)
                        }
                    }
                };

                await Task.Delay(250);
                btn.IsVisible = true;
                btn.Opacity = 0;
                await anim.RunAsync(btn);
            }
            catch { }
        }
    }
}