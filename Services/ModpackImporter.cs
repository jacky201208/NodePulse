using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NodePulse.Models;

namespace NodePulse.Services
{
    public static class ModpackImporter
    {
        private const int DownloadConcurrency = 4;
        private const int MaxDependencyAdditions = 40;

        public static ModpackInfo Parse(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new Exception("整合包文件不存在");

            using var zip = ZipFile.OpenRead(filePath);

            var modrinthEntry = FindIndexEntry(zip, "modrinth.index.json");
            var curseEntry = FindIndexEntry(zip, "manifest.json");

            var isZip = Path.GetExtension(filePath)
                .Equals(".zip", StringComparison.OrdinalIgnoreCase);

            ZipArchiveEntry? indexEntry;
            bool useModrinth;

            if (isZip)
            {
                useModrinth = curseEntry == null && modrinthEntry != null;
                indexEntry = curseEntry ?? modrinthEntry;
            }
            else
            {
                useModrinth = modrinthEntry != null;
                indexEntry = modrinthEntry ?? curseEntry;
            }

            if (indexEntry == null)
            {
                throw new Exception(
                    "无法识别该整合包格式\n\n" +
                    "Modrinth 整合包应为 .mrpack（内含 modrinth.index.json）\n" +
                    "CurseForge 整合包应为 .zip（内含 manifest.json）");
            }

            var info = useModrinth
                ? ParseModrinth(ReadEntryText(indexEntry), filePath)
                : ParseCurseForge(ReadEntryText(indexEntry), filePath);

            var rootPrefix = GetRootPrefix(indexEntry.FullName);

            info.RootPrefix = rootPrefix;
            info.FilePath = filePath;
            return info;
        }

        private static ZipArchiveEntry? FindIndexEntry(ZipArchive zip, string fileName)
        {
            var rootLevel = zip.Entries.FirstOrDefault(e =>
                NormalizeEntry(e.FullName).Equals(fileName, StringComparison.OrdinalIgnoreCase));

            if (rootLevel != null) return rootLevel;

            var nested = zip.Entries
                .Where(e => NormalizeEntry(e.FullName)
                    .EndsWith("/" + fileName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => NormalizeEntry(e.FullName).Length)
                .FirstOrDefault();

            return nested;
        }

        private static string GetRootPrefix(string entryFullName)
        {
            var normalized = NormalizeEntry(entryFullName);
            var index = normalized.LastIndexOf('/');
            return index < 0 ? "" : normalized[..(index + 1)];
        }

        public static string GetLoaderLabel(ModpackInfo pack)
        {
            if (pack.LoaderType == ModLoaderType.None) return "原版";

            var name = pack.LoaderType switch
            {
                ModLoaderType.Fabric => "Fabric",
                ModLoaderType.Forge => "Forge",
                ModLoaderType.NeoForge => "NeoForge",
                ModLoaderType.Quilt => "Quilt",
                ModLoaderType.OptiFine => "OptiFine",
                _ => "原版"
            };

            return string.IsNullOrEmpty(pack.LoaderVersion)
                ? name
                : $"{name} {pack.LoaderVersion}";
        }

        public static string GetDefaultInstanceName(ModpackInfo pack)
        {
            var baseName = pack.Name?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = string.IsNullOrEmpty(pack.LoaderVersion)
                    ? pack.McVersion
                    : $"{pack.McVersion}-{pack.LoaderType}_{pack.LoaderVersion}";
            }

            return SanitizeInstanceName(baseName);
        }

        public static string SanitizeInstanceName(string name)
        {
            return SanitizeFileName(name, "Modpack");
        }

        public static string SanitizeFileName(string name, string fallback = "modpack")
        {
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();

            foreach (var ch in name ?? "")
            {
                if (invalid.Contains(ch)) continue;
                sb.Append(ch);
            }

            var result = sb.ToString().Trim().TrimEnd('.');
            if (result.Length > 60) result = result[..60].Trim();
            if (string.IsNullOrWhiteSpace(result)) result = fallback;

            return result;
        }

        public static string EnsureUniqueInstanceName(string name)
        {
            var versionsDir = Path.Combine(VersionScanner.MinecraftFolder, "versions");
            var candidate = name;
            var index = 2;

            while (Directory.Exists(Path.Combine(versionsDir, candidate)) &&
                   Directory.GetFiles(Path.Combine(versionsDir, candidate)).Length > 0)
            {
                candidate = $"{name} ({index})";
                index++;
                if (index > 999) break;
            }

            return candidate;
        }

        public static async Task<ModpackInstallResult> InstallFilesAsync(
            ModpackInfo pack,
            string instanceName,
            Action<ModpackInstallProgress>? onProgress,
            CancellationToken ct = default)
        {
            var result = new ModpackInstallResult();
            var instanceDir = Path.Combine(
                VersionScanner.MinecraftFolder, "versions", instanceName);
            Directory.CreateDirectory(instanceDir);

            try
            {
                File.WriteAllText(
                    Path.Combine(instanceDir, MinecraftInstance.ImportedMarker), "");
            }
            catch { }

            var progress = new ModpackInstallProgress { Stage = "准备整合包文件" };
            Report(onProgress, progress);

            List<ModpackFileEntry> entries;

            if (pack.Source == "curseforge")
                entries = await ResolveCurseForgeEntriesAsync(pack, progress, onProgress, ct)
                    .ConfigureAwait(false);
            else
                entries = pack.Files.ToList();

            ct.ThrowIfCancellationRequested();

            entries = Deduplicate(entries);
            result.TotalFiles = entries.Count;

            progress.Stage = "下载整合包文件";
            progress.Done = 0;
            progress.Total = entries.Count;
            progress.CurrentFile = "";
            Report(onProgress, progress);

            var failures = new List<string>();
            var failedEntries = new List<ModpackFileEntry>();
            var processed = 0;
            var skipped = 0;
            var semaphore = new SemaphoreSlim(DownloadConcurrency);

            var tasks = entries.Select(async entry =>
            {
                await semaphore.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    ct.ThrowIfCancellationRequested();

                    var targetPath = SafeCombine(instanceDir, entry.Path);

                    if (entry.Size > 0 && File.Exists(targetPath) &&
                        new FileInfo(targetPath).Length == entry.Size)
                    {
                        Interlocked.Increment(ref skipped);
                        return;
                    }

                    await DownloadEntryAsync(entry, targetPath, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lock (failedEntries) failedEntries.Add(entry);
                }
                finally
                {
                    semaphore.Release();
                    progress.Done = Interlocked.Increment(ref processed);
                    progress.CurrentFile = entry.FileName;
                    Report(onProgress, progress);
                }
            }).ToList();

            await Task.WhenAll(tasks).ConfigureAwait(false);

            result.SkippedFiles = skipped;

            ct.ThrowIfCancellationRequested();

            if (failedEntries.Count > 0)
            {
                var retryList = failedEntries.ToList();
                failedEntries.Clear();

                progress.Stage = "重试失败的文件";
                progress.Done = 0;
                progress.Total = retryList.Count;
                progress.CurrentFile = $"正在重试 {retryList.Count} 个文件...";
                Report(onProgress, progress);

                var retried = 0;

                foreach (var entry in retryList)
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        var targetPath = SafeCombine(instanceDir, entry.Path);
                        await Task.Delay(400, ct).ConfigureAwait(false);
                        await DownloadEntryAsync(entry, targetPath, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lock (failures)
                            failures.Add($"{entry.FileName}：{ex.Message}");
                    }
                    finally
                    {
                        progress.Done = Interlocked.Increment(ref retried);
                        progress.CurrentFile = entry.FileName;
                        Report(onProgress, progress);
                    }
                }
            }

            ct.ThrowIfCancellationRequested();

            progress.Stage = "解压覆盖文件";
            progress.Done = 0;
            progress.Total = 0;
            progress.CurrentFile = "正在解压整合包覆盖文件...";
            Report(onProgress, progress);

            result.OverrideFiles = ExtractOverrides(
                pack.FilePath, pack.OverridesPrefix, pack.RootPrefix,
                instanceDir, progress, onProgress);

            lock (failures) result.FailedFiles.AddRange(failures);
            return result;
        }

        private static async Task<List<ModpackFileEntry>> ResolveCurseForgeEntriesAsync(
            ModpackInfo pack,
            ModpackInstallProgress progress,
            Action<ModpackInstallProgress>? onProgress,
            CancellationToken ct)
        {
            var resolved = new List<(ModpackFileEntry entry, CfFile file)>();
            var missing = new List<ModpackFileEntry>();

            progress.Stage = "解析 CurseForge 文件信息";
            progress.Done = 0;
            progress.Total = pack.Files.Count;
            progress.CurrentFile = "";
            Report(onProgress, progress);

            var batchFiles = await CurseForgeService
                .GetFilesByIdsAsync(pack.Files.Select(f => f.FileId), ct)
                .ConfigureAwait(false);

            var fileMap = new Dictionary<long, CfFile>();
            foreach (var f in batchFiles) fileMap[f.Id] = f;

            var semaphore = new SemaphoreSlim(6);
            var processed = 0;

            var tasks = pack.Files.Select(async item =>
            {
                await semaphore.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    ct.ThrowIfCancellationRequested();

                    CfFile? file = null;
                    if (fileMap.TryGetValue(item.FileId, out var hit))
                        file = hit;
                    else
                        file = await CurseForgeService
                            .GetFileByIdAsync(item.ProjectId, item.FileId, ct)
                            .ConfigureAwait(false);

                    if (file != null)
                        lock (resolved) resolved.Add((item, file));
                    else
                        lock (missing) missing.Add(item);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch { }
                finally
                {
                    semaphore.Release();
                    progress.Done = Interlocked.Increment(ref processed);
                    Report(onProgress, progress);
                }
            }).ToList();

            await Task.WhenAll(tasks).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();

            var knownProjects = new HashSet<long>(resolved.Select(r => r.entry.ProjectId));
            var extras = new List<(long projectId, CfFile file)>();

            progress.Stage = "解析 Mod 依赖";
            progress.Done = 0;
            progress.Total = 0;
            progress.CurrentFile = "正在检查缺失的前置 Mod...";
            Report(onProgress, progress);

            foreach (var item in resolved.ToList())
            {
                ct.ThrowIfCancellationRequested();

                foreach (var dep in item.file.Dependencies)
                {
                    if (dep.Type != 3) continue;
                    if (dep.ModId <= 0) continue;
                    if (extras.Count >= MaxDependencyAdditions) break;
                    if (!knownProjects.Add(dep.ModId)) continue;

                    var file = await PickLatestCompatibleFileAsync(pack, dep.ModId, ct)
                        .ConfigureAwait(false);

                    if (file != null) extras.Add((dep.ModId, file));
                }
            }

            var entries = new List<ModpackFileEntry>();

            foreach (var item in resolved)
            {
                var fileName = string.IsNullOrWhiteSpace(item.file.FileName)
                    ? $"{item.entry.ProjectId}-{item.entry.FileId}.jar"
                    : item.file.FileName;

                entries.Add(new ModpackFileEntry
                {
                    Path = $"{ResolveTargetFolder(item.file)}/{fileName}",
                    Url = item.file.DownloadUrl ?? "",
                    Size = item.file.FileLength,
                    Required = item.entry.Required,
                    ProjectId = item.entry.ProjectId,
                    FileId = item.file.Id
                });
            }

            foreach (var extra in extras)
            {
                var fileName = string.IsNullOrWhiteSpace(extra.file.FileName)
                    ? $"{extra.projectId}-{extra.file.Id}.jar"
                    : extra.file.FileName;

                entries.Add(new ModpackFileEntry
                {
                    Path = $"{ResolveTargetFolder(extra.file)}/{fileName}",
                    Url = extra.file.DownloadUrl ?? "",
                    Size = extra.file.FileLength,
                    Required = true,
                    ProjectId = extra.projectId,
                    FileId = extra.file.Id
                });
            }

            foreach (var item in missing)
            {
                entries.Add(new ModpackFileEntry
                {
                    Path = $"mods/{item.ProjectId}-{item.FileId}.jar",
                    Url = "",
                    Size = 0,
                    Required = item.Required,
                    ProjectId = item.ProjectId,
                    FileId = item.FileId
                });
            }

            return entries;
        }

        private static string ResolveTargetFolder(CfFile file)
        {
            var modules = file.Modules
                .Select(m => m.Name ?? "")
                .Where(n => n.Length > 0)
                .ToList();

            if (modules.Count == 0) return "mods";

            var fileName = file.FileName ?? "";

            if (modules.Any(m => m.Equals("META-INF", StringComparison.OrdinalIgnoreCase) ||
                                 m.Equals("mcmod.info", StringComparison.OrdinalIgnoreCase) ||
                                 m.Equals("fabric.mod.json", StringComparison.OrdinalIgnoreCase)) ||
                fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                return "mods";

            if (modules.Any(m => m.Equals("pack.mcmeta", StringComparison.OrdinalIgnoreCase)))
                return "resourcepacks";

            if (modules.Any(m => m.Equals("shaders", StringComparison.OrdinalIgnoreCase)))
                return "shaderpacks";

            return "saves";
        }

        private static async Task<CfFile?> PickLatestCompatibleFileAsync(
            ModpackInfo pack,
            long projectId,
            CancellationToken ct)
        {
            var files = await CurseForgeService.GetFilesAsync(projectId, ct).ConfigureAwait(false);
            if (files.Count == 0) return null;

            var loaderName = pack.LoaderType switch
            {
                ModLoaderType.Fabric => "Fabric",
                ModLoaderType.Forge => "Forge",
                ModLoaderType.NeoForge => "NeoForge",
                ModLoaderType.Quilt => "Quilt",
                _ => ""
            };

            var candidates = files
                .Where(f => f.GameVersions.Any(g =>
                    g.Equals(pack.McVersion, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (candidates.Count == 0) candidates = files.ToList();

            if (!string.IsNullOrEmpty(loaderName))
            {
                var withLoader = candidates
                    .Where(f => f.GameVersions.Any(g =>
                        g.Equals(loaderName, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                if (withLoader.Count > 0) candidates = withLoader;
            }

            return candidates
                .OrderByDescending(f => ParseDate(f.FileDate))
                .FirstOrDefault();
        }

        private static List<ModpackFileEntry> Deduplicate(List<ModpackFileEntry> entries)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<ModpackFileEntry>();

            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Path)) continue;
                if (!seen.Add(entry.Path)) continue;
                result.Add(entry);
            }

            return result;
        }

        private static async Task DownloadEntryAsync(
            ModpackFileEntry entry,
            string targetPath,
            CancellationToken ct)
        {
            var dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            Exception? lastError = null;

            foreach (var url in GetCandidateUrls(entry))
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    await ModrinthService
                        .DownloadUrlToPathAsync(url, targetPath, null, ct)
                        .ConfigureAwait(false);

                    if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 0)
                        return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            if (entry.ProjectId > 0 && entry.FileId > 0)
            {
                try
                {
                    await CurseForgeService
                        .DownloadFileToPathAsync(entry.ProjectId, entry.FileId, targetPath, null, ct)
                        .ConfigureAwait(false);

                    if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 0)
                        return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            try { if (File.Exists(targetPath)) File.Delete(targetPath); } catch { }

            throw new Exception(lastError?.Message ?? "没有可用的下载链接");
        }

        private static IEnumerable<string> GetCandidateUrls(ModpackFileEntry entry)
        {
            if (string.IsNullOrEmpty(entry.Url)) return Array.Empty<string>();

            var urls = new List<string> { entry.Url };

            if (VersionDownloader.UseMirror &&
                entry.Url.Contains("cdn.modrinth.com", StringComparison.OrdinalIgnoreCase))
            {
                urls.Add(entry.Url.Replace(
                    "https://cdn.modrinth.com/",
                    "https://bmclapi2.bangbang93.com/"));
            }

            return urls;
        }

        private static int ExtractOverrides(
            string archivePath,
            string overridesPrefix,
            string rootPrefixValue,
            string instanceDir,
            ModpackInstallProgress progress,
            Action<ModpackInstallProgress>? onProgress)
        {
            if (!File.Exists(archivePath)) return 0;

            var rootPrefix = NormalizeEntry(rootPrefixValue ?? "").Trim('/');
            if (!string.IsNullOrEmpty(rootPrefix)) rootPrefix += "/";

            var overridesPrefixes = new List<string>();
            var custom = NormalizeEntry(overridesPrefix ?? "").Trim('/');
            if (!string.IsNullOrEmpty(custom))
            {
                overridesPrefixes.Add(rootPrefix + custom + "/");
            }
            else
            {
                overridesPrefixes.Add(rootPrefix + "overrides/");
            }

            var clientPrefix = rootPrefix + "client-overrides/";

            var extracted = 0;

            using var zip = ZipFile.OpenRead(archivePath);

            foreach (var entry in zip.Entries)
            {
                var name = NormalizeEntry(entry.FullName);
                if (name.EndsWith("/", StringComparison.Ordinal)) continue;

                string? relative = null;
                foreach (var prefix in overridesPrefixes)
                {
                    if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        relative = name[prefix.Length..];
                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(relative)) continue;

                try
                {
                    var target = SafeCombine(instanceDir, relative);
                    var dir = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    entry.ExtractToFile(target, overwrite: true);
                    extracted++;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Modpack] 解压 {name} 失败：{ex.Message}");
                }

                if (extracted % 20 == 0)
                {
                    progress.CurrentFile = $"正在解压 {Path.GetFileName(relative)}...";
                    Report(onProgress, progress);
                }
            }

            foreach (var entry in zip.Entries)
            {
                var name = NormalizeEntry(entry.FullName);
                if (name.EndsWith("/", StringComparison.Ordinal)) continue;
                if (!name.StartsWith(clientPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                var relative = name[clientPrefix.Length..];
                if (string.IsNullOrWhiteSpace(relative)) continue;

                try
                {
                    var target = SafeCombine(instanceDir, relative);
                    var dir = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    entry.ExtractToFile(target, overwrite: true);
                    extracted++;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Modpack] 解压 {name} 失败：{ex.Message}");
                }

                if (extracted % 20 == 0)
                {
                    progress.CurrentFile = $"正在解压 {Path.GetFileName(relative)}...";
                    Report(onProgress, progress);
                }
            }

            return extracted;
        }

        private static string SafeCombine(string root, string relative)
        {
            var normalizedRoot = Path.GetFullPath(root);
            var full = Path.GetFullPath(
                Path.Combine(normalizedRoot, relative.Replace('/', Path.DirectorySeparatorChar)));

            if (!full.StartsWith(normalizedRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(full, normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception($"整合包包含非法路径：{relative}");
            }

            return full;
        }

        private static ModpackInfo ParseModrinth(string text, string filePath)
        {
            JsonNode? node;
            try { node = JsonNode.Parse(text); }
            catch { throw new Exception("modrinth.index.json 解析失败"); }

            var root = node as JsonObject
                ?? throw new Exception("modrinth.index.json 格式无效");

            var info = new ModpackInfo
            {
                Source = "modrinth",
                Name = GetString(root, "name")
                    ?? Path.GetFileNameWithoutExtension(filePath),
                Version = GetString(root, "versionId") ?? "",
                Summary = GetString(root, "summary") ?? "",
                OverridesPrefix = "overrides"
            };

            var deps = root["dependencies"] as JsonObject;

            info.McVersion = GetString(deps, "minecraft") ?? "";
            if (string.IsNullOrEmpty(info.McVersion))
                throw new Exception("整合包缺少 Minecraft 版本信息");

            var fabric = GetString(deps, "fabric-loader");
            var quilt = GetString(deps, "quilt-loader");
            var neoforge = GetString(deps, "neoforge");
            var forge = GetString(deps, "forge");

            if (!string.IsNullOrEmpty(fabric))
            {
                info.LoaderType = ModLoaderType.Fabric;
                info.LoaderVersion = fabric;
            }
            else if (!string.IsNullOrEmpty(quilt))
            {
                info.LoaderType = ModLoaderType.Quilt;
                info.LoaderVersion = quilt;
            }
            else if (!string.IsNullOrEmpty(neoforge))
            {
                info.LoaderType = ModLoaderType.NeoForge;
                info.LoaderVersion = neoforge;
            }
            else if (!string.IsNullOrEmpty(forge))
            {
                info.LoaderType = ModLoaderType.Forge;
                info.LoaderVersion = forge;
            }

            if (root["files"] is JsonArray files)
            {
                foreach (var item in files)
                {
                    if (item is not JsonObject f) continue;

                    var env = f["env"] as JsonObject;
                    var client = GetString(env, "client") ?? "required";
                    if (client.Equals("unsupported", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var path = GetString(f, "path") ?? "";
                    if (string.IsNullOrWhiteSpace(path)) continue;

                    var entry = new ModpackFileEntry
                    {
                        Path = NormalizeEntry(path),
                        Size = GetLong(f, "fileSize"),
                        Required = !client.Equals("optional", StringComparison.OrdinalIgnoreCase)
                    };

                    if (f["downloads"] is JsonArray downloads)
                    {
                        foreach (var d in downloads)
                        {
                            var url = TryGetString(d);
                            if (!string.IsNullOrEmpty(url))
                            {
                                entry.Url = url;
                                break;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(entry.Url)) continue;

                    info.Files.Add(entry);
                }
            }

            return info;
        }

        private static ModpackInfo ParseCurseForge(string text, string filePath)
        {
            JsonNode? node;
            try { node = JsonNode.Parse(text); }
            catch { throw new Exception("manifest.json 解析失败"); }

            var root = node as JsonObject
                ?? throw new Exception("manifest.json 格式无效");

            var info = new ModpackInfo
            {
                Source = "curseforge",
                Name = GetString(root, "name")
                    ?? Path.GetFileNameWithoutExtension(filePath),
                Version = GetString(root, "version") ?? "",
                Author = GetString(root, "author") ?? "",
                OverridesPrefix = GetString(root, "overrides") ?? "overrides"
            };

            var mc = root["minecraft"] as JsonObject;

            info.McVersion = GetString(mc, "version") ?? "";
            if (string.IsNullOrEmpty(info.McVersion))
                throw new Exception("整合包缺少 Minecraft 版本信息");

            var loaders = mc?["modLoaders"] as JsonArray;
            JsonObject? primary = null;

            if (loaders != null)
            {
                foreach (var l in loaders)
                {
                    if (l is not JsonObject lo) continue;
                    if (GetBool(lo, "primary"))
                    {
                        primary = lo;
                        break;
                    }
                }

                primary ??= loaders.OfType<JsonObject>().FirstOrDefault();
            }

            var (loaderType, loaderVersion) =
                ParseCurseForgeLoaderId(GetString(primary, "id") ?? "", info.McVersion);

            info.LoaderType = loaderType;
            info.LoaderVersion = loaderVersion;

            if (root["files"] is JsonArray files)
            {
                foreach (var item in files)
                {
                    if (item is not JsonObject f) continue;

                    var projectId = GetLong(f, "projectID");
                    var fileId = GetLong(f, "fileID");
                    if (projectId <= 0 || fileId <= 0) continue;

                    info.Files.Add(new ModpackFileEntry
                    {
                        ProjectId = projectId,
                        FileId = fileId,
                        Required = GetBool(f, "required")
                    });
                }
            }

            return info;
        }

        private static (ModLoaderType type, string version) ParseCurseForgeLoaderId(
            string id, string mcVersion)
        {
            if (string.IsNullOrWhiteSpace(id)) return (ModLoaderType.None, "");

            var value = id.Trim();
            var dash = value.IndexOf('-');
            var prefix = (dash > 0 ? value[..dash] : value).ToLowerInvariant();
            var rest = dash > 0 ? value[(dash + 1)..] : "";

            if (string.IsNullOrEmpty(rest)) return (ModLoaderType.None, "");

            switch (prefix)
            {
                case "forge":
                    return (ModLoaderType.Forge, rest);

                case "neoforge":
                    return (ModLoaderType.NeoForge, rest);

                case "fabric":
                    return (ModLoaderType.Fabric, TrimMcSuffix(rest, mcVersion));

                case "quilt":
                    return (ModLoaderType.Quilt, TrimMcSuffix(rest, mcVersion));

                default:
                    return (ModLoaderType.None, "");
            }
        }

        private static string TrimMcSuffix(string value, string mcVersion)
        {
            if (string.IsNullOrEmpty(mcVersion)) return value;

            var suffix = "-" + mcVersion;
            if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return value[..^suffix.Length];

            return value;
        }

        private static DateTime ParseDate(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return DateTime.MinValue;
            return DateTime.TryParse(value, out var parsed) ? parsed : DateTime.MinValue;
        }

        private static void Report(
            Action<ModpackInstallProgress>? onProgress,
            ModpackInstallProgress progress)
        {
            onProgress?.Invoke(new ModpackInstallProgress
            {
                Stage = progress.Stage,
                CurrentFile = progress.CurrentFile,
                Done = progress.Done,
                Total = progress.Total,
                DownloadedBytes = progress.DownloadedBytes
            });
        }

        private static string NormalizeEntry(string value)
        {
            return (value ?? "").Replace('\\', '/').TrimStart('/');
        }

        private static string ReadEntryText(ZipArchiveEntry entry)
        {
            using var stream = entry.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        private static string? GetString(JsonObject? obj, string key)
        {
            return TryGetString(obj?[key]);
        }

        private static string? TryGetString(JsonNode? node)
        {
            if (node == null) return null;

            try { return node.GetValue<string>(); }
            catch
            {
                try { return node.ToString().Trim('"'); }
                catch { return null; }
            }
        }

        private static long GetLong(JsonObject? obj, string key)
        {
            var node = obj?[key];
            if (node == null) return 0;

            try { return node.GetValue<long>(); }
            catch
            {
                return long.TryParse(node.ToString(), out var parsed) ? parsed : 0;
            }
        }

        private static bool GetBool(JsonObject? obj, string key)
        {
            var node = obj?[key];
            if (node == null) return false;

            try { return node.GetValue<bool>(); }
            catch
            {
                return bool.TryParse(node.ToString(), out var parsed) && parsed;
            }
        }
    }
}