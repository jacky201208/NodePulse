using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NodePulse.Helpers;
using NodePulse.Models;
using NodePulse.Services;

namespace NodePulse.ViewModels
{
    public enum InstanceFilter
    {
        All,
        Moddable,
        Release,
        Snapshot,
        AprilFools,
        Old,
        LocalImport
    }

    public class FolderEntry : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public string Path { get; }

        public string DefaultName { get; }

        public bool IsDefault { get; init; }

        private string _displayName;
        public string DisplayName
        {
            get => _displayName;
            set
            {
                if (_displayName == value) return;
                _displayName = value;
                PropertyChanged?.Invoke(this,
                    new System.ComponentModel.PropertyChangedEventArgs(nameof(DisplayName)));
            }
        }

        private bool _isRenaming;
        public bool IsRenaming
        {
            get => _isRenaming;
            set
            {
                if (_isRenaming == value) return;
                _isRenaming = value;
                PropertyChanged?.Invoke(this,
                    new System.ComponentModel.PropertyChangedEventArgs(nameof(IsRenaming)));
            }
        }

        private bool _isCurrent;
        public bool IsCurrent
        {
            get => _isCurrent;
            set
            {
                if (_isCurrent == value) return;
                _isCurrent = value;
                PropertyChanged?.Invoke(this,
                    new System.ComponentModel.PropertyChangedEventArgs(nameof(IsCurrent)));
            }
        }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this,
                    new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public FolderEntry(string path, bool isCurrent, string? customName = null)
        {
            Path = path;
            var trimmed = path.TrimEnd('\\', '/');
            var name = System.IO.Path.GetFileName(trimmed);
            if (string.IsNullOrEmpty(name)) name = path;

            if (string.Equals(trimmed, VersionScanner.DefaultMinecraftFolder.TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase))
                name = ".minecraft（默认）";

            DefaultName = name;
            _displayName = string.IsNullOrWhiteSpace(customName) ? name : customName.Trim();
            _isCurrent = isCurrent;
        }
    }

    public class InstanceViewModel : ViewModelBase
    {
        private readonly IDialogService _dialogService;

        public event Action<string>? SettingsRequested;

        public ObservableCollection<MinecraftInstance> Instances { get; } = new();

        public ObservableCollection<MinecraftInstance> FilteredInstances { get; } = new();

        private InstanceFilter _selectedFilter = InstanceFilter.All;
        public InstanceFilter SelectedFilter
        {
            get => _selectedFilter;
            set
            {
                if (!SetProperty(ref _selectedFilter, value)) return;

                OnPropertyChanged(nameof(IsAllFilterSelected));
                OnPropertyChanged(nameof(IsModdableFilterSelected));
                OnPropertyChanged(nameof(IsReleaseFilterSelected));
                OnPropertyChanged(nameof(IsSnapshotFilterSelected));
                OnPropertyChanged(nameof(IsAprilFoolsFilterSelected));
                OnPropertyChanged(nameof(IsOldFilterSelected));
                OnPropertyChanged(nameof(IsLocalImportFilterSelected));

                ApplyFilter();
            }
        }

        public bool IsAllFilterSelected => SelectedFilter == InstanceFilter.All;
        public bool IsModdableFilterSelected => SelectedFilter == InstanceFilter.Moddable;
        public bool IsReleaseFilterSelected => SelectedFilter == InstanceFilter.Release;
        public bool IsSnapshotFilterSelected => SelectedFilter == InstanceFilter.Snapshot;
        public bool IsAprilFoolsFilterSelected => SelectedFilter == InstanceFilter.AprilFools;
        public bool IsOldFilterSelected => SelectedFilter == InstanceFilter.Old;
        public bool IsLocalImportFilterSelected => SelectedFilter == InstanceFilter.LocalImport;

        private string _statusText = "";
        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        private string _searchQuery = "";
        public string SearchQuery
        {
            get => _searchQuery;
            set => SetProperty(ref _searchQuery, value);
        }

        private string _appliedQuery = "";

        private bool _isScanning;
        public bool IsScanning
        {
            get => _isScanning;
            set
            {
                if (!SetProperty(ref _isScanning, value)) return;
                OnPropertyChanged(nameof(ShowEmptyState));
                OnPropertyChanged(nameof(ShowInstanceList));
            }
        }

        public bool ShowEmptyState => !IsScanning && FilteredInstances.Count == 0;

        public bool ShowInstanceList => !IsScanning && FilteredInstances.Count > 0;

        private MinecraftInstance? _selectedInstance;
        public MinecraftInstance? SelectedInstance
        {
            get => _selectedInstance;
            set => SetProperty(ref _selectedInstance, value);
        }

        public AsyncRelayCommand RefreshCommand { get; }
        public AsyncRelayCommand SearchCommand { get; }
        public AsyncRelayCommand<MinecraftInstance> LaunchInstanceCommand { get; }
        public RelayCommand<MinecraftInstance> OpenSettingsCommand { get; }
        public RelayCommand<MinecraftInstance> DeleteInstanceCommand { get; }
        public AsyncRelayCommand ConfirmDeleteCommand { get; }
        public RelayCommand CancelDeleteCommand { get; }

        public AsyncRelayCommand ImportFolderCommand { get; }
        public AsyncRelayCommand ImportPackCommand { get; }
        public AsyncRelayCommand ConfirmImportCommand { get; }
        public RelayCommand CancelImportCommand { get; }

        public RelayCommand OpenFolderDialogCommand { get; }
        public RelayCommand<FolderEntry> SelectFolderCommand { get; }
        public RelayCommand ConfirmFolderCommand { get; }
        public RelayCommand CancelFolderCommand { get; }
        public RelayCommand<FolderEntry> RemoveFolderCommand { get; }
        public RelayCommand<FolderEntry> BeginRenameFolderCommand { get; }
        public RelayCommand<FolderEntry> CommitRenameFolderCommand { get; }
        public RelayCommand<FolderEntry> CancelRenameFolderCommand { get; }

        private bool _isFolderDialogOpen;
        public bool IsFolderDialogOpen
        {
            get => _isFolderDialogOpen;
            set => SetProperty(ref _isFolderDialogOpen, value);
        }

        private MinecraftInstance? _pendingDeleteInstance;
        public MinecraftInstance? PendingDeleteInstance
        {
            get => _pendingDeleteInstance;
            set
            {
                if (!SetProperty(ref _pendingDeleteInstance, value)) return;
                OnPropertyChanged(nameof(IsDeleteDialogOpen));
                OnPropertyChanged(nameof(DeleteDialogMessage));
                OnPropertyChanged(nameof(DeleteDialogTitle));
            }
        }

        public bool IsDeleteDialogOpen => PendingDeleteInstance is not null;

        public string DeleteDialogTitle => PendingDeleteInstance is null
            ? "删除实例"
            : $"删除实例 · {PendingDeleteInstance.Name}";

        public string DeleteDialogMessage => PendingDeleteInstance is null
            ? ""
            : $"确定要删除实例 \"{PendingDeleteInstance.Name}\" 吗？\n\n" +
              $"将删除目录：\n.minecraft\\versions\\{PendingDeleteInstance.Name}\\\n\n" +
              $"占用空间：{FormatSize(PendingDeleteInstance.TotalSize)}\n\n" +
              "此操作不可恢复！";

        private FolderEntry? _pendingFolder;
        public FolderEntry? PendingFolder
        {
            get => _pendingFolder;
            set
            {
                if (!SetProperty(ref _pendingFolder, value)) return;
                OnPropertyChanged(nameof(CanConfirmFolder));
            }
        }

        private ModpackInfo? _pendingImportPack;
        public ModpackInfo? PendingImportPack
        {
            get => _pendingImportPack;
            set
            {
                if (!SetProperty(ref _pendingImportPack, value)) return;
                OnPropertyChanged(nameof(IsImportDialogOpen));
                OnPropertyChanged(nameof(ImportDialogSummary));
                OnPropertyChanged(nameof(CanConfirmImport));
            }
        }

        private string _pendingImportName = "";
        public string PendingImportName
        {
            get => _pendingImportName;
            set
            {
                if (!SetProperty(ref _pendingImportName, value)) return;
                OnPropertyChanged(nameof(CanConfirmImport));
            }
        }

        public bool IsImportDialogOpen => PendingImportPack is not null;

        public string ImportDialogSummary => PendingImportPack is null
            ? ""
            : $"整合包：{PendingImportPack.Name}\n" +
              $"来源：{(PendingImportPack.Source == "curseforge" ? "CurseForge" : "Modrinth")}\n" +
              $"游戏版本：{PendingImportPack.McVersion}\n" +
              $"加载器：{ModpackImporter.GetLoaderLabel(PendingImportPack)}\n" +
              $"文件数量：{PendingImportPack.Files.Count}";

        public bool CanConfirmImport =>
            PendingImportPack is not null && !string.IsNullOrWhiteSpace(PendingImportName);

        public bool CanConfirmFolder =>
            PendingFolder is not null &&
            !string.Equals(PendingFolder.Path, VersionScanner.MinecraftFolder,
                StringComparison.OrdinalIgnoreCase);

        public RelayCommand<string> SelectFilterCommand { get; }

        public string MinecraftFolderPath => VersionScanner.MinecraftFolder;

        public string MinecraftFolderLabel =>
            $"当前 Minecraft 文件夹：{VersionScanner.MinecraftFolder}";

        public ObservableCollection<FolderEntry> MinecraftFolders { get; } = new();

        public RelayCommand<string> SwitchFolderCommand { get; }

        public InstanceViewModel(IDialogService dialogService)
        {
            _dialogService = dialogService;

            RefreshCommand = new AsyncRelayCommand(RefreshAsync);
            SearchCommand = new AsyncRelayCommand(SearchAsync);
            LaunchInstanceCommand = new AsyncRelayCommand<MinecraftInstance>(LaunchInstanceAsync);
            OpenSettingsCommand = new RelayCommand<MinecraftInstance>(OpenSettings);
            DeleteInstanceCommand = new RelayCommand<MinecraftInstance>(OpenDeleteDialog);
            ConfirmDeleteCommand = new AsyncRelayCommand(ConfirmDeleteAsync);
            CancelDeleteCommand = new RelayCommand(() => PendingDeleteInstance = null);

            ImportFolderCommand = new AsyncRelayCommand(ImportFolderAsync);
            ImportPackCommand = new AsyncRelayCommand(ImportPackAsync);
            ConfirmImportCommand = new AsyncRelayCommand(
                ConfirmImportAsync, () => CanConfirmImport);
            CancelImportCommand = new RelayCommand(() => PendingImportPack = null);
            SwitchFolderCommand = new RelayCommand<string>(SwitchFolder);
            SelectFilterCommand = new RelayCommand<string>(SelectFilter);

            OpenFolderDialogCommand = new RelayCommand(OpenFolderDialog);
            SelectFolderCommand = new RelayCommand<FolderEntry>(SelectFolder);
            ConfirmFolderCommand = new RelayCommand(ConfirmFolderDialog);
            CancelFolderCommand = new RelayCommand(CloseFolderDialog);
            RemoveFolderCommand = new RelayCommand<FolderEntry>(RemoveFolder);
            BeginRenameFolderCommand = new RelayCommand<FolderEntry>(BeginRenameFolder);
            CommitRenameFolderCommand = new RelayCommand<FolderEntry>(CommitRenameFolder);
            CancelRenameFolderCommand = new RelayCommand<FolderEntry>(CancelRenameFolder);

            LoadFolders();

            _ = RefreshAsync();
        }

        public Task ReloadAsync() => RefreshAsync();

        private async Task RefreshAsync()
        {
            StatusText = "正在扫描实例...";
            IsScanning = true;

            try
            {
                var list = await Task.Run(() => MinecraftInstance.ScanAll());

                Instances.Clear();
                foreach (var item in list)
                {
                    item.LoadIcon();
                    Instances.Add(item);
                }

                ApplyFilter();
            }
            finally
            {
                IsScanning = false;
            }

            OnPropertyChanged(nameof(MinecraftFolderPath));
            OnPropertyChanged(nameof(MinecraftFolderLabel));
        }

        private async Task SearchAsync()
        {
            var query = SearchQuery.Trim();

            if (query.Length == 0)
            {
                _appliedQuery = "";
                ApplyFilter();
                await RefreshAsync();
                return;
            }

            if (query == _appliedQuery)
            {
                ApplyFilter();
                return;
            }

            _appliedQuery = query;
            ApplyFilter();
        }

        private void SelectFilter(string? key)
        {
            SelectedFilter = key switch
            {
                "moddable" => InstanceFilter.Moddable,
                "release" => InstanceFilter.Release,
                "snapshot" => InstanceFilter.Snapshot,
                "aprilfools" => InstanceFilter.AprilFools,
                "old" => InstanceFilter.Old,
                "local" => InstanceFilter.LocalImport,
                _ => InstanceFilter.All
            };
        }

        private void ApplyFilter()
        {
            FilteredInstances.Clear();
            foreach (var item in Instances)
            {
                if (MatchesFilter(item))
                    FilteredInstances.Add(item);
            }

            UpdateStatusText();

            OnPropertyChanged(nameof(ShowEmptyState));
            OnPropertyChanged(nameof(ShowInstanceList));
        }

        private bool MatchesFilter(MinecraftInstance inst)
        {
            if (!MatchesSearch(inst)) return false;

            return SelectedFilter switch
            {
                InstanceFilter.Moddable => IsModdable(inst),
                InstanceFilter.Release => string.Equals(inst.Type, "release", StringComparison.OrdinalIgnoreCase),
                InstanceFilter.Snapshot => string.Equals(inst.Type, "snapshot", StringComparison.OrdinalIgnoreCase)
                                           && !IsAprilFools(inst),
                InstanceFilter.AprilFools => IsAprilFools(inst),
                InstanceFilter.Old => IsOldVersion(inst),
                InstanceFilter.LocalImport => inst.IsImported,
                _ => true
            };
        }

        private bool MatchesSearch(MinecraftInstance inst)
        {
            if (_appliedQuery.Length == 0) return true;

            return inst.Name.Contains(_appliedQuery, StringComparison.OrdinalIgnoreCase) ||
                   (inst.LoaderType?.Contains(_appliedQuery, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (inst.Type?.Contains(_appliedQuery, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        private static bool IsModdable(MinecraftInstance inst) =>
            !string.IsNullOrWhiteSpace(inst.LoaderType) &&
            !string.Equals(inst.LoaderType, "vanilla", StringComparison.OrdinalIgnoreCase);

        private static bool IsOldVersion(MinecraftInstance inst)
        {
            var type = inst.Type ?? "";
            return type.Equals("old_beta", StringComparison.OrdinalIgnoreCase) ||
                   type.Equals("old_alpha", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAprilFools(MinecraftInstance inst)
        {
            var text = $"{inst.Id} {inst.Name}";
            return VersionInfo.HasAprilFoolsMarker(text);
        }

        private void UpdateStatusText()
        {
            var trimmed = VersionScanner.MinecraftFolder.TrimEnd('\\', '/');
            var folderName = System.IO.Path.GetFileName(trimmed);
            var prefix = string.IsNullOrEmpty(folderName) ? "" : $"[{folderName}] ";

            if (Instances.Count == 0)
            {
                StatusText = prefix + "没有已安装的实例";
                return;
            }

            if (_appliedQuery.Length > 0)
            {
                StatusText = prefix + $"搜索 \"{_appliedQuery}\"：{FilteredInstances.Count} 个结果";
                return;
            }

            StatusText = SelectedFilter == InstanceFilter.All
                ? prefix + $"共 {Instances.Count} 个实例"
                : prefix + $"{GetFilterLabel(SelectedFilter)}：{FilteredInstances.Count} / {Instances.Count} 个实例";
        }

        private static string GetFilterLabel(InstanceFilter filter) => filter switch
        {
            InstanceFilter.Moddable => "可装模组",
            InstanceFilter.Release => "正式版",
            InstanceFilter.Snapshot => "预览版",
            InstanceFilter.AprilFools => "愚人节版",
            InstanceFilter.Old => "远古版",
            InstanceFilter.LocalImport => "本地导入",
            _ => "全部"
        };

        private void OpenFolderDialog()
        {
            PendingFolder = MinecraftFolders.FirstOrDefault(f =>
                string.Equals(f.Path, VersionScanner.MinecraftFolder,
                    StringComparison.OrdinalIgnoreCase));

            ApplySelectionMark();
            IsFolderDialogOpen = true;
        }

        private void CloseFolderDialog()
        {
            IsFolderDialogOpen = false;
            PendingFolder = null;
            ApplySelectionMark();
        }

        private void SelectFolder(FolderEntry? entry)
        {
            if (entry is null) return;
            PendingFolder = entry;
            ApplySelectionMark();
        }

        private void ConfirmFolderDialog()
        {
            var target = PendingFolder;
            IsFolderDialogOpen = false;
            ApplySelectionMark();
            PendingFolder = null;

            if (target is null) return;
            SwitchFolder(target.Path);
        }

        private void ApplySelectionMark()
        {
            foreach (var f in MinecraftFolders)
                f.IsSelected = ReferenceEquals(f, PendingFolder);
        }

        private void BeginRenameFolder(FolderEntry? entry)
        {
            if (entry is null) return;

            foreach (var f in MinecraftFolders)
                if (!ReferenceEquals(f, entry)) f.IsRenaming = false;

            entry.IsRenaming = true;
        }

        private void CommitRenameFolder(FolderEntry? entry)
        {
            if (entry is null) return;

            var name = (entry.DisplayName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name) ||
                string.Equals(name, entry.DefaultName, StringComparison.Ordinal))
                name = "";

            entry.DisplayName = string.IsNullOrWhiteSpace(name) ? entry.DefaultName : name;
            entry.IsRenaming = false;

            var g = GlobalSettings.Load();
            if (string.IsNullOrEmpty(name))
                g.MinecraftFolderNames.Remove(entry.Path);
            else
                g.MinecraftFolderNames[entry.Path] = name;
            g.Save();
        }

        private void CancelRenameFolder(FolderEntry? entry)
        {
            if (entry is null) return;

            var g = GlobalSettings.Load();
            g.MinecraftFolderNames.TryGetValue(entry.Path, out var custom);
            entry.DisplayName = string.IsNullOrWhiteSpace(custom)
                ? entry.DefaultName
                : custom;

            entry.IsRenaming = false;
        }

        private void RemoveFolder(FolderEntry? entry)
        {
            if (entry is null) return;
            if (entry.IsDefault) return;

            var isCurrent = string.Equals(entry.Path, VersionScanner.MinecraftFolder,
                StringComparison.OrdinalIgnoreCase);

            MinecraftFolders.Remove(entry);

            var g = GlobalSettings.Load();
            g.MinecraftFolders.RemoveAll(f =>
                string.Equals(f, entry.Path, StringComparison.OrdinalIgnoreCase));
            g.MinecraftFolderNames.Remove(entry.Path);

            if (ReferenceEquals(PendingFolder, entry))
                PendingFolder = null;

            if (isCurrent)
            {
                var fallback = VersionScanner.DefaultMinecraftFolder;
                VersionScanner.EnsureFolderExists(fallback);
                VersionScanner.MinecraftFolder = fallback;
                g.MinecraftFolder = fallback;

                SelectedFilter = InstanceFilter.All;
                OnPropertyChanged(nameof(MinecraftFolderPath));
                OnPropertyChanged(nameof(MinecraftFolderLabel));
                _ = RefreshAsync();
            }

            g.Save();

            ApplyCurrentMark();
            ApplySelectionMark();
            OnPropertyChanged(nameof(CanConfirmFolder));
        }

        private async Task ImportFolderAsync()
        {
            var path = await _dialogService.PickFolderAsync("选择要添加的 Minecraft 文件夹（.minecraft）");
            if (string.IsNullOrEmpty(path)) return;

            var mcDir = path;

            var sub = Path.Combine(path, ".minecraft");
            if (Directory.Exists(sub))
                mcDir = sub;

            if (!Directory.Exists(Path.Combine(mcDir, "versions")))
            {
                var confirm = await _dialogService.ShowConfirmAsync(
                    "添加 Minecraft 文件夹",
                    $"所选目录：\n{mcDir}\n\n未检测到 versions 文件夹，可能不是标准 Minecraft 目录。\n\n仍要添加这个目录吗？");

                if (!confirm) return;
            }

            VersionScanner.EnsureFolderExists(mcDir);

            var isDefault = string.Equals(mcDir, VersionScanner.DefaultMinecraftFolder,
                StringComparison.OrdinalIgnoreCase);

            var g = GlobalSettings.Load();
            if (!isDefault && !g.MinecraftFolders.Any(f =>
                    string.Equals(f, mcDir, StringComparison.OrdinalIgnoreCase)))
                g.MinecraftFolders.Add(mcDir);
            g.Save();

            var entry = MinecraftFolders.FirstOrDefault(f =>
                string.Equals(f.Path, mcDir, StringComparison.OrdinalIgnoreCase));

            if (entry is null)
            {
                entry = new FolderEntry(mcDir, false);
                MinecraftFolders.Add(entry);
                entry.IsRenaming = true;
            }

            PendingFolder = entry;
            ApplySelectionMark();
        }

        private async Task ImportPackAsync()
        {
            var file = await _dialogService.PickFileAsync(
                "选择整合包（CurseForge .zip / Modrinth .mrpack）",
                new[] { "*.mrpack", "*.zip" });
            if (string.IsNullOrEmpty(file)) return;

            ModpackInfo pack;
            try
            {
                pack = await Task.Run(() => ModpackImporter.Parse(file));
            }
            catch (Exception ex)
            {
                await _dialogService.ShowMessageAsync("无法识别整合包", ex.Message);
                return;
            }

            PendingImportName = ModpackImporter.GetDefaultInstanceName(pack);
            PendingImportPack = pack;
        }

        private async Task ConfirmImportAsync()
        {
            var pack = PendingImportPack;
            if (pack is null) return;

            var inputName = PendingImportName;
            if (string.IsNullOrWhiteSpace(inputName)) return;

            PendingImportPack = null;

            var instanceName = ModpackImporter.EnsureUniqueInstanceName(
                ModpackImporter.SanitizeInstanceName(inputName));

            try
            {
                var success = await DownloadViewModel.Instance
                    .InstallModpackAsync(pack, instanceName);

                await RefreshAsync();

                SelectedFilter = InstanceFilter.All;

                var target = Instances.FirstOrDefault(i =>
                    string.Equals(i.Name, instanceName, StringComparison.OrdinalIgnoreCase));

                if (target is not null)
                    SelectedInstance = target;

                if (!success)
                {
                    await _dialogService.ShowMessageAsync("导入整合包",
                        $"「{pack.Name}」导入未完全成功，请在下载管理中查看失败的文件。");
                }
            }
            catch (Exception ex)
            {
                await _dialogService.ShowMessageAsync("导入失败",
                    $"导入整合包时出错：\n{ex.Message}");
            }
        }

        private async Task LaunchInstanceAsync(MinecraftInstance? instance)
        {
            if (instance == null) return;
            StatusText = $"正在启动 {instance.Name} ...";
            try
            {
                var name = instance.Name;
                var proc = await MinecraftLauncher.LaunchAsync(name);
                StatusText = $"已启动 {name} (PID: {proc.Id})";
                await _dialogService.ShowMessageAsync("NodePulse",
                    $"已启动 {name}\n进程ID: {proc.Id}");
            }
            catch (Exception ex)
            {
                StatusText = "启动失败";
                await _dialogService.ShowMessageAsync("错误", $"启动失败：{ex.Message}");
            }
        }

        private void OpenSettings(MinecraftInstance? instance)
        {
            if (instance == null) return;
            SettingsRequested?.Invoke(instance.Name);
        }

        private void OpenDeleteDialog(MinecraftInstance? instance)
        {
            if (instance == null) return;
            PendingDeleteInstance = instance;
        }

        private async Task ConfirmDeleteAsync()
        {
            var instance = PendingDeleteInstance;
            if (instance == null) return;

            var name = instance.Name;
            PendingDeleteInstance = null;

            StatusText = $"正在删除 {name} ...";

            try
            {
                var versionDir = Path.Combine(
                    VersionScanner.MinecraftFolder, "versions", name);

                if (!Directory.Exists(versionDir))
                {
                    StatusText = $"目录不存在：{versionDir}";
                    await RefreshAsync();
                    return;
                }

                await Task.Run(() => Directory.Delete(versionDir, recursive: true));

                StatusText = $"✅ 已删除 {name}";

                await RefreshAsync();
                StatusText = $"✅ 已删除 {name}（剩余 {Instances.Count} 个实例）";
            }
            catch (UnauthorizedAccessException)
            {
                StatusText = "删除失败：权限不足";
                await _dialogService.ShowMessageAsync(
                    "删除失败",
                    $"无法删除 \"{name}\"。\n\n" +
                    "可能原因：\n" +
                    "• 该实例正在被游戏进程占用\n" +
                    "• 文件被其他程序锁定\n" +
                    "• 目录权限不足");
            }
            catch (IOException ex)
            {
                StatusText = "删除失败：文件被占用";
                await _dialogService.ShowMessageAsync(
                    "删除失败",
                    $"无法删除 \"{name}\"。\n\n" +
                    $"错误：{ex.Message}\n\n" +
                    "请关闭正在运行的游戏后重试。");
            }
            catch (Exception ex)
            {
                StatusText = "删除失败";
                await _dialogService.ShowMessageAsync("删除失败", ex.Message);
            }
        }

        private void LoadFolders()
        {
            VersionScanner.PrepareDefaultFolderOnStartup();

            var g = GlobalSettings.Load();
            var defaultFolder = VersionScanner.DefaultMinecraftFolder;

            var ordered = new List<string>();

            void AddIfMissing(string? p)
            {
                if (string.IsNullOrWhiteSpace(p)) return;
                if (string.Equals(p, defaultFolder, StringComparison.OrdinalIgnoreCase)) return;
                if (ordered.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)))
                    return;
                ordered.Add(p);
            }

            foreach (var p in g.MinecraftFolders) AddIfMissing(p);
            AddIfMissing(g.MinecraftFolder);

            MinecraftFolders.Clear();

            g.MinecraftFolderNames.TryGetValue(defaultFolder, out var defaultCustom);
            MinecraftFolders.Add(new FolderEntry(defaultFolder, false, defaultCustom)
            {
                IsDefault = true
            });

            foreach (var p in ordered)
            {
                g.MinecraftFolderNames.TryGetValue(p, out var custom);
                MinecraftFolders.Add(new FolderEntry(p, false, custom));
            }

            g.MinecraftFolders = ordered;
            g.MinecraftFolder = VersionScanner.MinecraftFolder;
            g.Save();

            ApplyCurrentMark();
        }

        private void SwitchFolder(string? path)
        {
            if (string.IsNullOrEmpty(path)) return;

            var isDefault = string.Equals(path, VersionScanner.DefaultMinecraftFolder,
                StringComparison.OrdinalIgnoreCase);

            if (isDefault)
                VersionScanner.EnsureFolderExists(path);

            if (!Directory.Exists(path))
            {
                StatusText = "文件夹不存在，无法切换";
                return;
            }

            VersionScanner.MinecraftFolder = path;
            VersionScanner.EnsureFolderExists(path);

            var g = GlobalSettings.Load();
            g.MinecraftFolder = path;
            if (!isDefault && !g.MinecraftFolders.Any(f =>
                    string.Equals(f, path, StringComparison.OrdinalIgnoreCase)))
                g.MinecraftFolders.Add(path);
            g.Save();

            if (!isDefault && !MinecraftFolders.Any(f =>
                    string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                g.MinecraftFolderNames.TryGetValue(path, out var custom);
                MinecraftFolders.Add(new FolderEntry(path, false, custom));
            }

            ApplyCurrentMark();
            OnPropertyChanged(nameof(MinecraftFolderPath));
            OnPropertyChanged(nameof(MinecraftFolderLabel));
            OnPropertyChanged(nameof(CanConfirmFolder));

            SelectedFilter = InstanceFilter.All;
            _ = RefreshAsync();
        }

        private void ApplyCurrentMark()
        {
            var cur = VersionScanner.MinecraftFolder;
            foreach (var f in MinecraftFolders)
                f.IsCurrent = string.Equals(f.Path, cur, StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("F1") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024).ToString("F1") + " MB";
            return (bytes / 1024.0 / 1024 / 1024).ToString("F2") + " GB";
        }
    }
}