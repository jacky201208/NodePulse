using System;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NodePulse.Services.Multiplayer
{
    public sealed record TerracottaDownloadProgress(
        double Percent, string Status, long Received = 0, long Total = 0);

    public static class TerracottaBinaryManager
    {
        private static readonly object _lock = new();
        private static string? _cachedExePath;

        private const string RepoOwner = "burningtnt";
        private const string RepoName = "Terracotta";
        private const string LatestApiUrl =
            $"https://gitee.com/api/v5/repos/{RepoOwner}/{RepoName}/releases/latest";
        private const string DownloadBase =
            $"https://gitee.com/{RepoOwner}/{RepoName}/releases/download";
        private const string FallbackTag = "v0.4.2";
        private const string FallbackVersion = "0.4.2";

        private static readonly HttpClient _http = new()
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        static TerracottaBinaryManager()
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("NodePulse-Terracotta/1.0");
        }

        public static string GetPlatformTag()
        {
            if (OperatingSystem.IsAndroid())
                throw new Exception("当前平台不支持陶瓦联机（安卓端请走 FFI 实现）");

            string os =
                OperatingSystem.IsWindows() ? "windows" :
                OperatingSystem.IsLinux() ? "linux" :
                OperatingSystem.IsMacOS() ? "macos" : "";

            if (os.Length == 0)
                throw new Exception("当前平台不支持陶瓦联机");

            string arch = RuntimeInformation.OSArchitecture switch
            {
                Architecture.X64 => "x86_64",
                Architecture.Arm64 => "arm64",
                _ => "x86_64"
            };

            return $"{os}-{arch}";
        }

        public static string GetTerracottaDir()
            => Path.Combine(NodePulse.Helpers.PathHelper.DataDirectory, "terracotta");

        private static string GetConsentFilePath()
            => Path.Combine(NodePulse.Helpers.PathHelper.DataDirectory, "terracotta-consent.txt");

        public static bool HasAcceptedTerms()
        {
            try
            {
                return File.Exists(GetConsentFilePath());
            }
            catch
            {
                return false;
            }
        }

        public static void AcceptTerms()
        {
            try
            {
                string? dir = Path.GetDirectoryName(GetConsentFilePath());
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                File.WriteAllText(
                    GetConsentFilePath(),
                    DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            }
            catch (Exception ex)
            {
                Debug.WriteLine(
                    $"[TerracottaBinaryManager] 写入同意记录失败：{ex.Message}");
            }
        }

        public static bool IsInstalled()
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(_cachedExePath) && File.Exists(_cachedExePath))
                    return true;
            }

            try
            {
                string? exe = FindExecutable(GetTerracottaDir());
                if (exe == null) return false;

                lock (_lock) { _cachedExePath = exe; }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static async Task<string> EnsureExecutableAsync(
            IProgress<TerracottaDownloadProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (OperatingSystem.IsAndroid())
                throw new Exception("当前平台不支持陶瓦联机（安卓端请走 FFI 实现）");

            if (IsInstalled())
            {
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(_cachedExePath))
                    {
                        EnsureExecutablePermission(_cachedExePath);
                        return _cachedExePath;
                    }
                }
            }

            return await DownloadAsync(progress, ct);
        }

        public static async Task<string> DownloadAsync(
            IProgress<TerracottaDownloadProgress>? progress = null,
            CancellationToken ct = default)
        {
            if (OperatingSystem.IsAndroid())
                throw new Exception("当前平台不支持陶瓦联机（安卓端请走 FFI 实现）");

            progress?.Report(new TerracottaDownloadProgress(0, "正在获取陶瓦联机核心信息..."));

            string url = await ResolveAssetUrlAsync(ct);

            string targetDir = GetTerracottaDir();
            string tempFile = Path.Combine(
                Path.GetTempPath(),
                $"nodepulse-terracotta-{Guid.NewGuid():N}.tar.gz");

            try
            {
                progress?.Report(new TerracottaDownloadProgress(1, "正在从 Gitee 下载陶瓦联机核心..."));

                await DownloadFileAsync(url, tempFile, progress, ct);

                progress?.Report(new TerracottaDownloadProgress(85, "正在解压陶瓦联机核心..."));

                if (Directory.Exists(targetDir))
                    Directory.Delete(targetDir, recursive: true);
                Directory.CreateDirectory(targetDir);

                await Task.Run(() => ExtractArchive(tempFile, targetDir), ct);

                progress?.Report(new TerracottaDownloadProgress(95, "正在校验陶瓦联机核心..."));

                string? exe = FindExecutable(targetDir);
                if (exe == null || new FileInfo(exe).Length < 100)
                    throw new Exception("下载的陶瓦联机核心文件不完整，请重试");

                EnsureExecutablePermission(exe);

                lock (_lock) { _cachedExePath = exe; }

                progress?.Report(new TerracottaDownloadProgress(100, "陶瓦联机核心已就绪"));
                return exe;
            }
            finally
            {
                try
                {
                    if (File.Exists(tempFile)) File.Delete(tempFile);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(
                        $"[TerracottaBinaryManager] 清理临时文件失败：{ex.Message}");
                }
            }
        }

        private static async Task<string> ResolveAssetUrlAsync(CancellationToken ct)
        {
            string platform = GetPlatformTag();

            try
            {
                using var resp = await _http.GetAsync(LatestApiUrl, ct);
                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

                    string? tag = doc.RootElement.TryGetProperty("tag_name", out var t)
                        ? t.GetString()
                        : null;

                    string version = NormalizeVersion(tag) ?? FallbackVersion;

                    if (doc.RootElement.TryGetProperty("assets", out var assets) &&
                        assets.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            string? name = asset.TryGetProperty("name", out var n)
                                ? n.GetString()
                                : null;

                            if (string.IsNullOrEmpty(name)) continue;
                            if (!name.StartsWith($"terracotta-{version}-{platform}",
                                    StringComparison.OrdinalIgnoreCase)) continue;

                            string? url = asset.TryGetProperty("browser_download_url", out var u)
                                ? u.GetString()
                                : null;

                            if (!string.IsNullOrEmpty(url)) return url;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(
                    $"[TerracottaBinaryManager] 查询 Gitee 发布信息失败：{ex.Message}");
            }

            string assetName = $"terracotta-{FallbackVersion}-{platform}-pkg.tar.gz";
            return $"{DownloadBase}/{FallbackTag}/{assetName}";
        }

        private static string? NormalizeVersion(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;

            string v = tag.Trim();
            if (v.StartsWith("release-", StringComparison.OrdinalIgnoreCase))
                v = v[8..];
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                v = v[1..];

            return v.Length == 0 ? null : v;
        }

        private static async Task DownloadFileAsync(
            string url,
            string destPath,
            IProgress<TerracottaDownloadProgress>? progress,
            CancellationToken ct)
        {
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!resp.IsSuccessStatusCode)
                throw new Exception(
                    $"从 Gitee 下载失败（HTTP {(int)resp.StatusCode}），请检查网络后重试");

            long total = resp.Content.Headers.ContentLength ?? 0;
            long received = 0;

            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = new FileStream(destPath, FileMode.Create,
                FileAccess.Write, FileShare.None, 81920, useAsync: true);

            byte[] buffer = new byte[81920];
            int read;

            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                received += read;

                if (total > 0)
                {
                    double percent = 2 + received * 82.0 / total;
                    progress?.Report(new TerracottaDownloadProgress(
                        percent,
                        $"正在下载陶瓦联机核心... {received * 100 / total}%",
                        received,
                        total));
                }
                else
                {
                    progress?.Report(new TerracottaDownloadProgress(
                        2,
                        $"正在下载陶瓦联机核心... 已接收 {received / 1024.0 / 1024:F1} MB",
                        received,
                        0));
                }
            }

            if (received < 1024)
                throw new Exception("下载内容异常，请检查网络后重试");
        }

        private static void ExtractArchive(string archivePath, string targetDir)
        {
            string root = Path.GetFullPath(targetDir);

            using var fs = File.OpenRead(archivePath);
            using var gz = new GZipStream(fs, CompressionMode.Decompress);
            using var reader = new TarReader(gz);

            while (reader.GetNextEntry() is { } entry)
            {
                string name = entry.Name.Replace('\\', '/').TrimStart('/');
                if (string.IsNullOrEmpty(name)) continue;
                if (name.Split('/').Any(seg => seg == "..")) continue;

                string dest = Path.GetFullPath(Path.Combine(root, name));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

                if (entry.EntryType == TarEntryType.Directory)
                {
                    Directory.CreateDirectory(dest);
                    continue;
                }

                if (entry.EntryType is not (TarEntryType.RegularFile
                    or TarEntryType.V7RegularFile)) continue;

                string? dir = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                entry.ExtractToFile(dest, overwrite: true);
            }
        }

        private static string? FindExecutable(string dir)
        {
            if (!Directory.Exists(dir)) return null;

            string pattern = OperatingSystem.IsWindows() ? "terracotta*.exe" : "terracotta*";

            var files = Directory
                .GetFiles(dir, pattern, SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .Where(f => !f.EndsWith(".so", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (files.Length == 0) return null;

            return files
                .OrderByDescending(f => new FileInfo(f).Length)
                .First();
        }

        private static void EnsureExecutablePermission(string path)
        {
            if (OperatingSystem.IsWindows()) return;

            try
            {
                var mode = File.GetUnixFileMode(path);
                File.SetUnixFileMode(path,
                    mode |
                    UnixFileMode.UserExecute |
                    UnixFileMode.GroupExecute |
                    UnixFileMode.OtherExecute);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(
                    $"[TerracottaBinaryManager] chmod 失败（可忽略）：{ex.Message}");
            }
        }

        public static void ClearCache()
        {
            try
            {
                var dir = GetTerracottaDir();
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);

                lock (_lock) { _cachedExePath = null; }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(
                    $"[TerracottaBinaryManager] 清理失败：{ex.Message}");
            }
        }
    }
}