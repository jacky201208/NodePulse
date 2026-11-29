using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NodePulse.Models;
using NodePulse.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NodePulse.ViewModels;

public partial class ContentDownloadViewModel : ObservableObject
{
    public string ProjectType { get; }
    public string DisplayName { get; }
    public string DefaultSubFolder { get; }

    public ObservableCollection<string> DataSourceOptions { get; } = new()
    {
        "全部", "Modrinth", "CurseForge"
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurseForge))]
    [NotifyPropertyChangedFor(nameof(IsModrinth))]
    [NotifyPropertyChangedFor(nameof(IsMerged))]
    [NotifyPropertyChangedFor(nameof(SourceBadgeVisibility))]
    private string _selectedDataSource = "全部";

    public bool IsCurseForge => SelectedDataSource == "CurseForge";
    public bool IsModrinth => SelectedDataSource == "Modrinth";
    public bool IsMerged => SelectedDataSource == "全部";
    public bool SourceBadgeVisibility => !IsMerged;

    private const int PageSize = 20;

    public event Action? ResultsUpdated;

    private static List<MinecraftInstance>? _cachedInstances;
    private static readonly object _instancesLock = new();

    private string _lastQuery = "";
    private string? _lastGameVersion;
    private string? _lastLoader;
    private bool _lastSortByDownloads;
    private bool _isPopularMode;

    public ContentDownloadViewModel(string projectType, string displayName, string defaultSubFolder)
    {
        ProjectType = projectType;
        DisplayName = displayName;
        DefaultSubFolder = defaultSubFolder;

        if (projectType == "world")
        {
            DataSourceOptions.Clear();
            DataSourceOptions.Add("CurseForge");
            _selectedDataSource = "CurseForge";
        }
    }

    public IDialogService? DialogService { get; set; }
    public event Action<string>? NotificationRequested;

    [ObservableProperty] private string _searchQuery = "";
    [ObservableProperty] private bool _isSearching;

    public ObservableCollection<string> LoaderOptions { get; } = new()
    {
        "全部", "Fabric", "Forge", "NeoForge", "Quilt"
    };

    public ObservableCollection<string> GameVersionOptions { get; } = new()
    {
        "全部", "1.21.4", "1.21.3", "1.21.1", "1.21", "1.20.6", "1.20.4", "1.20.1",
        "1.19.4", "1.19.2", "1.18.2", "1.17.1", "1.16.5", "1.12.2", "1.7.10"
    };

    public ObservableCollection<string> SortOptions { get; } = new()
    {
        "相关度", "下载量", "关注数"
    };

    [ObservableProperty] private string _selectedLoader = "全部";
    [ObservableProperty] private string _selectedGameVersion = "全部";
    [ObservableProperty] private string _selectedSort = "相关度";

    public ObservableCollection<ModrinthSearchHit> SearchResults { get; } = new();

    [ObservableProperty] private string _statusMessage = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageInfoText))]
    [NotifyPropertyChangedFor(nameof(CanGoPrev))]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    private int _currentPage = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageInfoText))]
    [NotifyPropertyChangedFor(nameof(CanGoPrev))]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    private int _totalPages = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageInfoText))]
    private int _totalCount = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoPrev))]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    private bool _isPageLoading;

    [ObservableProperty] private bool _isFirstLoading;

    public bool CanGoPrev => CurrentPage > 1 && !IsPageLoading;
    public bool CanGoNext => CurrentPage < TotalPages && !IsPageLoading;

    public string PageInfoText =>
        TotalPages > 0
            ? $"第 {CurrentPage} / {TotalPages} 页  ·  共 {TotalCount} 项"
            : "";

    [ObservableProperty] private bool _isDetailView;
    [ObservableProperty] private bool _isLoadingDetail;
    [ObservableProperty] private bool _isDescriptionOpen;

    [ObservableProperty] private ModrinthProject? _currentProject;

    public ObservableCollection<VersionGroup> VersionGroups { get; } = new();

    private string _preferredGameVersion = "";
    private string _preferredLoader = "";

    private List<ModrinthVersion> _detailVersions = new();

    public ObservableCollection<MinecraftInstance> Instances { get; } = new();
    [ObservableProperty] private MinecraftInstance? _selectedInstance;

    public ObservableCollection<LaunchInstanceItem> InstancePickerItems { get; } = new();

    [ObservableProperty] private bool _isInstancePickerOpen;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPickerEmpty))]
    private bool _isInstancePickerLoading;

    public string PickerTitle => IsWorld || IsResourcePack ? "选择保存到的实例" : "选择游戏实例";

    public string PickerSubtitle => IsWorld
        ? "存档将保存到所选实例的 saves 目录"
        : IsResourcePack
            ? "资源包将保存到所选实例的 resourcepacks 目录"
            : "点击任意实例右侧的「选择」按钮即可指定安装目录";

    public string PickerEmptyText => IsWorld || IsResourcePack
        ? "没有可用的游戏实例"
        : "没有可安装模组的实例";

    public bool ShowPickerEmpty => !IsInstancePickerLoading && InstancePickerItems.Count == 0;

    public string SelectedInstanceName =>
        SelectedInstance?.Name ?? "未选择实例";

    partial void OnSelectedInstanceChanged(MinecraftInstance? value)
    {
        OnPropertyChanged(nameof(SelectedInstanceName));
        ApplyVersionGroups();
    }

    [RelayCommand]
    private async Task OpenInstancePickerAsync()
    {
        IsInstancePickerOpen = true;
        IsInstancePickerLoading = true;
        InstancePickerItems.Clear();

        try
        {
            if (Instances.Count == 0)
                await LoadInstancesAsync();

            var source = IsWorld || IsResourcePack
                ? Instances.ToList()
                : Instances.Where(i => IsModdableLoader(i.LoaderType)).ToList();

            foreach (var inst in source)
            {
                try { inst.LoadIcon(); } catch { }

                InstancePickerItems.Add(new LaunchInstanceItem
                {
                    Name = inst.Name,
                    Subtitle = $"{LoaderDisplayName(inst.LoaderType)}  ·  Java {inst.DisplayJavaMajor}  ·  {FormatInstanceSize(inst.TotalSize)}",
                    LoaderType = inst.LoaderType,
                    IconBitmap = inst.IconBitmap,
                    Instance = inst,
                    IsCurrent = SelectedInstance != null &&
                        string.Equals(inst.Name, SelectedInstance.Name, StringComparison.OrdinalIgnoreCase)
                });
            }
        }
        catch { }
        finally
        {
            IsInstancePickerLoading = false;
        }
    }

    [RelayCommand]
    private void CloseInstancePicker()
    {
        IsInstancePickerOpen = false;
        InstancePickerItems.Clear();
    }

    [RelayCommand]
    private void PickInstance(LaunchInstanceItem? item)
    {
        if (item?.Instance != null)
        {
            SelectedInstance = item.Instance;
            StatusMessage = IsWorld || IsResourcePack
                ? $"已选择保存到：{item.Instance.Name}"
                : $"已选择安装到：{item.Instance.Name}";
        }

        CloseInstancePicker();
    }

    private static bool IsModdableLoader(string loaderType) => loaderType switch
    {
        "fabric" or "forge" or "neoforge" or "quilt" => true,
        _ => false
    };

    private static string LoaderDisplayName(string loaderType) => loaderType switch
    {
        "fabric" => "Fabric",
        "forge" => "Forge",
        "neoforge" => "NeoForge",
        "quilt" => "Quilt",
        "optifine" => "OptiFine",
        _ => "原版"
    };

    private static string FormatInstanceSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1024.0 / 1024:F1} MB";
        return $"{bytes / 1024.0 / 1024 / 1024:F2} GB";
    }

    public ObservableCollection<ModDownloadJob> DownloadJobs { get; } = new();

    public async Task LoadInstancesAsync()
    {
        try
        {
            var list = _cachedInstances;
            if (list == null)
            {
                list = await Task.Run(() => MinecraftInstance.ScanAll());
                lock (_instancesLock)
                {
                    _cachedInstances ??= list;
                    list = _cachedInstances;
                }
            }

            Instances.Clear();
            foreach (var inst in list)
                Instances.Add(inst);

            AutoSelectTargetInstance();
        }
        catch { }
    }

    private void AutoSelectTargetInstance()
    {
        if (Instances.Count == 0) return;

        var lastVersion = GlobalSettings.Load().LastVersion;

        if (!string.IsNullOrWhiteSpace(lastVersion))
        {
            var match = Instances.FirstOrDefault(i => i.Name == lastVersion);

            if (match != null)
            {
                SelectedInstance = match;
                return;
            }
        }

        SelectedInstance ??= Instances[0];
    }

    public static void InvalidateInstanceCache()
    {
        lock (_instancesLock) { _cachedInstances = null; }
    }

    public void ReleaseIcons()
    {
        foreach (var hit in SearchResults)
        {
            try { hit.IconBitmap = null; } catch { }
        }

        try
        {
            if (CurrentProject != null)
                CurrentProject.IconBitmap = null;
        }
        catch { }
    }

    public void ReleaseAll()
    {
        ReleaseIcons();
        SearchResults.Clear();
        VersionGroups.Clear();
        _detailVersions = new();
        DownloadJobs.Clear();
        CurrentProject = null;
        CurrentPage = 1;
        TotalPages = 0;
        TotalCount = 0;
    }

    private void ClearCurrentResults()
    {
        foreach (var hit in SearchResults)
        {
            try { hit.IconBitmap = null; } catch { }
        }
        SearchResults.Clear();
    }

    private async Task LoadPageAsync()
    {
        if (IsPageLoading) return;

        IsPageLoading = true;
        ClearCurrentResults();

        try
        {
            int offset = (CurrentPage - 1) * PageSize;

            if (IsMerged)
            {
                int halfOffset = (CurrentPage - 1) * (PageSize / 2);
                await LoadMergedPageAsync(halfOffset);
            }
            else if (IsCurseForge)
            {
                await LoadCurseForgePageAsync(offset);
            }
            else
            {
                await LoadModrinthPageAsync(offset);
            }

            ResultsUpdated?.Invoke();

            _ = TranslateResultsAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败：{ex.Message}";
        }
        finally
        {
            IsPageLoading = false;
            OnPropertyChanged(nameof(CanGoPrev));
            OnPropertyChanged(nameof(CanGoNext));
        }
    }

    private async Task LoadModrinthPageAsync(int offset)
    {
        var resp = await ModrinthService.SearchModsAsync(
            _isPopularMode ? "" : _lastQuery,
            _lastGameVersion,
            _lastLoader,
            offset: offset,
            limit: PageSize,
            sortByDownloads: _lastSortByDownloads,
            projectType: ProjectType);

        if (resp?.Hits != null)
        {
            foreach (var hit in resp.Hits)
            {
                hit.SourceTag = "MR";
                SearchResults.Add(hit);
            }

            TotalCount = resp.TotalHits;
            TotalPages = TotalCount > 0
                ? (int)Math.Ceiling(TotalCount / (double)PageSize)
                : 0;

            if (SearchResults.Count == 0 && CurrentPage > 1 && TotalPages > 0)
            {
                CurrentPage = TotalPages;
                IsPageLoading = false;
                await LoadPageAsync();
                return;
            }

            if (resp.Hits.Count > 0)
                _ = LoadIconsAsync(resp.Hits, isCf: false);
        }
        else
        {
            StatusMessage = "加载失败，请检查网络";
        }
    }

    private async Task LoadCurseForgePageAsync(int offset)
    {
        var classId = CurseForgeService.GetClassId(ProjectType);
        var resp = await CurseForgeService.SearchModsAsync(
            _isPopularMode ? "" : _lastQuery,
            _lastGameVersion,
            _lastLoader,
            offset: offset,
            limit: PageSize,
            sortByDownloads: _lastSortByDownloads,
            classId: classId);

        if (resp?.Data != null)
        {
            var convertedList = new List<ModrinthSearchHit>();
            foreach (var hit in resp.Data)
            {
                var converted = CurseForgeConverter.ToSearchHit(hit);
                SearchResults.Add(converted);
                convertedList.Add(converted);
            }

            TotalCount = resp.Pagination?.TotalCount ?? resp.Data.Count;
            TotalPages = TotalCount > 0
                ? (int)Math.Ceiling(TotalCount / (double)PageSize)
                : 0;

            if (SearchResults.Count == 0 && CurrentPage > 1 && TotalPages > 0)
            {
                CurrentPage = TotalPages;
                IsPageLoading = false;
                await LoadPageAsync();
                return;
            }

            if (convertedList.Count > 0)
                _ = LoadIconsAsync(convertedList, isCf: true);
        }
        else
        {
            if (TotalCount == 0)
                StatusMessage = "CurseForge 加载失败（未设置 API Key 或网络异常）";
        }
    }

    private async Task LoadMergedPageAsync(int offset)
    {
        var cfClassId = CurseForgeService.GetClassId(ProjectType);
        var halfSize = PageSize / 2;

        var mrTask = ModrinthService.SearchModsAsync(
            _isPopularMode ? "" : _lastQuery,
            _lastGameVersion,
            _lastLoader,
            offset: offset,
            limit: halfSize,
            sortByDownloads: _lastSortByDownloads,
            projectType: ProjectType);

        var cfTask = CurseForgeService.SearchModsAsync(
            _isPopularMode ? "" : _lastQuery,
            _lastGameVersion,
            _lastLoader,
            offset: offset,
            limit: halfSize,
            sortByDownloads: _lastSortByDownloads,
            classId: cfClassId);

        await Task.WhenAll(mrTask, cfTask);

        var allHits = new List<ModrinthSearchHit>();

        var cfResp = cfTask.Result;
        if (cfResp?.Data != null)
        {
            foreach (var hit in cfResp.Data)
            {
                var converted = CurseForgeConverter.ToSearchHit(hit);
                converted.SourceTag = "CF";
                allHits.Add(converted);
            }
        }

        var mrResp = mrTask.Result;
        if (mrResp?.Hits != null)
        {
            foreach (var hit in mrResp.Hits)
            {
                hit.SourceTag = "MR";
                allHits.Add(hit);
            }
        }

        var sorted = SelectedSort switch
        {
            "下载量" => allHits.OrderByDescending(x => x.Downloads).ToList(),
            "关注数" => allHits.OrderByDescending(x => x.Follows).ToList(),
            _ => allHits
        };

        foreach (var hit in sorted)
            SearchResults.Add(hit);

        int mrTotal = mrResp?.TotalHits ?? 0;
        int cfTotal = cfResp?.Pagination?.TotalCount ?? 0;
        int maxPerSource = Math.Max(mrTotal, cfTotal);

        TotalCount = mrTotal + cfTotal;
        TotalPages = maxPerSource > 0
            ? (int)Math.Ceiling(maxPerSource / (double)halfSize)
            : 0;
        if (TotalPages > 50) TotalPages = 50;

        if (SearchResults.Count == 0 && CurrentPage > 1 && TotalPages > 0)
        {
            CurrentPage = TotalPages;
            IsPageLoading = false;
            await LoadPageAsync();
            return;
        }

        if (allHits.Count > 0)
        {
            var cfHits = allHits.Where(x => x.IsFromCF).ToList();
            var mrHits = allHits.Where(x => x.IsFromMR && !x.IsFromCF).ToList();
            if (cfHits.Count > 0) _ = LoadIconsAsync(cfHits, isCf: true);
            if (mrHits.Count > 0) _ = LoadIconsAsync(mrHits, isCf: false);
        }
    }

    private static bool IsCfHit(ModrinthSearchHit hit) =>
        long.TryParse(hit.ProjectId, out _);

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanGoNext) return;
        CurrentPage++;
        await LoadPageAsync();
    }

    [RelayCommand]
    private async Task PrevPageAsync()
    {
        if (!CanGoPrev) return;
        CurrentPage--;
        await LoadPageAsync();
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            await ShowAllAsync();
            return;
        }

        IsSearching = true;
        StatusMessage = "正在搜索...";

        var query = SearchQuery.Trim();
        if (TranslationService.ContainsChinese(query))
        {
            var keywords = TranslationService.GetSearchKeywords(query);
            if (keywords.Count > 0)
            {
                query = keywords[0];
            }
            else
            {
                StatusMessage = "未在译名库中找到该中文名，请尝试英文关键词";
                IsSearching = false;
                return;
            }
        }

        _isPopularMode = false;
        _lastQuery = query;
        _lastGameVersion = SelectedGameVersion == "全部" ? null : SelectedGameVersion;
        _lastLoader = SelectedLoader == "全部" ? null : SelectedLoader.ToLowerInvariant();
        _lastSortByDownloads = SelectedSort == "下载量";

        CurrentPage = 1;
        TotalPages = 0;
        TotalCount = 0;

        await LoadPageAsync();

        StatusMessage = TotalCount > 0 ? $"找到 {TotalCount} 项" : "没有找到结果";
        IsSearching = false;
    }

    private async Task ShowAllAsync()
    {
        if (IsSearching) return;

        SearchQuery = "";
        SelectedLoader = "全部";
        SelectedGameVersion = "全部";

        IsSearching = true;
        StatusMessage = $"正在加载热门{DisplayName}...";

        _isPopularMode = true;
        _lastQuery = "";
        _lastGameVersion = null;
        _lastLoader = null;
        _lastSortByDownloads = true;

        CurrentPage = 1;
        TotalPages = 0;
        TotalCount = 0;

        try
        {
            await LoadPageAsync();
            StatusMessage = TotalCount > 0 ? $"共 {TotalCount} 项" : "";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败：{ex.Message}";
        }
        finally
        {
            IsSearching = false;
        }
    }

    public bool CanImportModpack => ProjectType == "modpack";

    public bool IsModpack => ProjectType == "modpack";
    public bool IsWorld => ProjectType == "world";
    public bool IsDatapack => ProjectType == "datapack";
    public bool IsResourcePack => ProjectType == "resourcepack";
    public bool ShowInstanceTarget => !IsModpack && !IsDatapack;

    [ObservableProperty] private bool _isImportingModpack;

    [RelayCommand]
    private async Task ImportModpackAsync()
    {
        if (IsImportingModpack) return;

        if (DialogService == null)
        {
            StatusMessage = "对话框服务未初始化";
            return;
        }

        var filePath = await DialogService.PickFileAsync(
            "选择整合包文件", new[] { "*.mrpack", "*.zip" });

        if (string.IsNullOrEmpty(filePath))
            return;

        await RunModpackImportAsync(filePath);
    }

    private async Task RunModpackImportAsync(string filePath, bool confirm = true)
    {
        if (DialogService == null)
        {
            StatusMessage = "对话框服务未初始化";
            return;
        }

        IsImportingModpack = true;
        StatusMessage = "正在解析整合包...";

        try
        {
            var pack = await Task.Run(() => ModpackImporter.Parse(filePath));

            var loaderText = ModpackImporter.GetLoaderLabel(pack);
            var summary =
                $"整合包：{pack.Name}\n" +
                $"来源：{(pack.Source == "curseforge" ? "CurseForge" : "Modrinth")}\n" +
                $"游戏版本：{pack.McVersion}\n" +
                $"加载器：{loaderText}\n" +
                $"文件数量：{pack.Files.Count}\n\n" +
                "导入将创建新实例并自动下载全部内容，是否继续？";

            if (confirm && !await DialogService.ShowConfirmAsync("导入整合包", summary))
            {
                StatusMessage = "已取消";
                return;
            }

            var defaultName = ModpackImporter.GetDefaultInstanceName(pack);
            var inputName = await DialogService.ShowTextInputAsync(
                "实例名称", "请输入新实例的名称", defaultName);

            if (string.IsNullOrWhiteSpace(inputName))
            {
                StatusMessage = "已取消";
                return;
            }

            var instanceName = ModpackImporter.EnsureUniqueInstanceName(
                ModpackImporter.SanitizeInstanceName(inputName));

            StatusMessage = $"正在导入「{pack.Name}」，请稍候...";

            var success = await DownloadViewModel.Instance.InstallModpackAsync(pack, instanceName);

            InvalidateInstanceCache();
            await LoadInstancesAsync();
            SelectedInstance = Instances.FirstOrDefault(i => i.Name == instanceName)
                               ?? SelectedInstance;

            if (success)
            {
                StatusMessage = $"整合包「{pack.Name}」已导入到实例 {instanceName}";
                NotificationRequested?.Invoke($"整合包「{pack.Name}」导入完成！");
            }
            else
            {
                StatusMessage = $"整合包「{pack.Name}」导入未完全成功，请查看下载管理";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"导入失败：{ex.Message}";
            NotificationRequested?.Invoke($"导入失败：{ex.Message}");
        }
        finally
        {
            IsImportingModpack = false;
        }
    }

    private bool _initialized;

    partial void OnSelectedDataSourceChanged(string value)
    {
        if (!_initialized) return;
        _ = RefreshCurrentQueryAsync();
    }

    partial void OnSelectedLoaderChanged(string value)
    {
        if (!_initialized) return;
        _lastLoader = value == "全部" ? null : value.ToLowerInvariant();
        _ = RefreshCurrentQueryAsync();
    }

    partial void OnSelectedGameVersionChanged(string value)
    {
        if (!_initialized) return;
        _lastGameVersion = value == "全部" ? null : value;
        _ = RefreshCurrentQueryAsync();
    }

    partial void OnSelectedSortChanged(string value)
    {
        if (!_initialized) return;
        _lastSortByDownloads = value == "下载量";
        _ = RefreshCurrentQueryAsync();
    }

    private async Task RefreshCurrentQueryAsync()
    {
        if (IsPageLoading) return;

        CurrentPage = 1;
        TotalPages = 0;
        TotalCount = 0;

        StatusMessage = "正在加载...";
        await LoadPageAsync();
        if (TotalCount > 0)
            StatusMessage = $"找到 {TotalCount} 项";
    }

    public async Task LoadPopularAsync()
    {
        if (IsFirstLoading) return;

        IsFirstLoading = true;
        IsSearching = true;
        StatusMessage = $"正在加载热门{DisplayName}...";

        _isPopularMode = true;
        _lastQuery = "";
        _lastGameVersion = null;
        _lastLoader = null;
        _lastSortByDownloads = true;

        CurrentPage = 1;
        TotalPages = 0;
        TotalCount = 0;

        try
        {
            await LoadPageAsync();
            StatusMessage = "";
        }
        catch (Exception ex)
        {
            StatusMessage = $"加载失败：{ex.Message}";
        }
        finally
        {
            IsSearching = false;
            IsFirstLoading = false;
            _initialized = true;
        }
    }

    private async Task LoadIconsAsync(IEnumerable<ModrinthSearchHit> hits, bool isCf)
    {
        using var sem = new System.Threading.SemaphoreSlim(2);
        var tasks = new List<Task>();

        foreach (var hit in hits.ToList())
        {
            var local = hit;
            if (local.IconBitmap != null) continue;

            tasks.Add(Task.Run(async () =>
            {
                await sem.WaitAsync();
                try
                {
                    var bmp = isCf
                        ? await CurseForgeService.LoadIconAsync(local.IconUrl)
                        : await ModrinthService.LoadIconAsync(local.IconUrl);
                    if (bmp != null)
                    {
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        {
                            if (SearchResults.Contains(local))
                                local.IconBitmap = bmp;
                        });
                    }
                }
                finally
                {
                    sem.Release();
                }
            }));
        }

        try { await Task.WhenAll(tasks); }
        catch { }
    }

    private async Task TranslateResultsAsync()
    {
        var toTranslate = SearchResults
            .Where(h => !h.HasTranslatedTitle)
            .Select(h => (Hit: h, Title: h.Title, Slug: h.Slug, IsCf: h.IsFromCF))
            .ToList();

        if (toTranslate.Count == 0) return;

        foreach (var item in toTranslate)
        {
            var translated = TranslationService.GetChineseName(item.Title, item.Slug, item.IsCf);
            if (translated != null)
            {
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    item.Hit.TranslatedTitle = translated;
                    ApplyHitLanguage(item.Hit);
                    OnPropertyChanged(nameof(item.Hit.HasTranslatedTitle));
                });
            }
        }
    }

    private void ApplyLanguage()
    {
        foreach (var hit in SearchResults)
            ApplyHitLanguage(hit);

        if (CurrentProject != null)
            ApplyProjectLanguage(CurrentProject);
    }

    private static void ApplyHitLanguage(ModrinthSearchHit hit)
    {
        // 始终优先显示中文译名，未命中译名库时回退英文原名
        hit.DisplayTitle = hit.HasTranslatedTitle ? hit.TranslatedTitle : null;
        hit.SecondaryTitle = null;
    }

    private static void ApplyProjectLanguage(ModrinthProject project)
    {
        project.DisplayTitle = project.HasTranslatedTitle ? project.TranslatedTitle : null;
        project.SecondaryTitle = null;
    }

    [RelayCommand]
    private async Task OpenDetailAsync(ModrinthSearchHit? hit)
    {
        if (hit == null) return;

        IsDetailView = true;
        IsLoadingDetail = true;
        IsDescriptionOpen = false;

        AutoSelectTargetInstance();

        try { if (CurrentProject != null) CurrentProject.IconBitmap = null; } catch { }

        CurrentProject = null;
        VersionGroups.Clear();
        _detailVersions = new();

        _preferredGameVersion = SelectedGameVersion == "全部" ? "" : SelectedGameVersion;
        _preferredLoader = SelectedLoader == "全部" ? "" : SelectedLoader.ToLowerInvariant();

        try
        {
            var isCf = IsMerged ? IsCfHit(hit) : IsCurseForge;

            if (isCf)
            {
                if (!long.TryParse(hit.ProjectId, out var cfId)) return;

                var detailTask = CurseForgeService.GetModDetailAsync(cfId);
                var filesTask = CurseForgeService.GetFilesAsync(cfId);
                var descriptionTask = CurseForgeService.GetModDescriptionAsync(cfId);
                await Task.WhenAll(detailTask, filesTask, descriptionTask);

                var detail = detailTask.Result;
                var files = filesTask.Result;
                var descriptionHtml = descriptionTask.Result;

                // CF 详情接口(/mods/{id})只返回 summary，长描述需单独请求
                // (/mods/{id}/description)，因此这里用单独请求的正文填充“项目介绍”。
                var project = detail != null
                    ? CurseForgeConverter.ToProject(detail)
                    : CurseForgeConverter.ToProject(hit);

                var fallback = hit.Description ?? "";
                if (string.IsNullOrWhiteSpace(project.Description))
                    project.Description = fallback;
                if (string.IsNullOrWhiteSpace(project.Body))
                    project.Body = !string.IsNullOrWhiteSpace(descriptionHtml)
                        ? descriptionHtml
                        : !string.IsNullOrWhiteSpace(project.Description)
                            ? project.Description
                            : fallback;

                CurrentProject = project;

                if (detail != null)
                {
                    _ = LoadProjectIconAsync(CurrentProject, isCf: true);
                }

                var all = files.Select(CurseForgeConverter.ToVersion).ToList();

                // CF 详情接口不返回加载器/游戏版本，用文件列表补全展示信息
                project.FillMetaFromVersions(all);

                BuildVersionGroups(all);
            }
            else
            {
                var projectTask = ModrinthService.GetProjectAsync(hit.ProjectId);
                var versionsTask = ModrinthService.GetVersionsAsync(hit.ProjectId);

                await Task.WhenAll(projectTask, versionsTask);

                var project = projectTask.Result;
                if (project != null)
                {
                    project.FillMetaFromVersions(versionsTask.Result);
                    CurrentProject = project;
                    _ = LoadProjectIconAsync(CurrentProject, isCf: false);
                }

                var all = versionsTask.Result;
                BuildVersionGroups(all);
            }

            if (CurrentProject == null)
                StatusMessage = "加载项目详情失败";
            else
            {
                _ = TranslateProjectAsync(CurrentProject, isCf);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"打开详情失败：{ex.Message}";
        }
        finally
        {
            IsLoadingDetail = false;
        }
    }

    private List<ModrinthVersion> SortByPreference(List<ModrinthVersion> versions) =>
        versions
            .OrderByDescending(v => MatchScore(v))
            .ThenByDescending(v => ParseDate(v.DatePublished))
            .ToList();

    private void BuildVersionGroups(IReadOnlyList<ModrinthVersion> all)
    {
        _detailVersions = all.ToList();
        ApplyVersionGroups();
    }

    private void ApplyVersionGroups()
    {
        VersionGroups.Clear();

        if (_detailVersions.Count == 0) return;

        var buckets = new Dictionary<string, VersionBucket>(StringComparer.OrdinalIgnoreCase);

        foreach (var version in _detailVersions)
        {
            var games = version.GameVersions
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (games.Count == 0) games.Add("未标注版本");

            var loaders = version.Loaders
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (loaders.Count == 0) loaders.Add("通用");

            foreach (var game in games)
            {
                foreach (var loader in loaders)
                {
                    var key = $"{game}\u0001{loader.ToLowerInvariant()}";
                    if (!buckets.TryGetValue(key, out var bucket))
                    {
                        bucket = new VersionBucket(game, FormatLoaderName(loader));
                        buckets[key] = bucket;
                    }
                    if (!bucket.Versions.Contains(version))
                        bucket.Versions.Add(version);
                }
            }
        }

        var ordered = buckets.Values
            .OrderByDescending(b => b.GameVersion, Comparer<string>.Create(CompareGameVersion))
            .ThenBy(b => LoaderRank(b.Loader))
            .ThenBy(b => b.Loader, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var (prefGame, prefLoader) = GetPreferredTarget();

        VersionBucket? preferred = null;

        if (!string.IsNullOrEmpty(prefGame))
        {
            if (!string.IsNullOrEmpty(prefLoader))
            {
                preferred = ordered.FirstOrDefault(b =>
                    b.GameVersion.Equals(prefGame, StringComparison.OrdinalIgnoreCase) &&
                    b.Loader.Equals(prefLoader, StringComparison.OrdinalIgnoreCase));

                preferred ??= ordered.FirstOrDefault(b =>
                    b.GameVersion.Equals(prefGame, StringComparison.OrdinalIgnoreCase) &&
                    b.Loader.Equals("通用", StringComparison.OrdinalIgnoreCase));
            }

            preferred ??= ordered.FirstOrDefault(b =>
                b.GameVersion.Equals(prefGame, StringComparison.OrdinalIgnoreCase));
        }

        if (preferred != null)
        {
            ordered.Remove(preferred);
            ordered.Insert(0, preferred);
        }

        foreach (var bucket in ordered)
        {
            var group = new VersionGroup(bucket.GameVersion, bucket.Loader);
            foreach (var version in SortByPreference(bucket.Versions))
                group.Versions.Add(version);

            VersionGroups.Add(group);
        }

        if (VersionGroups.Count > 0)
            VersionGroups[0].IsExpanded = true;
    }

    private (string Game, string Loader) GetPreferredTarget()
    {
        var instance = SelectedInstance;

        if (instance != null)
        {
            var game = ParseInstanceGameVersion(instance);
            if (!string.IsNullOrEmpty(game))
            {
                var loader = instance.LoaderType is "vanilla" or ""
                    ? ""
                    : LoaderDisplayName(instance.LoaderType);

                return (game, loader);
            }
        }

        return (_preferredGameVersion, _preferredLoader);
    }

    private static string ParseInstanceGameVersion(MinecraftInstance instance)
    {
        var text = string.IsNullOrWhiteSpace(instance.Id) ? instance.Name : instance.Id;
        if (string.IsNullOrWhiteSpace(text)) return "";

        var match = Regex.Match(text, @"(?<![\d.])1\.\d+(?:\.\d+)?");
        if (match.Success) return match.Value;

        match = Regex.Match(text, @"(?<![\d.])\d+\.\d+(?:\.\d+)?");
        return match.Success ? match.Value : "";
    }

    private sealed class VersionBucket
    {
        public VersionBucket(string gameVersion, string loader)
        {
            GameVersion = gameVersion;
            Loader = loader;
        }

        public string GameVersion { get; }
        public string Loader { get; }
        public List<ModrinthVersion> Versions { get; } = new();
    }

    private static int LoaderRank(string loader) => loader.ToLowerInvariant() switch
    {
        "fabric" => 0,
        "forge" => 1,
        "neoforge" => 2,
        "quilt" => 3,
        "liteloader" => 4,
        "optifine" => 5,
        "iris" => 6,
        "rift" => 7,
        "通用" => 99,
        _ => 50
    };

    private static string FormatLoaderName(string loader)
    {
        if (string.IsNullOrWhiteSpace(loader)) return "通用";

        return loader.ToLowerInvariant() switch
        {
            "fabric" => "Fabric",
            "forge" => "Forge",
            "neoforge" => "NeoForge",
            "quilt" => "Quilt",
            "liteloader" => "LiteLoader",
            "rift" => "Rift",
            "iris" => "Iris",
            "optifine" => "OptiFine",
            "datapack" => "数据包",
            "bukkit" => "Bukkit",
            "spigot" => "Spigot",
            "paper" => "Paper",
            "purpur" => "Purpur",
            "folia" => "Folia",
            _ => char.ToUpperInvariant(loader[0]) + loader.Substring(1)
        };
    }

    private static int CompareGameVersion(string a, string b)
    {
        var partsA = GameVersionParts(a);
        var partsB = GameVersionParts(b);
        int len = Math.Max(partsA.Count, partsB.Count);
        for (int i = 0; i < len; i++)
        {
            int x = i < partsA.Count ? partsA[i] : 0;
            int y = i < partsB.Count ? partsB[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static List<int> GameVersionParts(string version)
    {
        var parts = new List<int>();
        foreach (var segment in version.Split('.'))
        {
            int value = 0;
            bool hasDigit = false;
            foreach (var ch in segment)
            {
                if (ch < '0' || ch > '9') break;
                value = value * 10 + (ch - '0');
                hasDigit = true;
            }
            parts.Add(hasDigit ? value : 0);
        }
        return parts;
    }

    private int MatchScore(ModrinthVersion v)
    {
        int score = 0;
        if (!string.IsNullOrEmpty(_preferredGameVersion) &&
            v.GameVersions.Any(g => g.Equals(_preferredGameVersion, StringComparison.OrdinalIgnoreCase)))
            score += 2;
        if (!string.IsNullOrEmpty(_preferredLoader) &&
            v.Loaders.Any(l => l.Equals(_preferredLoader, StringComparison.OrdinalIgnoreCase)))
            score += 1;
        return score;
    }

    private static DateTime ParseDate(string s) =>
        DateTime.TryParse(s, out var dt) ? dt : DateTime.MinValue;

    private async Task TranslateProjectAsync(ModrinthProject project, bool isCf)
    {
        if (project.HasTranslatedTitle) return;

        if (!project.HasTranslatedTitle)
        {
            var translated = TranslationService.GetChineseName(project.Title, project.Slug, isCf);
            if (translated != null)
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    project.TranslatedTitle = translated;
                    ApplyProjectLanguage(project);
                });
        }
    }

    private async Task LoadProjectIconAsync(ModrinthProject project, bool isCf)
    {
        var bmp = isCf
            ? await CurseForgeService.LoadIconAsync(project.IconUrl)
            : await ModrinthService.LoadIconAsync(project.IconUrl);
        if (bmp != null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(CurrentProject, project))
                    project.IconBitmap = bmp;
            });
        }
    }

    [RelayCommand]
    private void OpenDescription() => IsDescriptionOpen = true;

    [RelayCommand]
    private void CloseDescription() => IsDescriptionOpen = false;

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailView = false;
        IsDescriptionOpen = false;
        try { if (CurrentProject != null) CurrentProject.IconBitmap = null; } catch { }
        CurrentProject = null;
        VersionGroups.Clear();
        _detailVersions = new();
        StatusMessage = "";
        ResultsUpdated?.Invoke();
    }

    [RelayCommand]
    private void OpenProjectPage()
    {
        var url = CurrentProject?.PageUrl;
        if (string.IsNullOrWhiteSpace(url)) return;
        OpenUrl(url);
    }

    [RelayCommand]
    private void OpenWikiPage()
    {
        var url = CurrentProject?.WikiSearchUrl;
        if (string.IsNullOrWhiteSpace(url)) return;
        OpenUrl(url);
    }

    private void OpenUrl(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
            else if (OperatingSystem.IsMacOS())
                System.Diagnostics.Process.Start("open", url);
            else
                System.Diagnostics.Process.Start("xdg-open", url);
        }
        catch (Exception ex)
        {
            StatusMessage = $"打开链接失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private async Task InstallVersionAsync(ModrinthVersion? version)
    {
        if (version == null) return;

        var file = version.PrimaryFile;
        if (file == null)
        {
            StatusMessage = "该版本没有可下载的文件";
            return;
        }

        var name = CurrentProject?.Title ?? "未知项目";
        var isCf = IsCurseForge || (IsMerged && CurrentProject != null && IsCfHit(new ModrinthSearchHit { ProjectId = CurrentProject.Id }));

        if (isCf && long.TryParse(version.Id, out var cfFileId) &&
            long.TryParse(CurrentProject?.Id, out var cfId))
        {
            await ShowSaveAndDownloadAsync(file, name, cfId: cfId, cfFileId: cfFileId);
        }
        else
        {
            await ShowSaveAndDownloadAsync(file, name);
        }
    }

    [RelayCommand]
    private async Task InstallModAsync(ModrinthSearchHit? hit)
    {
        if (hit == null) return;

        StatusMessage = $"正在获取「{hit.Title}」的版本...";

        try
        {
            var isCf = IsMerged ? IsCfHit(hit) : IsCurseForge;

            if (isCf)
            {
                if (!long.TryParse(hit.ProjectId, out var cfId)) return;

                var files = await CurseForgeService.GetFilesAsync(cfId);
                if (files.Count == 0)
                {
                    StatusMessage = $"「{hit.Title}」没有可用文件";
                    return;
                }

                var preferredGame = SelectedGameVersion == "全部" ? "" : SelectedGameVersion;
                var sorted = files
                    .OrderByDescending(f =>
                    {
                        int score = 0;
                        if (!string.IsNullOrEmpty(preferredGame) &&
                            f.GameVersions.Any(g => g.Equals(preferredGame, StringComparison.OrdinalIgnoreCase)))
                            score += 2;
                        return score;
                    })
                    .ThenByDescending(f => ParseDate(f.FileDate))
                    .ToList();

                var best = sorted[0];
                await ShowSaveAndDownloadAsync(
                    new ModrinthFile { Url = best.DownloadUrl ?? "", Filename = best.FileName, Size = best.FileLength, Primary = true },
                    hit.Title,
                    cfId: cfId,
                    cfFileId: best.Id);
            }
            else
            {
                var versions = await ModrinthService.GetVersionsAsync(
                    hit.ProjectId, gameVersion: null, loader: null);

                if (versions.Count == 0)
                {
                    StatusMessage = $"「{hit.Title}」没有可用版本";
                    return;
                }

                var preferredGame = SelectedGameVersion == "全部" ? "" : SelectedGameVersion;
                var preferredLoader = SelectedLoader == "全部" ? "" : SelectedLoader.ToLowerInvariant();

                var sorted = versions
                    .OrderByDescending(v =>
                    {
                        int score = 0;
                        if (!string.IsNullOrEmpty(preferredGame) &&
                            v.GameVersions.Any(g => g.Equals(preferredGame, StringComparison.OrdinalIgnoreCase)))
                            score += 2;
                        if (!string.IsNullOrEmpty(preferredLoader) &&
                            v.Loaders.Any(l => l.Equals(preferredLoader, StringComparison.OrdinalIgnoreCase)))
                            score += 1;
                        return score;
                    })
                    .ThenByDescending(v => ParseDate(v.DatePublished))
                    .ToList();

                var file = sorted[0].PrimaryFile;
                if (file == null)
                {
                    StatusMessage = "该版本没有可下载的文件";
                    return;
                }

                await ShowSaveAndDownloadAsync(file, hit.Title);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"安装失败：{ex.Message}";
        }
    }

    private async Task ShowSaveAndDownloadAsync(ModrinthFile file, string itemName,
        long cfId = 0, long cfFileId = 0)
    {
        AutoSelectTargetInstance();

        if (IsModpack)
        {
            await ShowSaveAndInstallModpackAsync(file, itemName, cfId, cfFileId);
            return;
        }

        if (IsWorld)
        {
            await DownloadWorldAsync(file, itemName, cfId, cfFileId);
            return;
        }

        if (DialogService == null)
        {
            StatusMessage = "对话框服务未初始化";
            return;
        }

        string? startDir = null;
        if (IsDatapack)
        {
            startDir = VersionScanner.MinecraftFolder;
        }
        else if (SelectedInstance != null)
        {
            var dir = Path.Combine(
                VersionScanner.MinecraftFolder,
                "versions",
                SelectedInstance.Name,
                DefaultSubFolder);

            try { Directory.CreateDirectory(dir); startDir = dir; } catch { }
        }

        var targetPath = await DialogService.ShowSaveFileAsync(
            title: $"保存{DisplayName} - {itemName}",
            suggestedFileName: file.Filename,
            defaultExtension: IsResourcePack ? "zip" : "jar",
            startDirectory: startDir);

        if (string.IsNullOrEmpty(targetPath))
        {
            StatusMessage = "已取消";
            return;
        }

        var targetDir = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(targetDir))
        {
            StatusMessage = "目标路径无效";
            return;
        }

        try { Directory.CreateDirectory(targetDir); }
        catch (Exception ex)
        {
            StatusMessage = $"创建目录失败：{ex.Message}";
            return;
        }

        var globalVm = DownloadViewModel.Instance;

        var globalJob = new DownloadJob
        {
            VersionId = itemName,
            VersionType = DisplayName,
            VersionName = itemName,
            State = DownloadJobState.Running,
            Cts = new System.Threading.CancellationTokenSource(),
            Stage = "准备下载...",
            StageDescription = "准备下载...",
            LastSpeedTime = DateTime.UtcNow,
            LastByteChangeTime = DateTime.UtcNow
        };

        globalVm.AddExternalJob(globalJob);

        var localJob = new ModDownloadJob
        {
            ModName = itemName,
            FileName = Path.GetFileName(targetPath),
            TargetPath = targetPath,
            State = "下载中..."
        };
        DownloadJobs.Insert(0, localJob);

        StatusMessage = $"正在下载 {Path.GetFileName(targetPath)}...";

        try
        {
            await Task.Run(async () =>
            {
                if (cfId > 0 && cfFileId > 0)
                {
                    await CurseForgeService.DownloadFileToPathAsync(
                        cfId, cfFileId, targetPath,
                        (read, total) => ReportProgress(read, total, targetPath, localJob, globalJob, globalVm));
                }
                else
                {
                    await ModrinthService.DownloadFileToPathAsync(
                        file, targetPath,
                        (read, total) => ReportProgress(read, total, targetPath, localJob, globalJob, globalVm));
                }
            });

            globalJob.TotalPercent = 100;
            globalJob.StagePercent = 100;
            globalJob.BytesPercent = 100;
            globalJob.State = DownloadJobState.Completed;
            globalJob.Stage = "已完成";
            globalJob.StageDescription = "已完成";
            globalVm.NotifyExternalJobUpdated();

            localJob.State = "已完成";
            localJob.Percent = 100;

            StatusMessage = $"「{Path.GetFileName(targetPath)}」下载完成";
            NotificationRequested?.Invoke($"{DisplayName}「{itemName}」下载完成");

            _ = Task.Delay(2000).ContinueWith(_ => globalVm.RemoveExternalJob(globalJob));
        }
        catch (Exception ex)
        {
            globalJob.State = DownloadJobState.Failed;
            globalJob.Stage = "失败";
            globalJob.StageDescription = ex.Message;
            globalJob.BytesPercent = 0;
            globalVm.NotifyExternalJobUpdated();

            localJob.State = $"失败：{ex.Message}";
            StatusMessage = $"下载失败：{ex.Message}";
            NotificationRequested?.Invoke($"下载失败：{ex.Message}");

            _ = Task.Delay(3000).ContinueWith(_ => globalVm.RemoveExternalJob(globalJob));
        }
    }

    private async Task ShowSaveAndInstallModpackAsync(
        ModrinthFile file, string itemName, long cfId, long cfFileId)
    {
        if (DialogService == null)
        {
            StatusMessage = "对话框服务未初始化";
            return;
        }

        var isCf = cfId > 0 && cfFileId > 0;
        var extension = isCf ? "zip" : "mrpack";

        var suggested = Path.GetFileName(file.Filename ?? "");
        if (string.IsNullOrWhiteSpace(suggested))
            suggested = ModpackImporter.SanitizeFileName(itemName, "modpack");

        if (!suggested.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase))
            suggested = Path.GetFileNameWithoutExtension(suggested) + "." + extension;

        var startDir = Path.Combine(VersionScanner.MinecraftFolder, "modpacks");
        try { Directory.CreateDirectory(startDir); } catch { }

        var targetPath = await DialogService.ShowSaveFileAsync(
            title: $"保存整合包 - {itemName}",
            suggestedFileName: suggested,
            defaultExtension: extension,
            startDirectory: startDir);

        if (string.IsNullOrEmpty(targetPath))
        {
            StatusMessage = "已取消";
            return;
        }

        var targetDir = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(targetDir))
        {
            StatusMessage = "目标路径无效";
            return;
        }

        try { Directory.CreateDirectory(targetDir); }
        catch (Exception ex)
        {
            StatusMessage = $"创建目录失败：{ex.Message}";
            return;
        }

        var globalVm = DownloadViewModel.Instance;

        var globalJob = new DownloadJob
        {
            VersionId = itemName,
            VersionType = "Modpack",
            VersionName = itemName,
            State = DownloadJobState.Running,
            Cts = new System.Threading.CancellationTokenSource(),
            Stage = "准备下载整合包...",
            StageDescription = "准备下载整合包...",
            LastSpeedTime = DateTime.UtcNow,
            LastByteChangeTime = DateTime.UtcNow
        };

        globalVm.AddExternalJob(globalJob);

        var localJob = new ModDownloadJob
        {
            ModName = itemName,
            FileName = Path.GetFileName(targetPath),
            TargetPath = targetPath,
            State = "下载中..."
        };
        DownloadJobs.Insert(0, localJob);

        StatusMessage = $"正在下载整合包 {Path.GetFileName(targetPath)}...";

        try
        {
            await Task.Run(async () =>
            {
                if (isCf)
                {
                    await CurseForgeService.DownloadFileToPathAsync(
                        cfId, cfFileId, targetPath,
                        (read, total) => ReportProgress(read, total, targetPath, localJob, globalJob, globalVm));
                }
                else
                {
                    await ModrinthService.DownloadFileToPathAsync(
                        file, targetPath,
                        (read, total) => ReportProgress(read, total, targetPath, localJob, globalJob, globalVm));
                }
            });

            globalJob.TotalPercent = 100;
            globalJob.StagePercent = 100;
            globalJob.BytesPercent = 100;
            globalJob.State = DownloadJobState.Completed;
            globalJob.Stage = "已完成";
            globalJob.StageDescription = "整合包下载完成";
            globalVm.NotifyExternalJobUpdated();

            localJob.State = "已完成";
            localJob.Percent = 100;

            globalVm.RemoveExternalJob(globalJob);

            StatusMessage = $"整合包「{itemName}」下载完成，开始安装...";
            await RunModpackImportAsync(targetPath, confirm: false);
        }
        catch (Exception ex)
        {
            globalJob.State = DownloadJobState.Failed;
            globalJob.Stage = "失败";
            globalJob.StageDescription = ex.Message;
            globalJob.BytesPercent = 0;
            globalVm.NotifyExternalJobUpdated();

            localJob.State = $"失败：{ex.Message}";
            StatusMessage = $"整合包下载失败：{ex.Message}";
            NotificationRequested?.Invoke($"整合包下载失败：{ex.Message}");

            _ = Task.Delay(3000).ContinueWith(_ => globalVm.RemoveExternalJob(globalJob));
        }
    }

    private async Task DownloadWorldAsync(ModrinthFile file, string itemName,
        long cfId, long cfFileId)
    {
        AutoSelectTargetInstance();

        if (DialogService == null)
        {
            StatusMessage = "对话框服务未初始化";
            return;
        }

        string? startDir = null;
        if (SelectedInstance != null)
        {
            startDir = Path.Combine(
                VersionScanner.MinecraftFolder,
                "versions",
                SelectedInstance.Name,
                "saves");

            try { Directory.CreateDirectory(startDir); } catch { }
        }
        else
        {
            startDir = VersionScanner.MinecraftFolder;
        }

        var suggested = Path.GetFileName(file.Filename ?? "");
        if (string.IsNullOrWhiteSpace(suggested))
            suggested = ModpackImporter.SanitizeFileName(itemName, "world");

        if (!suggested.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            suggested = Path.GetFileNameWithoutExtension(suggested) + ".zip";

        var targetPath = await DialogService.ShowSaveFileAsync(
            title: $"保存地图 - {itemName}",
            suggestedFileName: suggested,
            defaultExtension: "zip",
            startDirectory: startDir);

        if (string.IsNullOrEmpty(targetPath))
        {
            StatusMessage = "已取消";
            return;
        }

        var targetDir = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(targetDir))
        {
            StatusMessage = "目标路径无效";
            return;
        }

        try { Directory.CreateDirectory(targetDir); }
        catch (Exception ex)
        {
            StatusMessage = $"创建目录失败：{ex.Message}";
            return;
        }

        var zipPath = targetPath;
        var globalVm = DownloadViewModel.Instance;

        var globalJob = new DownloadJob
        {
            VersionId = itemName,
            VersionType = "World",
            VersionName = itemName,
            State = DownloadJobState.Running,
            Cts = new CancellationTokenSource(),
            Stage = "准备下载...",
            StageDescription = "准备下载地图...",
            LastSpeedTime = DateTime.UtcNow,
            LastByteChangeTime = DateTime.UtcNow
        };
        globalVm.AddExternalJob(globalJob);

        var localJob = new ModDownloadJob
        {
            ModName = itemName,
            FileName = $"{itemName}.zip",
            TargetPath = zipPath,
            State = "下载中..."
        };
        DownloadJobs.Insert(0, localJob);

        StatusMessage = $"正在下载地图「{itemName}」...";

        try
        {
            await Task.Run(async () =>
            {
                if (cfId > 0 && cfFileId > 0)
                {
                    await CurseForgeService.DownloadFileToPathAsync(
                        cfId, cfFileId, zipPath,
                        (read, total) => ReportProgress(read, total, zipPath, localJob, globalJob, globalVm));
                }
                else
                {
                    await ModrinthService.DownloadFileToPathAsync(
                        file, zipPath,
                        (read, total) => ReportProgress(read, total, zipPath, localJob, globalJob, globalVm));
                }
            });

            globalJob.TotalPercent = 100;
            globalJob.StagePercent = 100;
            globalJob.BytesPercent = 100;
            globalJob.State = DownloadJobState.Completed;
            globalJob.Stage = "解压中...";
            globalJob.StageDescription = "正在解压地图...";
            globalVm.NotifyExternalJobUpdated();

            localJob.State = "解压中...";
            localJob.Percent = 100;
            StatusMessage = $"正在解压「{itemName}」...";

            await Task.Run(() =>
            {
                string? rootFolder = null;
                var allInOne = true;

                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    foreach (var entry in archive.Entries)
                    {
                        var parts = entry.FullName.Split('/', '\\');
                        if (parts.Length > 0 && !string.IsNullOrEmpty(parts[0]))
                        {
                            if (rootFolder == null)
                                rootFolder = parts[0];
                            else if (!parts[0].Equals(rootFolder, StringComparison.OrdinalIgnoreCase))
                                allInOne = false;
                        }
                    }
                }

                var extractTarget = allInOne && rootFolder != null
                    ? targetDir
                    : Path.Combine(targetDir, ModpackImporter.SanitizeFileName(itemName, "world"));

                ZipFile.ExtractToDirectory(zipPath, extractTarget, true);

                try { File.Delete(zipPath); } catch { }
            });

            globalJob.Stage = "已完成";
            globalJob.StageDescription = "地图安装完成";
            globalVm.NotifyExternalJobUpdated();
            localJob.State = "已完成";
            StatusMessage = $"地图「{itemName}」安装完成";
            NotificationRequested?.Invoke($"地图「{itemName}」安装完成");
            _ = Task.Delay(2000).ContinueWith(_ => globalVm.RemoveExternalJob(globalJob));
        }
        catch (Exception ex)
        {
            globalJob.State = DownloadJobState.Failed;
            globalJob.Stage = "失败";
            globalJob.StageDescription = ex.Message;
            globalJob.BytesPercent = 0;
            globalVm.NotifyExternalJobUpdated();

            localJob.State = $"失败：{ex.Message}";
            StatusMessage = $"地图下载失败：{ex.Message}";
            NotificationRequested?.Invoke($"地图下载失败：{ex.Message}");

            try { File.Delete(zipPath); } catch { }
            _ = Task.Delay(3000).ContinueWith(_ => globalVm.RemoveExternalJob(globalJob));
        }
    }

    private long _prevBytes;
    private DateTime _lastTime = DateTime.UtcNow;

    private void ReportProgress(long read, long total, string targetPath,
        ModDownloadJob localJob, DownloadJob globalJob, DownloadViewModel globalVm)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            double pct = total > 0 ? (double)read / total * 100 : 0;

            localJob.DownloadedBytes = read;
            localJob.TotalBytes = total;
            localJob.Percent = pct;

            globalJob.TotalPercent = pct;
            globalJob.StagePercent = pct;
            globalJob.BytesPercent = pct;
            globalJob.CurrentFile = Path.GetFileName(targetPath);
            globalJob.Stage = "下载中...";
            globalJob.StageDescription = total > 0
                ? $"{read / 1024.0 / 1024:F1} / {total / 1024.0 / 1024:F1} MB"
                : $"{read / 1024.0 / 1024:F1} MB";
            globalJob.DownloadedSize = $"{read / 1024.0 / 1024:F1} MB";
            globalJob.TotalSize = total > 0
                ? $"{total / 1024.0 / 1024:F1} MB"
                : "";

            var now = DateTime.UtcNow;
            var dt = (now - _lastTime).TotalSeconds;
            if (dt >= 0.5)
            {
                long delta = read - _prevBytes;
                if (delta > 0)
                {
                    double speed = delta / dt;
                    globalJob.SpeedText = speed < 1024
                        ? $"{speed:F0} B/s"
                        : speed < 1024 * 1024
                            ? $"{speed / 1024:F1} KB/s"
                            : $"{speed / 1024 / 1024:F2} MB/s";
                }
                _prevBytes = read;
                _lastTime = now;
            }

            globalVm.NotifyExternalJobUpdated();
            StatusMessage = $"正在下载 {Path.GetFileName(targetPath)}... {pct:F0}%";
        });
    }
}