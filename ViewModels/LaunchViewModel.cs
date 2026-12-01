using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using NodePulse.Helpers;
using NodePulse.Models;
using NodePulse.Services;

namespace NodePulse.ViewModels
{
    public partial class LaunchInstanceItem : ObservableObject
    {
        public string Name { get; set; } = "";
        public string Subtitle { get; set; } = "";
        public string LoaderType { get; set; } = "vanilla";

        public MinecraftInstance? Instance { get; set; }

        [ObservableProperty] private Bitmap? _iconBitmap;
        [ObservableProperty] private bool _isCurrent;

        public double IconSize => LoaderType switch
        {
            "vanilla" => 36,
            "optifine" => 44,
            "quilt" => 44,
            "forge" => 38,
            _ => 40
        };
    }

    public class LaunchViewModel : INotifyPropertyChanged
    {
        private readonly IDialogService _dialogService;

        private LaunchProgressViewModel? _currentLaunchVm;

        public event Action<LaunchProgressViewModel>? LaunchRequested;
        public event Action<string>? NotificationRequested;
        public event Action<string>? SettingsRequested;

        private List<string> _installedVersions = new();
        public List<string> InstalledVersions
        {
            get => _installedVersions;
            set { _installedVersions = value; OnPropertyChanged(); }
        }

        private string? _selectedVersion;
        public string? SelectedVersion
        {
            get => _selectedVersion;
            set
            {
                _selectedVersion = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelectedVersion));
                LaunchCommand.RaiseCanExecuteChanged();
                SaveLastSelectedVersion();

                if (!string.IsNullOrEmpty(value))
                    _ = LoadSelectedVersionInfoAsync(value);
            }
        }

        private Bitmap? _selectedVersionIcon;
        public Bitmap? SelectedVersionIcon
        {
            get => _selectedVersionIcon;
            set { _selectedVersionIcon = value; OnPropertyChanged(); }
        }

        private string _selectedVersionSubtitle = "";
        public string SelectedVersionSubtitle
        {
            get => _selectedVersionSubtitle;
            set { _selectedVersionSubtitle = value; OnPropertyChanged(); }
        }

        public bool HasSelectedVersion => !string.IsNullOrEmpty(_selectedVersion);

        public ObservableCollection<LaunchInstanceItem> InstanceItems { get; } = new();

        private bool _isPickingInstance;
        public bool IsPickingInstance
        {
            get => _isPickingInstance;
            set { _isPickingInstance = value; OnPropertyChanged(); }
        }

        private bool _isPickerLoading;
        public bool IsPickerLoading
        {
            get => _isPickerLoading;
            set { _isPickerLoading = value; OnPropertyChanged(); }
        }

        public RelayCommand OpenInstanceSettingsCommand { get; }
        public RelayCommand OpenInstancePickerCommand { get; }
        public RelayCommand CloseInstancePickerCommand { get; }
        public RelayCommand<LaunchInstanceItem> PickInstanceCommand { get; }

        private string _statusText = "";
        public string StatusText
        {
            get => _statusText;
            set
            {
                _statusText = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasStatusText));
            }
        }

        public bool HasStatusText => !string.IsNullOrEmpty(_statusText);

        private string _currentAccountText = "未选择账户";
        public string CurrentAccountText
        {
            get => _currentAccountText;
            set { _currentAccountText = value; OnPropertyChanged(); }
        }

        private string _currentAccountName = "未选择账户";
        public string CurrentAccountName
        {
            get => _currentAccountName;
            set { _currentAccountName = value; OnPropertyChanged(); }
        }

        public ObservableCollection<Account> AllAccounts { get; } = new();

        private const int PickerPageSize = 6;
        private int _pickerPage;
        public int AccountPickerPage
        {
            get => _pickerPage;
            set { _pickerPage = value; OnPropertyChanged(); RefreshPickerPage(); }
        }
        public int AccountPickerTotalPages => Math.Max(1, (AllAccounts.Count + PickerPageSize - 1) / PickerPageSize);
        public bool HasPrevPickerPage => AccountPickerPage > 0;
        public bool HasNextPickerPage => AccountPickerPage < AccountPickerTotalPages - 1;

        public ObservableCollection<Account> PagedPickerAccounts { get; } = new();

        public RelayCommand OpenAccountPickerCommand { get; }
        public RelayCommand CloseAccountPickerCommand { get; }
        public RelayCommand PrevPickerPageCommand { get; }
        public RelayCommand NextPickerPageCommand { get; }
        public RelayCommand<Account> SwitchAccountCommand { get; }

        private bool _isAccountPickerOpen;
        public bool IsAccountPickerOpen
        {
            get => _isAccountPickerOpen;
            set { _isAccountPickerOpen = value; OnPropertyChanged(); }
        }

        private string _accountAvatarInitial = "?";
        public string AccountAvatarInitial
        {
            get => _accountAvatarInitial;
            set { _accountAvatarInitial = value; OnPropertyChanged(); }
        }

        private Bitmap? _accountAvatarBitmap;
        public Bitmap? AccountAvatarBitmap
        {
            get => _accountAvatarBitmap;
            set
            {
                _accountAvatarBitmap = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasAccountAvatar));
                OnPropertyChanged(nameof(HasNoAccountAvatar));
                OnPropertyChanged(nameof(AccountAvatarBrush));
            }
        }

        public IImageBrush? AccountAvatarBrush => _accountAvatarBitmap == null
            ? null
            : new ImageBrush(_accountAvatarBitmap)
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };

        public bool HasAccountAvatar => _accountAvatarBitmap != null;
        public bool HasNoAccountAvatar => _accountAvatarBitmap == null;

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                _isLoading = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsNotLoading));
                LaunchCommand.RaiseCanExecuteChanged();
            }
        }

        private double _launchProgress;
        public double LaunchProgress
        {
            get => _launchProgress;
            set { _launchProgress = value; OnPropertyChanged(); }
        }

        private string _progressDetail = "";
        public string ProgressDetail
        {
            get => _progressDetail;
            set { _progressDetail = value; OnPropertyChanged(); }
        }

        public bool IsNotLoading => !IsLoading;
        public AsyncRelayCommand LaunchCommand { get; }

        private bool _isLaunchErrorOpen;
        public bool IsLaunchErrorOpen
        {
            get => _isLaunchErrorOpen;
            set { _isLaunchErrorOpen = value; OnPropertyChanged(); }
        }

        private string _launchErrorMessage = "";
        public string LaunchErrorMessage
        {
            get => _launchErrorMessage;
            set { _launchErrorMessage = value; OnPropertyChanged(); }
        }

        private string _launchErrorVersion = "";
        public string LaunchErrorVersion
        {
            get => _launchErrorVersion;
            set { _launchErrorVersion = value; OnPropertyChanged(); OnPropertyChanged(nameof(LaunchErrorTitle)); }
        }

        public string LaunchErrorTitle => string.IsNullOrEmpty(LaunchErrorVersion)
            ? "启动失败"
            : $"启动失败 · {LaunchErrorVersion}";

        public RelayCommand CloseLaunchErrorCommand { get; }
        public AsyncRelayCommand ExportLaunchErrorLogCommand { get; }

        public LaunchViewModel(IDialogService dialogService)
        {
            _dialogService = dialogService;

            LaunchCommand = new AsyncRelayCommand(
                DoLaunch,
                () => !IsLoading && !string.IsNullOrWhiteSpace(SelectedVersion));

            OpenInstanceSettingsCommand = new RelayCommand(OpenInstanceSettings);
            OpenInstancePickerCommand = new RelayCommand(() => _ = OpenInstancePickerAsync());
            CloseInstancePickerCommand = new RelayCommand(CloseInstancePicker);
            PickInstanceCommand = new RelayCommand<LaunchInstanceItem>(PickInstance);
            OpenAccountPickerCommand = new RelayCommand(OpenAccountPicker);
            CloseAccountPickerCommand = new RelayCommand(CloseAccountPicker);
            PrevPickerPageCommand = new RelayCommand(() => { if (HasPrevPickerPage) AccountPickerPage--; });
            NextPickerPageCommand = new RelayCommand(() => { if (HasNextPickerPage) AccountPickerPage++; });
            SwitchAccountCommand = new RelayCommand<Account>(SwitchAccount);

            CloseLaunchErrorCommand = new RelayCommand(() => IsLaunchErrorOpen = false);
            ExportLaunchErrorLogCommand = new AsyncRelayCommand(ExportLaunchErrorLogAsync);
        }

        public async Task LoadDataAsync()
        {
            IsLoading = true;
            StatusText = "正在扫描已安装版本...";

            await Task.Run(() =>
            {
                InstalledVersions = VersionScanner.GetInstalledVersions();
            });

            var g = GlobalSettings.Load();
            if (!string.IsNullOrEmpty(g.LastVersion) && InstalledVersions.Contains(g.LastVersion))
            {
                SelectedVersion = g.LastVersion;
            }
            else if (InstalledVersions.Count > 0)
            {
                SelectedVersion = InstalledVersions[0];
            }

            LoadAccounts();

            var account = AccountService.GetCurrent();
            CurrentAccountText = account?.DisplayText ?? "未选择账户（请在【账户】页面添加）";
            CurrentAccountName = account?.Username ?? "未选择账户";
            AccountAvatarInitial = GetInitial(account?.Username);

            if (account != null)
                _ = LoadAccountAvatarAsync(account);

            StatusText = InstalledVersions.Count == 0
                ? "没有已安装的游戏版本"
                : "";
            IsLoading = false;
        }

        private void LoadAccounts()
        {
            var currentId = AccountService.GetCurrent()?.Id;
            AllAccounts.Clear();
            foreach (var a in AccountService.GetAll())
            {
                a.IsCurrent = a.Id == currentId;
                AllAccounts.Add(a);
            }
        }

        private void OpenAccountPicker()
        {
            LoadAccounts();
            _pickerPage = 0;
            RefreshPickerPage();
            IsAccountPickerOpen = true;
        }

        private void CloseAccountPicker()
        {
            IsAccountPickerOpen = false;
        }

        private void RefreshPickerPage()
        {
            PagedPickerAccounts.Clear();
            var start = AccountPickerPage * PickerPageSize;
            var end = Math.Min(start + PickerPageSize, AllAccounts.Count);
            for (int i = start; i < end; i++)
                PagedPickerAccounts.Add(AllAccounts[i]);

            OnPropertyChanged(nameof(HasPrevPickerPage));
            OnPropertyChanged(nameof(HasNextPickerPage));
            OnPropertyChanged(nameof(AccountPickerTotalPages));

            _ = LoadPickerAvatarsAsync();
        }

        private async Task LoadPickerAvatarsAsync()
        {
            var snapshot = PagedPickerAccounts.ToList();
            foreach (var acc in snapshot)
            {
                if (acc.AvatarBitmap != null) continue;

                var bmp = await AccountViewModel.LoadSkinInternalAsync(acc, isCard: true);

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    acc.AvatarBitmap = bmp;
                    int idx = PagedPickerAccounts.IndexOf(acc);
                    if (idx >= 0)
                        PagedPickerAccounts[idx] = acc;
                });
            }
        }

        private void SwitchAccount(Account? acc)
        {
            if (acc == null) return;

            if (!AccountService.SetCurrent(acc.Id))
                return;

            IsAccountPickerOpen = false;
            LoadAccounts();
            RefreshPickerPage();

            CurrentAccountText = acc.DisplayText;
            CurrentAccountName = acc.Username;
            AccountAvatarInitial = GetInitial(acc.Username);

            AccountAvatarBitmap = null;
            _ = LoadAccountAvatarAsync(acc);

            StatusText = $"已切换到账号：{acc.Username}";
        }

        private static string GetInitial(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var trimmed = name.Trim();
            return trimmed.Length > 0
                ? trimmed.Substring(0, 1).ToUpperInvariant()
                : "?";
        }

        private async Task LoadAccountAvatarAsync(Account acc)
        {
            try
            {
                Bitmap? bmp = null;

                if (!string.IsNullOrEmpty(acc.LocalSkinPath))
                {
                    string? builtinName = null;
                    if (acc.LocalSkinPath == "__alex__")
                        builtinName = "Alex";
                    else if (BuiltInSkinService.TryGetName(acc.LocalSkinPath, out var n))
                        builtinName = n;

                    if (builtinName != null)
                    {
                        var builtinBytes = BuiltInSkinService.ReadBytes(builtinName);
                        if (builtinBytes != null)
                            bmp = CropHeadFromSkin(builtinBytes);
                    }
                    else if (File.Exists(acc.LocalSkinPath))
                    {
                        var bytes = await File.ReadAllBytesAsync(acc.LocalSkinPath);
                        if (bytes.Length > 100)
                            bmp = CropHeadFromSkin(bytes);
                    }
                }

                if (bmp == null && acc.AccountType == "yggdrasil" &&
                    !string.IsNullOrEmpty(acc.ApiRoot))
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("NodePulse/1.0");

                    var skinUrl = await FetchYggdrasilSkinUrlAsync(http, acc);
                    if (!string.IsNullOrEmpty(skinUrl))
                    {
                        try
                        {
                            var bytes = await http.GetByteArrayAsync(skinUrl);
                            if (bytes.Length > 100)
                                bmp = CropHeadFromSkin(bytes);
                        }
                        catch { }
                    }
                }

                if (bmp == null && acc.AccountType == "microsoft")
                    bmp = await LoadAvatarFromMcHeadsAsync(acc.Username);

                if (bmp == null)
                {
                    var steveBytes = BuiltInSkinService.ReadBytes("Steve");
                    if (steveBytes != null)
                        bmp = CropHeadFromSkin(steveBytes);
                }

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    AccountAvatarBitmap = bmp;
                });
            }
            catch
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    AccountAvatarBitmap = null;
                });
            }
        }

        private static async Task<Bitmap?> LoadAvatarFromMcHeadsAsync(string username)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("NodePulse/1.0");

                var url = $"https://mc-heads.net/avatar/" +
                          $"{Uri.EscapeDataString(username)}/256";

                var bytes = await http.GetByteArrayAsync(url);
                if (bytes.Length < 100) return null;

                using var ms = new MemoryStream(bytes);
                return new Bitmap(ms);
            }
            catch { return null; }
        }

        private static async Task<string?> FetchYggdrasilSkinUrlAsync(
            HttpClient http, Account account)
        {
            try
            {
                var apiRoot = NormalizeApiRoot(account.ApiRoot);
                var uuidNoDash = account.Uuid.Replace("-", "").ToLowerInvariant();
                var url = $"{apiRoot}/sessionserver/session/minecraft/profile/{uuidNoDash}?unsigned=false";

                var json = await http.GetStringAsync(url);
                var node = JsonNode.Parse(json)?.AsObject();
                var props = node?["properties"]?.AsArray();
                if (props == null) return null;

                foreach (var prop in props)
                {
                    var name = prop?["name"]?.GetValue<string>();
                    if (name != "textures") continue;

                    var value = prop?["value"]?.GetValue<string>();
                    if (string.IsNullOrEmpty(value)) continue;

                    var decoded = Encoding.UTF8.GetString(
                        Convert.FromBase64String(value));
                    var texRoot = JsonNode.Parse(decoded)?.AsObject();
                    var skinUrl = texRoot?["textures"]?["SKIN"]?["url"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(skinUrl))
                        return skinUrl;
                }
            }
            catch { }

            return null;
        }

        private static string NormalizeApiRoot(string raw)
        {
            var root = raw.Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(root)) return root;

            if (root.EndsWith("/api/yggdrasil", StringComparison.OrdinalIgnoreCase))
                return root;

            var idx = root.IndexOf("/api/yggdrasil", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
                return root.Substring(0, idx + "/api/yggdrasil".Length);

            return root + "/api/yggdrasil";
        }

        private static Bitmap? CropHeadFromSkin(byte[] skinBytes)
        {
            try
            {
                using var ms = new MemoryStream(skinBytes);
                using var src = new Bitmap(ms);

                int w = src.PixelSize.Width;
                int h = src.PixelSize.Height;
                if (w != h || w < 64) return null;

                int scale = w / 64;
                if (scale < 1) scale = 1;

                const int outSize = 256;
                var output = new RenderTargetBitmap(new PixelSize(outSize, outSize));

                using (var ctx = output.CreateDrawingContext(false))
                {
                    var srcRect = new Rect(8 * scale, 8 * scale, 8 * scale, 8 * scale);
                    var dstRect = new Rect(0, 0, outSize, outSize);

                    using (ctx.PushRenderOptions(new RenderOptions
                    {
                        BitmapInterpolationMode = BitmapInterpolationMode.None
                    }))
                    {
                        ctx.DrawImage(src, srcRect, dstRect);
                    }
                }

                return output;
            }
            catch { return null; }
        }

        private async Task LoadSelectedVersionInfoAsync(string versionName)
        {
            try
            {
                var inst = await Task.Run(() =>
                    MinecraftInstance.ScanAll()
                        .FirstOrDefault(i => i.Name == versionName));

                if (inst == null) return;

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    try { inst.LoadIcon(); } catch { }

                    SelectedVersionIcon = inst.IconBitmap;

                    var loader = inst.LoaderType switch
                    {
                        "fabric" => "Fabric",
                        "forge" => "Forge",
                        "neoforge" => "NeoForge",
                        "quilt" => "Quilt",
                        "optifine" => "OptiFine",
                        _ => "原版"
                    };

                    SelectedVersionSubtitle =
                        $"{loader}  ·  Java {inst.DisplayJavaMajor}";
                });
            }
            catch { }
        }

        private void SaveLastSelectedVersion()
        {
            if (string.IsNullOrWhiteSpace(SelectedVersion)) return;
            var g = GlobalSettings.Load();
            g.LastVersion = SelectedVersion;
            g.Save();
        }

        private void OpenInstanceSettings()
        {
            if (string.IsNullOrWhiteSpace(SelectedVersion)) return;
            SettingsRequested?.Invoke(SelectedVersion);
        }

        private async Task OpenInstancePickerAsync()
        {
            IsPickingInstance = true;
            IsPickerLoading = true;
            InstanceItems.Clear();

            try
            {
                var instances = await Task.Run(() => MinecraftInstance.ScanAll());

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    foreach (var inst in instances)
                    {
                        try { inst.LoadIcon(); } catch { }

                        var loader = inst.LoaderType switch
                        {
                            "fabric" => "Fabric",
                            "forge" => "Forge",
                            "neoforge" => "NeoForge",
                            "quilt" => "Quilt",
                            "optifine" => "OptiFine",
                            _ => "原版"
                        };

                        InstanceItems.Add(new LaunchInstanceItem
                        {
                            Name = inst.Name,
                            Subtitle = $"{loader}  ·  Java {inst.DisplayJavaMajor}  ·  {FormatSize(inst.TotalSize)}",
                            LoaderType = inst.LoaderType,
                            IconBitmap = inst.IconBitmap,
                            IsCurrent = string.Equals(inst.Name, SelectedVersion,
                                StringComparison.OrdinalIgnoreCase)
                        });
                    }
                });
            }
            catch { }

            IsPickerLoading = false;
        }

        private void CloseInstancePicker()
        {
            IsPickingInstance = false;
            InstanceItems.Clear();
        }

        private void PickInstance(LaunchInstanceItem? item)
        {
            if (item == null) return;

            SelectedVersion = item.Name;
            CloseInstancePicker();
            StatusText = $"已选择：{item.Name}";
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("F1") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024).ToString("F1") + " MB";
            return (bytes / 1024.0 / 1024 / 1024).ToString("F2") + " GB";
        }

        private async Task DoLaunch()
        {
            if (string.IsNullOrWhiteSpace(SelectedVersion)) return;

            var account = AccountService.GetCurrent();
            if (account == null)
            {
                await _dialogService.ShowMessageAsync("提示",
                    "还没有账户，请先到【账户】页面添加一个离线账户。");
                return;
            }

            var ver = SelectedVersion;
            var subtitle = SelectedVersionSubtitle;
            var icon = SelectedVersionIcon;

            var vm = new LaunchProgressViewModel();
            _currentLaunchVm = vm;
            vm.LaunchFinished += OnLaunchFinished;
            vm.Failed += OnLaunchFailed;

            LaunchRequested?.Invoke(vm);

            await vm.StartAsync(
                ver, subtitle, icon,
                async (progress) =>
                {
                    progress.Report(new DownloadProgress
                    {
                        Done = 0,
                        Total = 100,
                        Stage = "检查 Java 运行时",
                        StagePercentStart = 0,
                        StagePercentEnd = 12,
                        CurrentFile = "正在检查 Java 运行时..."
                    });

                    var instanceSettings = InstanceSettings.Load(ver);
                    var useAutoJava = instanceSettings.UseAutoJava ||
                                      string.IsNullOrWhiteSpace(instanceSettings.JavaPath);

                    if (useAutoJava)
                    {
                        var (requiredJava, maxJava) = MinecraftLauncher.GetJavaRangeFor(ver);

                        if (VersionDownloader.FindInstalledJava(requiredJava, maxJava) is null)
                        {
                            progress.Report(new DownloadProgress
                            {
                                Stage = "下载 Java 运行时",
                                StagePercentStart = 0,
                                StagePercentEnd = 12,
                                CurrentFile = $"本机缺少 Java {requiredJava}，正在自动下载..."
                            });

                            await VersionDownloader.EnsureJavaRuntimeAsync(
                                requiredJava, progress, maxMajor: maxJava);
                        }
                    }

                    progress.Report(new DownloadProgress
                    {
                        Done = 0,
                        Total = 100,
                        Stage = "补全文件",
                        StagePercentStart = 0,
                        StagePercentEnd = 65,
                        CurrentFile = "正在检查游戏文件完整性..."
                    });

                    await MinecraftLauncher.ValidateAndRepairAsync(ver, progress);

                    progress.Report(new DownloadProgress
                    {
                        Done = 65,
                        Total = 100,
                        Stage = "启动游戏",
                        StagePercentStart = 65,
                        StagePercentEnd = 90,
                        CurrentFile = "正在启动游戏进程..."
                    });

                    Process? proc = null;
                    Exception? launchEx = null;

                    try
                    {
                        proc = await MinecraftLauncher.LaunchAsync(ver, null, progress, 65, 90);
                    }
                    catch (Exception ex)
                    {
                        launchEx = ex;
                    }

                    if (launchEx != null || proc == null)
                    {
                        Dispatcher.UIThread.Post(() =>
                            vm.SetFailed(launchEx?.Message ?? "未知错误"));
                        return;
                    }

                    progress.Report(new DownloadProgress
                    {
                        Done = 99,
                        Total = 100,
                        Stage = "等待游戏窗口"
                    });

                    string? failReason = await WaitForGameWindowAsync(proc);

                    if (failReason == null)
                    {
                        Dispatcher.UIThread.Post(() => vm.SetComplete());
                    }
                    else
                    {
                        Dispatcher.UIThread.Post(() =>
                            vm.SetFailed(failReason));
                    }
                });
        }

        private void OnLaunchFinished()
        {
            if (_currentLaunchVm == null) return;
            _currentLaunchVm.LaunchFinished -= OnLaunchFinished;
            _currentLaunchVm.Failed -= OnLaunchFailed;

            if (_currentLaunchVm.IsComplete)
            {
                StatusText = $"{SelectedVersion} 已启动";
                NotificationRequested?.Invoke($"「{SelectedVersion}」已启动！");
            }
            else
            {
                StatusText = "";
            }
        }

        private void OnLaunchFailed(string message)
        {
            var version = SelectedVersion ?? "";
            LaunchErrorVersion = version;

            _ = Task.Run(() =>
            {
                string analyzed;
                try { analyzed = AnalyzeLaunchFailure(message, version); }
                catch { analyzed = message; }

                Dispatcher.UIThread.Post(() =>
                {
                    LaunchErrorMessage = analyzed;
                    IsLaunchErrorOpen = true;
                });
            });
        }

        private async Task ExportLaunchErrorLogAsync()
        {
            var logPath = Path.Combine(PathHelper.LogsDirectory, "mc-latest.log");

            var target = await _dialogService.ShowSaveFileAsync(
                "导出错误日志",
                $"launch-error-{DateTime.Now:yyyyMMdd-HHmmss}.log",
                "log");

            if (string.IsNullOrEmpty(target)) return;

            try
            {
                if (File.Exists(logPath))
                {
                    File.Copy(logPath, target, true);
                }
                else
                {
                    await File.WriteAllTextAsync(target,
                        $"启动失败\n版本：{LaunchErrorVersion}\n时间：{DateTime.Now}\n\n{LaunchErrorMessage}");
                }

                NotificationRequested?.Invoke("错误日志已导出");
            }
            catch (Exception ex)
            {
                await _dialogService.ShowMessageAsync("导出失败", ex.Message);
            }
        }

        private static async Task<string?> WaitForGameWindowAsync(Process proc)
        {
            var sw = Stopwatch.StartNew();
            var timeout = TimeSpan.FromMinutes(5);

            int pid = 0;
            try { pid = proc.Id; } catch { }

            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

            while (sw.Elapsed < timeout)
            {
                bool exited;
                try
                {
                    proc.Refresh();
                    exited = proc.HasExited;
                }
                catch
                {
                    exited = true;
                }

                if (exited)
                {
                    int exitCode = -1;
                    try { exitCode = proc.ExitCode; } catch { }

                    return exitCode == 0 ? null : BuildLaunchFailureMessage(proc);
                }

                if (isWindows)
                {
                    if (pid > 0 && HasVisibleWindow(pid))
                        return null;
                }
                else if (sw.Elapsed > TimeSpan.FromSeconds(20))
                {
                    return null;
                }

                await Task.Delay(300);
            }

            return "等待游戏窗口超时（5 分钟），请检查 mc-latest.log";
        }

        private static bool HasVisibleWindow(int processId)
        {
            try
            {
                bool found = false;

                EnumWindows((hWnd, _) =>
                {
                    uint owner;
                    if (GetWindowThreadProcessId(hWnd, out owner) == 0 || owner != (uint)processId)
                        return true;

                    if (!IsWindowVisible(hWnd))
                        return true;

                    NativeRect rect;
                    if (!GetWindowRect(hWnd, out rect))
                        return true;

                    if (rect.Right - rect.Left < 100 || rect.Bottom - rect.Top < 100)
                        return true;

                    found = true;
                    return false;
                }, IntPtr.Zero);

                return found;
            }
            catch
            {
                return false;
            }
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

        private static string BuildLaunchFailureMessage(Process proc)
        {
            var analyzed = AnalyzeLogTail(ReadLogTail(80));
            if (analyzed != null) return analyzed;

            try
            {
                return $"游戏进程已退出（退出码 {proc.ExitCode}），详情见 mc-latest.log。";
            }
            catch
            {
                return "游戏进程已退出，详情见 mc-latest.log。";
            }
        }

        private static string AnalyzeLaunchFailure(string rawMessage, string version)
        {
            var analyzed = AnalyzeLogTail(ReadLogTail(80));
            if (analyzed != null) return analyzed;

            var javaHint = AnalyzeJavaCompatibility(version);
            if (javaHint != null) return javaHint;

            if (string.IsNullOrWhiteSpace(rawMessage))
                return "启动失败，详情见 mc-latest.log。";

            return rawMessage;
        }

        private static string? AnalyzeJavaCompatibility(string version)
        {
            if (string.IsNullOrEmpty(version)) return null;

            var javaPath = ReadJavaPathFromLog();
            if (string.IsNullOrEmpty(javaPath) || !File.Exists(javaPath))
            {
                var settings = InstanceSettings.Load(version);
                javaPath = settings.UseAutoJava ? "" : settings.JavaPath;
            }

            if (string.IsNullOrEmpty(javaPath) || !File.Exists(javaPath)) return null;

            JavaInfo? java;
            try { java = JavaInfo.Probe(javaPath); } catch { return null; }
            if (java == null || java.MajorVersion <= 0) return null;

            var (minJava, maxJava) = MinecraftLauncher.GetJavaRangeFor(version);
            if (maxJava <= 0 || java.MajorVersion <= maxJava) return null;

            var recommended = minJava == maxJava
                ? $"Java {minJava}"
                : $"Java {minJava} ~ {maxJava}";
            var isJdk = IsJdkRuntime(javaPath);

            var detail = isJdk
                ? $"当前实例「{version}」使用的是 JDK（Java {java.MajorVersion}），该版本适合的运行时是 {recommended}。"
                : $"当前实例「{version}」使用的是 Java {java.MajorVersion}，该版本适合的运行时是 {recommended}。";

            return "游戏可能正在使用 JDK，或当前 Java 版本过高。\n\n" + detail +
                   "\n\n你可以尝试：在实例设置中改用常规 JRE 或其他适合该实例的 Java 后再试。";
        }

        private static string ReadJavaPathFromLog()
        {
            string logPath = Path.Combine(PathHelper.LogsDirectory, "mc-latest.log");
            const string prefix = "=== Java:";

            try
            {
                if (!File.Exists(logPath)) return "";

                using var stream = new FileStream(logPath, FileMode.Open,
                    FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);

                for (int i = 0; i < 5; i++)
                {
                    var line = reader.ReadLine();
                    if (line == null) break;
                    if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

                    return line.Substring(prefix.Length).Trim().TrimEnd('=').Trim();
                }
            }
            catch { }

            return "";
        }

        private static bool IsJdkRuntime(string javaExePath)
        {
            try
            {
                var dir = Path.GetDirectoryName(javaExePath);
                if (string.IsNullOrEmpty(dir)) return false;

                var javac = Path.Combine(dir,
                    PlatformHelper.IsWindows ? "javac.exe" : "javac");
                if (File.Exists(javac)) return true;

                var parent = Path.GetDirectoryName(dir);
                return !string.IsNullOrEmpty(parent) &&
                       Path.GetFileName(parent).Contains("jdk",
                           StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string ReadLogTail(int lineCount)
        {
            string logPath = Path.Combine(PathHelper.LogsDirectory, "mc-latest.log");

            try
            {
                if (!File.Exists(logPath)) return "";

                var buffer = new Queue<string>(lineCount + 1);

                using var stream = new FileStream(logPath, FileMode.Open,
                    FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);

                while (!reader.EndOfStream)
                {
                    var line = reader.ReadLine();
                    if (line == null) break;

                    buffer.Enqueue(line);
                    if (buffer.Count > lineCount)
                        buffer.Dequeue();
                }

                return string.Join(Environment.NewLine, buffer);
            }
            catch { }

            return "";
        }

        private static string? AnalyzeLogTail(string tail)
        {
            if (string.IsNullOrEmpty(tail)) return null;

            if (tail.Contains("UnsupportedClassVersionError", StringComparison.OrdinalIgnoreCase))
            {
                int needMajor = 0;
                int curMajor = 0;

                var need = System.Text.RegularExpressions.Regex.Match(
                    tail, @"class file version (\d+)");
                if (need.Success)
                    needMajor = (int.Parse(need.Groups[1].Value) - 44);

                var cur = System.Text.RegularExpressions.Regex.Match(
                    tail, @"class file versions up to (\d+)");
                if (cur.Success)
                    curMajor = (int.Parse(cur.Groups[1].Value) - 44);

                return $"该游戏版本需要 Java {needMajor}，但启动器使用的是 Java {curMajor}。" +
                       $"请在实例设置里把 Java 指定为 Java {needMajor}（或重新下载该版本以自动安装 Java 运行时）。";
            }

            if (tail.Contains("Could not reserve enough space", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("Invalid maximum heap size", StringComparison.OrdinalIgnoreCase))
                return "分配的内存过大，游戏无法启动。请在实例设置里调小最大内存后重试。";

            if (tail.Contains("InaccessibleObjectException", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("Unable to make field", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("Unable to make member", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("module java.base does not", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("Unsupported class file major version", StringComparison.OrdinalIgnoreCase))
                return "游戏可能正在使用 JDK，或当前 Java 版本过高。\n\n" +
                       "旧版本游戏或 Forge 无法在 Java 9 及以上运行，当前 Java 版本偏高。\n\n" +
                       "你可以尝试：在实例设置中改用常规 JRE 或其他适合该实例的 Java 后再试。";

            if (tail.Contains("java.lang.OutOfMemoryError", StringComparison.OrdinalIgnoreCase))
                return "游戏内存不足，请在实例设置里调大最大内存。";

            if (tail.Contains("Missing or unsupported mandatory dependencies", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("Incompatible mod set", StringComparison.OrdinalIgnoreCase))
                return "模组之间存在不兼容或缺少前置模组，请检查实例的模组列表。";

            if (tail.Contains("Could not find or load main class", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("ClassNotFoundException", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("NoClassDefFoundError", StringComparison.OrdinalIgnoreCase))
                return "缺少游戏主类或依赖库，请在下载管理中重新下载该版本。";

            if (tail.Contains("NoSuchMethodError", StringComparison.OrdinalIgnoreCase))
                return "模组或加载器版本不匹配，请检查该实例的模组与加载器版本。";

            if (tail.Contains("GLFW error", StringComparison.OrdinalIgnoreCase) ||
                tail.Contains("Pixel format not accelerated", StringComparison.OrdinalIgnoreCase))
                return "显卡驱动或图形环境异常，请更新显卡驱动后重试。";

            if (tail.Contains("Exception in thread \"main\"", StringComparison.OrdinalIgnoreCase))
                return "游戏启动时崩溃，详情见 mc-latest.log。";

            return null;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? prop = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
    }
}