using NodePulse.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace NodePulse.Services
{
    public static class CurseForgeService
    {
        private const string MirrorBaseUrl = "https://bmclapi2.bangbang93.com";
        private const string OfficialBaseUrl = "https://api.curseforge.com/v1";

        private const string DefaultApiKey = "";

        private const int BatchFileChunkSize = 100;

        private static string? _apiKey;

        private static readonly HttpClient _http = new()
        {
            Timeout = TimeSpan.FromSeconds(30)
        };

        static CurseForgeService()
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                "NodePulse/1.0 (https://github.com/nodepulse)");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }

        private static string ResolveApiKey()
        {
            try
            {
                var env = Environment.GetEnvironmentVariable("NODEPULSE_CURSEFORGE_API_KEY");
                if (!string.IsNullOrWhiteSpace(env))
                    return env.Trim();
            }
            catch { }

            try
            {
                var secretsPath = Path.Combine(
                    NodePulse.Helpers.PathHelper.LauncherDirectory, "secrets.json");
                if (File.Exists(secretsPath))
                {
                    var node = System.Text.Json.Nodes.JsonNode.Parse(
                        File.ReadAllText(secretsPath));
                    var key = node?["curseforge_api_key"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(key))
                        return key.Trim();
                }
            }
            catch { }

            return DefaultApiKey;
        }

        private static string ApiKey => _apiKey ??= ResolveApiKey();

        public static bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);

        public static void Configure(string? apiKey)
        {
            _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
        }

        private static async Task<string?> GetJsonAsync(string officialPath, string mirrorPath,
            CancellationToken ct)
        {
            if (HasApiKey)
            {
                try
                {
                    var req = new HttpRequestMessage(HttpMethod.Get,
                        OfficialBaseUrl + officialPath);
                    req.Headers.TryAddWithoutValidation("x-api-key", ApiKey);

                    using var resp = await _http.SendAsync(req, ct);
                    if (resp.IsSuccessStatusCode)
                        return await resp.Content.ReadAsStringAsync(ct);

                    System.Diagnostics.Debug.WriteLine(
                        $"[CurseForge] 官方 API 返回 {resp.StatusCode}，回退镜像");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[CurseForge] 官方 API 失败：{ex.Message}，回退镜像");
                }
            }

            try
            {
                return await _http.GetStringAsync(MirrorBaseUrl + mirrorPath, ct);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 镜像请求失败：{ex.Message}");
                return null;
            }
        }

        public static async Task<CfSearchResponse?> SearchModsAsync(
            string query,
            string? gameVersion = null,
            string? loader = null,
            int offset = 0,
            int limit = 20,
            bool sortByDownloads = false,
            int? classId = null,
            CancellationToken ct = default)
        {
            try
            {
                var queryParams = new List<string>
                {
                    $"gameId=432",
                    $"pageSize={limit}",
                    $"index={offset}"
                };

                if (!string.IsNullOrWhiteSpace(query))
                    queryParams.Add($"searchFilter={Uri.EscapeDataString(query)}");

                if (!string.IsNullOrWhiteSpace(gameVersion))
                    queryParams.Add($"gameVersion={Uri.EscapeDataString(gameVersion)}");

                if (classId.HasValue)
                    queryParams.Add($"classId={classId.Value}");

                queryParams.Add($"sortField={(sortByDownloads ? 6 : 2)}");
                queryParams.Add("sortOrder=desc");

                var qs = string.Join("&", queryParams);

                var json = await GetJsonAsync($"/mods/search?{qs}", $"/mc-mods?{qs}", ct);
                if (json == null)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[CurseForge] SearchModsAsync: 响应为空 query={query} offset={offset}");
                    return null;
                }

                var result = JsonSerializer.Deserialize<CfSearchResponse>(json);
                if (result == null)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[CurseForge] SearchModsAsync: JSON 反序列化失败, 前200字符: {json[..Math.Min(200, json.Length)]}");
                }
                return result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 搜索失败: {ex.Message}");
                return null;
            }
        }

        public static async Task<CfModDetail?> GetModDetailAsync(
            long addonId,
            CancellationToken ct = default)
        {
            try
            {
                var json = await GetJsonAsync(
                    $"/mods/{addonId}", $"/mc-addon/{addonId}", ct);
                if (json == null) return null;

                var resp = JsonSerializer.Deserialize<CfModDetailResponse>(json);
                return resp?.Data;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 获取详情失败: {ex.Message}");
                return null;
            }
        }

        public static async Task<string?> GetModDescriptionAsync(
            long addonId,
            CancellationToken ct = default)
        {
            try
            {
                var json = await GetJsonAsync(
                    $"/mods/{addonId}/description", $"/mc-addon/{addonId}/description", ct);
                if (json == null) return null;

                var resp = JsonSerializer.Deserialize<CfDescriptionResponse>(json);
                return resp?.Data;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 获取项目介绍失败: {ex.Message}");
                return null;
            }
        }

        public static async Task<List<CfFile>> GetFilesAsync(
            long addonId,
            CancellationToken ct = default)
        {
            try
            {
                var json = await GetJsonAsync(
                    $"/mods/{addonId}/files", $"/mc-addon/{addonId}/files", ct);
                if (json == null) return new();

                var resp = JsonSerializer.Deserialize<CfFilesResponse>(json);
                return resp?.Data ?? new();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 获取文件列表失败: {ex.Message}");
                return new();
            }
        }

        public static async Task<CfFile?> GetFileByIdAsync(
            long addonId,
            long fileId,
            CancellationToken ct = default)
        {
            var seen = new HashSet<long>();

            for (int index = 0; index < 10; index++)
            {
                var files = await GetFilesPageAsync(addonId, index, 50, ct);
                if (files.Count == 0) return null;

                var match = files.FirstOrDefault(f => f.Id == fileId);
                if (match != null) return match;

                var added = false;
                foreach (var f in files)
                {
                    if (seen.Add(f.Id)) added = true;
                }

                if (!added || files.Count < 50) return null;
            }

            return null;
        }

        private static async Task<List<CfFile>> GetFilesPageAsync(
            long addonId,
            int index,
            int pageSize,
            CancellationToken ct)
        {
            try
            {
                var query = pageSize > 0
                    ? $"?pageSize={pageSize}&index={index}"
                    : "";

                var json = await GetJsonAsync(
                    $"/mods/{addonId}/files{query}",
                    $"/mc-addon/{addonId}/files{query}",
                    ct);
                if (json == null) return new();

                var resp = JsonSerializer.Deserialize<CfFilesResponse>(json);
                return resp?.Data ?? new();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 获取文件分页失败: {ex.Message}");
                return new();
            }
        }

        public static async Task<List<CfFile>> GetFilesByIdsAsync(
            IEnumerable<long> fileIds,
            CancellationToken ct = default)
        {
            var ids = fileIds.Where(id => id > 0).Distinct().ToList();
            var result = new List<CfFile>();
            if (ids.Count == 0) return result;

            for (var offset = 0; offset < ids.Count; offset += BatchFileChunkSize)
            {
                ct.ThrowIfCancellationRequested();

                var chunk = ids.Skip(offset).Take(BatchFileChunkSize).ToList();

                if (!HasApiKey) break;

                try
                {
                    var body = "{\"fileIds\":[" + string.Join(",", chunk) + "]}";

                    using var req = new HttpRequestMessage(
                        HttpMethod.Post, OfficialBaseUrl + "/mods/files");
                    req.Headers.TryAddWithoutValidation("x-api-key", ApiKey);
                    req.Content = new StringContent(
                        body, Encoding.UTF8, "application/json");

                    using var resp = await _http.SendAsync(req, ct);
                    if (!resp.IsSuccessStatusCode)
                    {
                        System.Diagnostics.Debug.WriteLine(
                            $"[CurseForge] 批量文件查询返回 {resp.StatusCode}");
                        continue;
                    }

                    var json = await resp.Content.ReadAsStringAsync(ct);
                    var parsed = JsonSerializer.Deserialize<CfFilesResponse>(json);
                    if (parsed?.Data != null) result.AddRange(parsed.Data);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[CurseForge] 批量文件查询失败：{ex.Message}");
                }
            }

            return result;
        }

        private static readonly string[] CdnHosts =
        {
            "https://edge.forgecdn.net",
            "https://mediafilez.forgecdn.net"
        };

        public static async Task<string?> GetDownloadUrlAsync(
            long addonId,
            long fileId,
            CancellationToken ct = default)
        {
            var apiUrl = await TryGetDownloadUrlFromApiAsync(addonId, fileId, ct);
            if (!string.IsNullOrWhiteSpace(apiUrl))
                return apiUrl;

            var file = await GetFileDetailAsync(addonId, fileId, ct);

            if (!string.IsNullOrWhiteSpace(file?.DownloadUrl))
                return file!.DownloadUrl;

            var fileName = file?.FileName;
            if (string.IsNullOrWhiteSpace(fileName))
                fileName = (await GetFileByIdAsync(addonId, fileId, ct))?.FileName;

            if (!string.IsNullOrWhiteSpace(fileName))
            {
                foreach (var host in CdnHosts)
                {
                    var candidate =
                        $"{host}/files/{fileId / 1000}/{fileId % 1000}/{Uri.EscapeDataString(fileName!)}";
                    if (await IsUrlReachableAsync(candidate, ct))
                        return candidate;
                }
            }

            return null;
        }

        private static async Task<string?> TryGetDownloadUrlFromApiAsync(
            long addonId,
            long fileId,
            CancellationToken ct)
        {
            try
            {
                var json = await GetJsonAsync(
                    $"/mods/{addonId}/files/{fileId}/download-url",
                    $"/mc-addon/{addonId}/files/{fileId}/download-url",
                    ct);
                if (json == null) return null;

                var resp = JsonSerializer.Deserialize<CfDownloadUrlResponse>(json);
                return string.IsNullOrWhiteSpace(resp?.Data) ? null : resp!.Data;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 获取下载链接失败: {ex.Message}");
                return null;
            }
        }

        public static async Task<CfFile?> GetFileDetailAsync(
            long addonId,
            long fileId,
            CancellationToken ct = default)
        {
            try
            {
                var json = await GetJsonAsync(
                    $"/mods/{addonId}/files/{fileId}",
                    $"/mc-addon/{addonId}/files/{fileId}",
                    ct);
                if (json == null) return null;

                var resp = JsonSerializer.Deserialize<CfFileResponse>(json);
                return resp?.Data;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 获取文件详情失败: {ex.Message}");
                return null;
            }
        }

        private static async Task<bool> IsUrlReachableAsync(string url, CancellationToken ct)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);

                using var resp = await _http.SendAsync(
                    req, HttpCompletionOption.ResponseHeadersRead, ct);
                return resp.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] CDN 探测失败 {url}: {ex.Message}");
                return false;
            }
        }

        public static async Task<Bitmap?> LoadIconAsync(
            string? url,
            CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(url)) return null;

            try
            {
                var bytes = await _http.GetByteArrayAsync(url, ct);
                if (bytes.Length == 0) return null;

                using var ms = new MemoryStream(bytes);
                return new Bitmap(ms);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CurseForge] 图标加载失败: {ex.Message}");
                return null;
            }
        }

        public static async Task DownloadFileToPathAsync(
            long addonId,
            long fileId,
            string targetPath,
            Action<long, long>? progress = null,
            CancellationToken ct = default)
        {
            var downloadUrl = await GetDownloadUrlAsync(addonId, fileId, ct);
            if (string.IsNullOrEmpty(downloadUrl))
                throw new Exception("无法获取下载链接（该项目可能禁止第三方下载）");

            await ModrinthService.DownloadUrlToPathAsync(downloadUrl, targetPath, progress, ct);
        }

        public static int GetClassId(string projectType) => projectType switch
        {
            "mod" => 6,
            "modpack" => 4471,
            "datapack" => 4546,
            "resourcepack" => 12,
            "shader" => 4548,
            "world" => 17,
            _ => 6
        };
    }
}