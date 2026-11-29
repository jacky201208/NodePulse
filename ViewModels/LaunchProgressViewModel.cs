using System;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NodePulse.Services;

namespace NodePulse.ViewModels
{
    public enum LaunchStage
    {
        Validating,
        Launching,
        WaitingWindow,
        Complete,
        Failed
    }

    public partial class LaunchProgressViewModel : ObservableObject
    {
        [ObservableProperty]
        private string _versionName = "";

        [ObservableProperty]
        private string _versionSubtitle = "";

        [ObservableProperty]
        private Bitmap? _icon;

        [ObservableProperty]
        private double _progress;

        [ObservableProperty]
        private string _stageText = "";

        [ObservableProperty]
        private string _detailText = "";

        [ObservableProperty]
        private LaunchStage _stage;

        [ObservableProperty]
        private bool _isComplete;

        [ObservableProperty]
        private bool _isFailed;

        [ObservableProperty]
        private string _errorMessage = "";

        [ObservableProperty]
        private string _completeText = "游戏已启动";

        public event Action? LaunchFinished;
        public event Action? BackRequested;
        public event Action<string>? Failed;

        private bool _finished;

        [RelayCommand]
        private void Close()
        {
            if (!_finished)
            {
                LaunchFinished?.Invoke();
                BackRequested?.Invoke();
            }
        }

        public async Task StartAsync(
            string versionName,
            string versionSubtitle,
            Bitmap? icon,
            Func<IProgress<DownloadProgress>, Task> launchAction)
        {
            VersionName = versionName;
            VersionSubtitle = versionSubtitle;
            Icon = icon;
            Progress = 0;
            IsComplete = false;
            IsFailed = false;
            _finished = false;
            ErrorMessage = "";
            CompleteText = "游戏已启动";

            try
            {
                var progress = new Progress<DownloadProgress>(p => OnDownloadProgressUpdate(p));

                Stage = LaunchStage.Validating;
                StageText = "补全文件";
                DetailText = "正在检查游戏文件完整性...";

                await Task.Run(async () =>
                {
                    await launchAction(progress);
                });

                if (_finished) return;

                Stage = LaunchStage.WaitingWindow;
                StageText = "等待游戏窗口";
                DetailText = "游戏进程已启动，等待窗口出现...";
                Progress = 99;

                await Task.Delay(1500);
            }
            catch (Exception ex)
            {
                SetFailed(ex.Message);
            }
        }

        public void SetComplete()
        {
            if (_finished) return;
            _finished = true;

            IsComplete = true;
            Progress = 100;
            Stage = LaunchStage.Complete;
            StageText = "启动成功";
            DetailText = "";
            CompleteText = $"{VersionName} 已启动";

            LaunchFinished?.Invoke();
            BackRequested?.Invoke();
        }

        public void SetFailed(string message)
        {
            if (_finished) return;
            _finished = true;

            ErrorMessage = message;

            Failed?.Invoke(message);
            LaunchFinished?.Invoke();
            BackRequested?.Invoke();
        }

        private double _stageStart;
        private double _stageEnd;

        private void OnDownloadProgressUpdate(DownloadProgress dp)
        {
            var isStageTransition = !string.IsNullOrEmpty(dp.Stage) && dp.Stage != _stageText;

            if (isStageTransition)
            {
                StageText = dp.Stage;
                DetailText = "";

                if (dp.StagePercentEnd > dp.StagePercentStart)
                {
                    _stageStart = dp.StagePercentStart;
                    _stageEnd = dp.StagePercentEnd;
                    Progress = Math.Clamp(_stageStart, 0, 99);

                    if (_stageStart >= 65 && _stageEnd > 65)
                        Stage = LaunchStage.Launching;
                    else if (_stageStart < 65)
                        Stage = LaunchStage.Validating;
                }
                else if (dp.Total > 0 && dp.Done >= 0)
                {
                    Progress = Math.Clamp(dp.Percent, 0, 99);
                    if (dp.Percent >= 65 && dp.Percent < 99)
                        Stage = LaunchStage.Launching;
                }

                if (!string.IsNullOrEmpty(dp.CurrentFile))
                    DetailText = dp.CurrentFile;
                return;
            }

            double stageRange = _stageEnd - _stageStart;

            if (dp.Total > 0 && dp.Done >= 0)
            {
                double internalPercent = dp.Percent;
                double mapped = _stageStart + (internalPercent / 100.0 * stageRange);
                Progress = Math.Clamp(mapped, 0, 99);

                if (!string.IsNullOrEmpty(dp.CurrentFile))
                    DetailText = $"{dp.CurrentFile}  ({dp.Done}/{dp.Total})";
            }
            else if (!string.IsNullOrEmpty(dp.CurrentFile))
            {
                DetailText = dp.CurrentFile;
            }
        }
    }
}