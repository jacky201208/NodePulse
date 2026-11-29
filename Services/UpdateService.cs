using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NodePulse.Models;

namespace NodePulse.Services
{
    public class UpdateInfo
    {
        public string Version { get; set; } = "";
        public string DownloadUrl { get; set; } = "";  // 单文件可执行程序直链
        public string ReleaseNotes { get; set; } = "";
        public string Source { get; set; } = "";  // "github" 或 "gitee"
        public long FileSize { get; set; }  // 文件大小，单位字节，0表示未知
    }

    public enum UpdateStage
    {
        Idle,
        Checking,
        NoUpdate,
        UpdateAvailable,
        Downloading,
        Verifying,
        Applying,
        Failed
    }

    public static class UpdateService
    {
        private const string GiteeApiUrl = "https://gitee.com/api/v5/repos/Jacky2012/NodePulse/releases/latest";
        private const string GitHubApiUrl = "https://api.github.com/repos/jacky201208/NodePulse/releases/latest";

        // 单文件 .exe 直链下载 URL
        private const string GiteeDirectDownloadBase = "https://gitee.com/Jacky2012/NodePulse/releases/download";
        private const string GitHubDirectDownloadBase = "https://github.com/jacky201208/NodePulse/releases/download";

        private static readonly HttpClient _httpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        private static readonly HttpClient _downloadClient = new()
        {
            Timeout = TimeSpan.FromMinutes(30)
        };

        static UpdateService()
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("NodePulse-Updater/1.0");
            _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            _downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd("NodePulse-Downloader/1.0");
        }

        public static string CurrentVersion
        {
            get
            {
                var info = Assembly.GetExecutingAssembly()
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

                if (!string.IsNullOrWhiteSpace(info))
                {
                    var plus = info.IndexOf('+');
                    return plus >= 0 ? info[..plus] : info;
                }

                return Assembly.GetExecutingAssembly()
                    .GetName()?.Version?.ToString(3) ?? "1.0.0";
            }
        }

        public static UpdateStage Stage { get; private set; } = UpdateStage.Idle;
        public static string StatusMessage { get; private set; } = "";
        public static double DownloadProgress { get; private set; }  // 0~100
        public static UpdateInfo? LatestInfo { get; private set; }

        public static event Action<UpdateStage, string>? StageChanged;
        public static event Action<double>? DownloadProgressChanged;

        // ==================== 版本检查 ====================

        public static string GetUpdateSource()
        {
            // 优先从 Gitee 检查（国内镜像），失败回退 GitHub
            return GlobalSettings.Load().UseMirror ? GiteeApiUrl : GitHubApiUrl;
        }

        public static async Task<UpdateInfo?> CheckForUpdatesAsync()
        {
            SetStage(UpdateStage.Checking, "正在检查更新...");

            try
            {
                // 先尝试 Gitee（国内更快）
                var info = await FetchReleaseInfoAsync(GiteeApiUrl, "gitee");
                if (info == null)
                {
                    info = await FetchReleaseInfoAsync(GitHubApiUrl, "github");
                }

                if (info == null)
                {
                    SetStage(UpdateStage.NoUpdate, $"当前已是最新版本 v{CurrentVersion}");
                    return null;
                }

                if (string.IsNullOrEmpty(info.DownloadUrl) || !info.DownloadUrl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    info.DownloadUrl = GetDefaultDownloadUrl(info.Version, info.Source);
                }

                LatestInfo = info;
                SetStage(UpdateStage.UpdateAvailable, $"发现新版本 v{info.Version}");
                return info;
            }
            catch (Exception ex)
            {
                SetStage(UpdateStage.Failed, $"检查更新失败: {ex.Message}");
                throw;
            }
        }

        private static string GetDefaultDownloadUrl(string version, string source)
        {
            var tag = version.Contains("v") ? version : $"v{version}";
            // 单文件发布物名称: NodePulse-win-x64.exe
            var assetName = $"NodePulse-win-x64.exe";
            return source switch
            {
                "gitee" => $"{GiteeDirectDownloadBase}/{tag}/{assetName}",
                _ => $"{GitHubDirectDownloadBase}/{tag}/{assetName}"
            };
        }

        // ==================== 下载并应用更新 ====================

        public static async Task DownloadAndApplyUpdateAsync(UpdateInfo info, CancellationToken ct = default)
        {
            if (Stage == UpdateStage.Downloading || Stage == UpdateStage.Applying)
                return;

            SetStage(UpdateStage.Downloading, $"正在下载 v{info.Version}...");
            DownloadProgress = 0;
            DownloadProgressChanged?.Invoke(0);

            var currentExePath = Environment.ProcessPath ?? "";
            var tempNewExePath = currentExePath + ".new";

            try
            {
                // 下载新版本
                await DownloadFileAsync(info.DownloadUrl, tempNewExePath, ct);

                SetStage(UpdateStage.Verifying, "正在校验文件...");

                // 简单校验：文件存在且大小合理
                var fileInfo = new FileInfo(tempNewExePath);
                if (!fileInfo.Exists || fileInfo.Length == 0)
                {
                    SetStage(UpdateStage.Failed, "下载的文件无效");
                    CleanupTemp(tempNewExePath);
                    return;
                }

                if (info.FileSize > 0 && Math.Abs(fileInfo.Length - info.FileSize) > 1024)
                {
                    // 文件大小偏差超过 1KB 视为异常
                    Debug.WriteLine($"[Update] 文件大小不匹配 {fileInfo.Length} vs {info.FileSize}");
                }

                SetStage(UpdateStage.Applying, "即将重启应用更新...");

                // 创建重启脚本
                CreateAndRunRestartScript(currentExePath, tempNewExePath);

                // 退出当前进程
                Environment.Exit(0);
            }
            catch (OperationCanceledException)
            {
                SetStage(UpdateStage.Idle, "已取消");
                CleanupTemp(tempNewExePath);
            }
            catch (Exception ex)
            {
                SetStage(UpdateStage.Failed, $"更新失败: {ex.Message}");
                CleanupTemp(tempNewExePath);
            }
        }

        // ==================== 重启脚本 ====================

        private static void CreateAndRunRestartScript(string oldExePath, string newExePath)
        {
            var oldExeDir = Path.GetDirectoryName(oldExePath) ?? "";
            var oldExeName = Path.GetFileName(oldExePath);
            var scriptPath = Path.Combine(oldExeDir, ".NodePulse_update.bat");

            // 批处理脚本：
            // 1. 等待旧进程退出
            // 2. 删除旧 exe
            // 3. 用新 exe 替换
            // 4. 启动新 exe
            // 5. 删除自身

            var currentPid = Environment.ProcessId;
            var batchContent = $@"@echo off
chcp 65001 >nul
title NodePulse 更新

echo 正在等待 NodePulse 关闭...
:wait_loop
tasklist /fi ""PID eq {currentPid}"" 2>nul | find ""{currentPid}"" >nul
if %errorlevel% equ 0 (
    timeout /t 2 /nobreak >nul
    goto wait_loop
)

echo 正在更新 NodePulse...
timeout /t 1 /nobreak >nul

del /f /q ""{oldExePath}"" 2>nul
if exist ""{oldExePath}"" (
    echo 正在清理旧版本...
    timeout /t 3 /nobreak >nul
    del /f /q ""{oldExePath}"" 2>nul
)

rename ""{newExePath}"" ""{oldExeName}""

echo 启动新版本 NodePulse...
start """" ""{oldExePath}""

(goto) 2>nul & del /f /q ""{scriptPath}""
";

            File.WriteAllText(scriptPath, batchContent, System.Text.Encoding.UTF8);

            // 以隐藏窗口方式启动脚本
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{scriptPath}\"",
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                UseShellExecute = true
            };

            Process.Start(psi);
        }

        // ==================== HTTP 下载 ====================

        private static async Task DownloadFileAsync(string url, string destPath, CancellationToken ct)
        {
            using var response = await _downloadClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1;

            using var contentStream = await response.Content.ReadAsStreamAsync(ct);
            using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write,
                FileShare.None, 8192, true);

            var buffer = new byte[8192];
            long totalRead = 0;
            int bytesRead;

            while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                totalRead += bytesRead;

                if (totalBytes > 0)
                {
                    var progress = (double)totalRead / totalBytes * 100;
                    DownloadProgress = progress;
                    DownloadProgressChanged?.Invoke(progress);

                    var mb = totalRead / 1048576.0;
                    var totalMb = totalBytes / 1048576.0;
                    SetStage(UpdateStage.Downloading,
                        $"正在下载 v{LatestInfo?.Version}... {mb:F1}MB / {totalMb:F1}MB");
                }
            }
        }

        // ==================== 版本解析 ====================

        private static async Task<UpdateInfo?> FetchReleaseInfoAsync(string apiUrl, string source)
        {
            try
            {
                var resp = await _httpClient.GetStringAsync(apiUrl);
                var doc = JsonDocument.Parse(resp);
                var root = doc.RootElement;

                var tagName = root.GetProperty("tag_name").GetString() ?? "";
                var version = NormalizeVersion(tagName);
                var body = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                var prerelease = root.TryGetProperty("prerelease", out var pr) && pr.GetBoolean();

                // 跳过预发布版本
                if (prerelease) return null;

                if (!IsNewerVersion(version)) return null;

                // 获取下载 URL
                string? downloadUrl = null;
                long fileSize = 0;

                if (root.TryGetProperty("assets", out var assets))
                {
                    foreach (var asset in assets.EnumerateArray())
                    {
                        var name = asset.GetProperty("name").GetString() ?? "";
                        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                            name.Contains("NodePulse", StringComparison.OrdinalIgnoreCase))
                        {
                            downloadUrl = asset.GetProperty("browser_download_url").GetString();
                            if (asset.TryGetProperty("size", out var sizeProp))
                                fileSize = sizeProp.GetInt64();
                            break;
                        }
                    }
                }

                return new UpdateInfo
                {
                    Version = version,
                    DownloadUrl = downloadUrl ?? GetDefaultDownloadUrl(version, source),
                    ReleaseNotes = body,
                    Source = source,
                    FileSize = fileSize
                };
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Update] 从 {source} 获取版本信息失败: {ex.Message}");
                return null;
            }
        }

        private static string NormalizeVersion(string tagName)
        {
            if (tagName.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                tagName = tagName[1..];
            return tagName;
        }

        private static bool IsNewerVersion(string remoteVersion)
        {
            return TryParseNumeric(remoteVersion, out var remote) &&
                   TryParseNumeric(CurrentVersion, out var current) &&
                   remote > current;
        }

        private static bool TryParseNumeric(string version, out Version result)
        {
            var cut = version.IndexOfAny(new[] { '-', '+' });
            if (cut >= 0) version = version[..cut];

            var parsed = Version.TryParse(version, out var value);
            result = value ?? new Version(0, 0);
            return parsed;
        }

        // ==================== 工具方法 ====================

        private static void SetStage(UpdateStage stage, string message)
        {
            Stage = stage;
            StatusMessage = message;
            StageChanged?.Invoke(stage, message);
        }

        private static void CleanupTemp(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { /* 忽略清理失败 */ }
        }
    }
}