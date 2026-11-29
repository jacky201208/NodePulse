using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NodePulse.Models;
using NodePulse.Services.Multiplayer;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace NodePulse.ViewModels;

public partial class MultiplayerViewModel : ObservableObject
{
    private static MultiplayerViewModel? _instance;
    public static MultiplayerViewModel Instance => _instance ??= new MultiplayerViewModel();
    public static MultiplayerViewModel? Current => _instance;

    private readonly TerracottaService _service = new();
    private bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(IsHostReady))]
    [NotifyPropertyChangedFor(nameof(IsGuestReady))]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _stateName = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped))]
    private bool _isConsentRequired;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartStatus))]
    private bool _isCoreDownloading;
    [ObservableProperty] private bool _isDownloadFailed;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartStatus))]
    private bool _isStarting;
    [ObservableProperty] private double _coreDownloadPercent;
    [ObservableProperty] private string _coreDownloadStatus = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStopped))]
    private bool _isRunning;
    [ObservableProperty] private string _roomCode = "";
    [ObservableProperty] private string _inputRoomCode = "";
    [ObservableProperty] private string _playerName = "Player";
    [ObservableProperty] private string _statusText = "未启动";
    [ObservableProperty] private string _errorText = "";
    [ObservableProperty] private string _copyrightText = "陶瓦联机 © Terracotta 团队";

    public const string ProjectUrl = "https://gitee.com/burningtnt/Terracotta";

    public bool IsStopped => !IsRunning && !IsConsentRequired;
    public bool ShowStartStatus => !IsCoreDownloading && !IsStarting;
    public bool IsIdle => IsRunning && StateName == TerracottaStateNames.Waiting;
    public bool IsBusy => StateName is TerracottaStateNames.HostScanning
                              or TerracottaStateNames.HostStarting
                              or TerracottaStateNames.GuestConnecting
                              or TerracottaStateNames.GuestStarting;
    public bool IsHostReady => StateName == TerracottaStateNames.HostOk;
    public bool IsGuestReady => StateName == TerracottaStateNames.GuestOk;
    public bool HasError => StateName == TerracottaStateNames.Exception;

    private MultiplayerViewModel()
    {
        _service.StateChanged += OnTerracottaStateChanged;
        RefreshCoreState();
    }

    public void RefreshCoreState()
    {
        IsConsentRequired = !TerracottaBinaryManager.HasAcceptedTerms();
    }

    public event EventHandler? DeclineRequested;

    [RelayCommand]
    private void AcceptTerms()
    {
        TerracottaBinaryManager.AcceptTerms();
        IsConsentRequired = false;
        RaiseDerived();

        ErrorText = "";

        _ = EnsureStartedAsync();
    }

    public async Task EnsureStartedAsync()
    {
        if (IsConsentRequired || IsRunning || IsStarting || IsCoreDownloading) return;

        if (!TerracottaBinaryManager.IsInstalled())
        {
            await DownloadCoreAsync();
            if (!TerracottaBinaryManager.IsInstalled()) return;
        }

        await StartAsync();
    }

    [RelayCommand]
    private void DeclineTerms() => DeclineRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenProjectUrl()
    {
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo
                {
                    FileName = ProjectUrl,
                    UseShellExecute = true
                });
        }
        catch { }
    }

    [RelayCommand]
    private async Task DownloadCoreAsync()
    {
        if (IsCoreDownloading) return;

        if (TerracottaBinaryManager.IsInstalled())
        {
            CoreDownloadPercent = 100;
            CoreDownloadStatus = "陶瓦联机核心已就绪";
            return;
        }

        IsCoreDownloading = true;
        IsDownloadFailed = false;
        ErrorText = "";
        CoreDownloadPercent = 0;
        CoreDownloadStatus = "正在准备下载陶瓦联机核心...";

        var globalVm = DownloadViewModel.Instance;

        var job = new DownloadJob
        {
            VersionId = "陶瓦联机核心",
            VersionName = "Terracotta",
            VersionType = "联机组件",
            State = DownloadJobState.Running,
            Cts = new CancellationTokenSource(),
            Stage = "准备下载陶瓦联机核心",
            StageDescription = "正在获取陶瓦联机核心信息...",
            FilesTotal = 1,
            LastSpeedTime = DateTime.UtcNow,
            LastByteChangeTime = DateTime.UtcNow
        };

        globalVm.AddExternalJob(job);

        var progress = new LatestOnlyProgress<TerracottaDownloadProgress>(p =>
        {
            CoreDownloadPercent = p.Percent;
            CoreDownloadStatus = p.Status;

            job.TotalPercent = p.Percent;
            job.DisplayPercent = p.Percent;
            job.StagePercent = p.Percent;
            job.FilesPercent = p.Percent;
            job.BytesPercent = p.Percent;
            job.Stage = p.Status;
            job.StageDescription = p.Status;

            if (p.Total > 0)
            {
                job.FilesTotal = 1;
                job.FilesDone = p.Percent >= 100 ? 1 : 0;
                job.DownloadedSize = FormatSize(p.Received);
                job.TotalSize = FormatSize(p.Total);
            }
            else if (p.Received > 0)
            {
                job.DownloadedSize = FormatSize(p.Received);
            }

            UpdateJobSpeed(job, p.Received);
            globalVm.NotifyExternalJobUpdated();
        });

        try
        {
            await TerracottaBinaryManager.DownloadAsync(progress, job.Cts.Token);

            job.TotalPercent = 100;
            job.DisplayPercent = 100;
            job.StagePercent = 100;
            job.FilesPercent = 100;
            job.BytesPercent = 100;
            job.FilesTotal = 1;
            job.FilesDone = 1;
            job.State = DownloadJobState.Completed;
            job.Stage = "已完成";
            job.StageDescription = "陶瓦联机核心已就绪";

            CoreDownloadPercent = 100;
            CoreDownloadStatus = "陶瓦联机核心已就绪";
            StatusText = "核心已就绪，正在启动联机...";
        }
        catch (OperationCanceledException)
        {
            job.State = DownloadJobState.Cancelled;
            job.Stage = "已取消";
            job.StageDescription = "已取消下载陶瓦联机核心";
            CoreDownloadStatus = "下载已取消";
        }
        catch (Exception ex)
        {
            job.State = DownloadJobState.Failed;
            job.Stage = "失败";
            job.StageDescription = ex.Message;
            ErrorText = ex.Message;
            CoreDownloadStatus = $"下载失败：{ex.Message}";
            IsDownloadFailed = true;
        }
        finally
        {
            IsCoreDownloading = false;
            globalVm.NotifyExternalJobUpdated();
            _ = Task.Delay(3000).ContinueWith(_ => globalVm.RemoveExternalJob(job));
        }
    }

    private static void UpdateJobSpeed(DownloadJob job, long received)
    {
        if (received <= 0) return;

        var now = DateTime.UtcNow;
        double dt = (now - job.LastSpeedTime).TotalSeconds;
        if (dt < 0.5) return;

        long delta = received - job.LastSpeedBytes;
        if (delta > 0)
        {
            double instant = delta / dt;
            job.SmoothedSpeed = job.SmoothedSpeed <= 0
                ? instant
                : job.SmoothedSpeed * 0.6 + instant * 0.4;

            job.SpeedText = $"{FormatSize(job.SmoothedSpeed)}/s";
            job.LastByteChangeTime = now;
        }

        job.LastSpeedBytes = received;
        job.LastSpeedTime = now;
    }

    private static string FormatSize(double bytes)
    {
        if (bytes < 1024) return $"{bytes:F0} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024:F1} KB";
        return $"{bytes / 1024 / 1024:F2} MB";
    }

    partial void OnIsRunningChanged(bool value)
    {
        CopyrightText = value
            ? "联机功能由陶瓦联机提供，基于 EasyTier 的联机工具"
            : "陶瓦联机 © Terracotta 团队";
    }

    private void OnTerracottaStateChanged(TerracottaState state)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            StateName = state.State ?? "";
            RoomCode = state.Room ?? "";
            UpdateStatusText();
            RaiseDerived();
        });
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(IsStopped));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsHostReady));
        OnPropertyChanged(nameof(IsGuestReady));
        OnPropertyChanged(nameof(HasError));
    }

    private void UpdateStatusText()
    {
        StatusText = StateName switch
        {
            TerracottaStateNames.Waiting => "已就绪",
            TerracottaStateNames.HostScanning => "正在创建房间...",
            TerracottaStateNames.HostStarting => "正在启动房间...",
            TerracottaStateNames.HostOk => "房间已就绪",
            TerracottaStateNames.GuestConnecting => "正在连接房主...",
            TerracottaStateNames.GuestStarting => "正在建立连接...",
            TerracottaStateNames.GuestOk => "已成功连接",
            TerracottaStateNames.Exception => "出现错误",
            "" => "未启动",
            _ => StateName
        };
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (IsRunning || IsStarting || IsCoreDownloading) return;

        if (!TerracottaBinaryManager.IsInstalled())
        {
            ErrorText = "";
            await DownloadCoreAsync();
            if (!TerracottaBinaryManager.IsInstalled()) return;
        }

        ErrorText = "";
        IsDownloadFailed = false;
        StatusText = "正在启动陶瓦联机...";
        IsStarting = true;
        try
        {
            await _service.StartAsync();
            IsRunning = true;
            RaiseDerived();
        }
        catch (Exception ex)
        {
            ErrorText = ex.Message;
            StatusText = $"启动失败：{ex.Message}";
        }
        finally
        {
            IsStarting = false;
        }
    }

    [RelayCommand]
    private async Task BeHostAsync()
    {
        ErrorText = "";
        try
        {
            await _service.SetScanningAsync(
                string.IsNullOrWhiteSpace(PlayerName) ? null : PlayerName);
        }
        catch (Exception ex)
        {
            ErrorText = ex.Message;
            StatusText = $"操作失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task BeGuestAsync()
    {
        ErrorText = "";
        if (string.IsNullOrWhiteSpace(InputRoomCode))
        {
            StatusText = "请先输入邀请码";
            return;
        }

        try
        {
            await _service.SetGuestingAsync(
                InputRoomCode.Trim(),
                string.IsNullOrWhiteSpace(PlayerName) ? null : PlayerName);
        }
        catch (Exception ex)
        {
            ErrorText = ex.Message;
            StatusText = $"加入失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task BackToIdleAsync()
    {
        try { await _service.SetWaitingAsync(); }
        catch (Exception ex) { ErrorText = ex.Message; }
    }

    public void Shutdown()
    {
        if (_disposed) return;
        _disposed = true;

        _service.StateChanged -= OnTerracottaStateChanged;
        _service.Dispose();
    }
}