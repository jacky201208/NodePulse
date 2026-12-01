using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NodePulse.Models;

namespace NodePulse.Services
{
    public static class VersionScanner
    {
        private static string? _mcFolder;

        public static string MinecraftFolder
        {
            get
            {
                try
                {
                    if (_mcFolder is not null) return _mcFolder;

                    var g = GlobalSettings.Load();
                    _mcFolder = !string.IsNullOrWhiteSpace(g.MinecraftFolder)
                        ? g.MinecraftFolder
                        : DefaultMinecraftFolder;

                    EnsureFolderExists(_mcFolder);
                    return _mcFolder;
                }
                catch
                {
                    _mcFolder = DefaultMinecraftFolder;
                    EnsureFolderExists(_mcFolder);
                    return _mcFolder;
                }
            }
            set { _mcFolder = value; }
        }

        public static string DefaultMinecraftFolder =>
            Path.Combine(NodePulse.Helpers.PathHelper.LauncherDirectory, ".minecraft");

        public static void EnsureFolderExists(string folder)
        {
            try
            {
                if (!Directory.Exists(folder))
                    Directory.CreateDirectory(folder);

                var versions = Path.Combine(folder, "versions");
                if (!Directory.Exists(versions))
                    Directory.CreateDirectory(versions);
            }
            catch { }
        }

        public static void EnsureFolders()
        {
            EnsureFolderExists(MinecraftFolder);
        }

        public static void PrepareDefaultFolderOnStartup()
        {
            try
            {
                var defaultFolder = DefaultMinecraftFolder;
                var launcherDir = NodePulse.Helpers.PathHelper.LauncherDirectory;
                var baseDir = AppContext.BaseDirectory;

                var g = GlobalSettings.Load();

                var extractRoot = string.Empty;
                if (!string.Equals(
                        baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        launcherDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
                {
                    extractRoot = Path.GetDirectoryName(
                        baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                        ?? string.Empty;
                }

                if (!string.IsNullOrEmpty(extractRoot))
                {
                    var changed = g.MinecraftFolders.RemoveAll(p =>
                        NodePulse.Helpers.PathHelper.IsUnder(p, extractRoot)) > 0;

                    foreach (var key in g.MinecraftFolderNames.Keys
                                 .Where(k => NodePulse.Helpers.PathHelper.IsUnder(k, extractRoot))
                                 .ToList())
                    {
                        g.MinecraftFolderNames.Remove(key);
                        changed = true;
                    }

                    if (NodePulse.Helpers.PathHelper.IsUnder(g.MinecraftFolder, extractRoot))
                    {
                        g.MinecraftFolder = "";
                        changed = true;
                    }

                    if (changed) g.Save();
                }

                if (g.MinecraftFolders.RemoveAll(p =>
                        string.Equals(p, defaultFolder, StringComparison.OrdinalIgnoreCase)) > 0)
                    g.Save();

                var stored = g.MinecraftFolder;
                var isFirstRun = !File.Exists(GlobalSettings.GetSettingsPath());
                var useDefault = isFirstRun
                    || string.IsNullOrWhiteSpace(stored)
                    || !Directory.Exists(stored)
                    || string.Equals(stored, defaultFolder, StringComparison.OrdinalIgnoreCase);

                if (useDefault)
                {
                    EnsureFolderExists(defaultFolder);
                    _mcFolder = defaultFolder;

                    if (!string.Equals(stored, defaultFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        g.MinecraftFolder = defaultFolder;
                        g.Save();
                    }
                }
                else
                {
                    _mcFolder = stored;
                }
            }
            catch { }
        }

        public static List<string> GetInstalledVersions()
        {
            var result = new List<string>();
            try
            {
                EnsureFolders();
                var versionsDir = Path.Combine(MinecraftFolder, "versions");
                if (!Directory.Exists(versionsDir)) return result;

                foreach (var dir in Directory.GetDirectories(versionsDir))
                {
                    var name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name)) continue;
                    if (name.StartsWith(".")) continue;

                    var json = Path.Combine(dir, name + ".json");
                    if (!File.Exists(json)) continue;

                    result.Add(name);
                }

                result.Sort();
            }
            catch { }

            return result;
        }

        public static string? FindVanillaDir(string mcFolder, string mcVersion)
        {
            try
            {
                var versionsDir = Path.Combine(mcFolder, "versions");
                if (!Directory.Exists(versionsDir)) return null;

                foreach (var dir in Directory.GetDirectories(versionsDir))
                {
                    var name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name)) continue;
                    if (name.StartsWith(".")) continue;

                    string[] jsons;
                    try { jsons = Directory.GetFiles(dir, "*.json"); }
                    catch { continue; }

                    foreach (var jsonFile in jsons)
                    {
                        try
                        {
                            var text = File.ReadAllText(jsonFile);
                            var root = JsonNode.Parse(text)?.AsObject();
                            if (root == null) continue;

                            var id = root["id"]?.GetValue<string>();
                            if (!string.Equals(id, mcVersion, StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (root["inheritsFrom"] != null) continue;

                            var mainClass = root["mainClass"]?.GetValue<string>() ?? "";
                            if (IsModLoaderMainClass(mainClass)) continue;

                            return name;
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return null;
        }

        private static bool IsModLoaderMainClass(string mainClass)
        {
            if (string.IsNullOrEmpty(mainClass)) return false;

            if (mainClass.StartsWith("net.fabricmc", StringComparison.OrdinalIgnoreCase)) return true;
            if (mainClass.StartsWith("org.quiltmc", StringComparison.OrdinalIgnoreCase)) return true;
            if (mainClass.StartsWith("cpw.mods", StringComparison.OrdinalIgnoreCase)) return true;
            if (mainClass.Contains("bootstraplauncher", StringComparison.OrdinalIgnoreCase)) return true;
            if (mainClass.Contains("optifine", StringComparison.OrdinalIgnoreCase)) return true;

            return false;
        }

        public static void MergeWithVanilla(
            string mcFolder, string targetDir, string targetName, string mcVersion)
        {
            try
            {
                var targetJson = Path.Combine(targetDir, targetName + ".json");

                if (!File.Exists(targetJson))
                {
                    var jsons = Directory.GetFiles(targetDir, "*.json")
                        .OrderByDescending(f => new FileInfo(f).Length)
                        .ToList();

                    if (jsons.Count == 0)
                        throw new Exception($"目标目录里没有任何 JSON：{targetDir}");

                    File.Move(jsons[0], targetJson, overwrite: true);

                    foreach (var f in jsons.Skip(1))
                        try { File.Delete(f); } catch { }
                }
                else
                {
                    foreach (var f in Directory.GetFiles(targetDir, "*.json"))
                    {
                        if (string.Equals(f, targetJson, StringComparison.OrdinalIgnoreCase))
                            continue;
                        try { File.Delete(f); } catch { }
                    }
                }

                var targetText = File.ReadAllText(targetJson);
                var targetRoot = JsonNode.Parse(targetText)?.AsObject();
                if (targetRoot == null)
                    throw new Exception($"JSON 解析失败：{targetJson}");

                var vanillaJsonPath = Path.Combine(
                    mcFolder, "versions", mcVersion, mcVersion + ".json");

                if (File.Exists(vanillaJsonPath))
                {
                    try
                    {
                        var vanillaText = File.ReadAllText(vanillaJsonPath);
                        var vanillaRoot = JsonNode.Parse(vanillaText)?.AsObject();
                        if (vanillaRoot != null)
                            MergeVanillaInto(targetRoot, vanillaRoot);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(
                            $"[VersionScanner] 合并原版 JSON 失败：{ex.Message}");
                    }
                }

                targetRoot.Remove("inheritsFrom");
                targetRoot["id"] = targetName;
                if (targetRoot["type"] == null) targetRoot["type"] = "release";

                File.WriteAllText(targetJson,
                    targetRoot.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                    Encoding.UTF8);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[VersionScanner] 处理版本 JSON 失败：{ex.Message}");
            }

            try
            {
                var vanillaJar = Path.Combine(
                    mcFolder, "versions", mcVersion, mcVersion + ".jar");
                var targetJar = Path.Combine(targetDir, targetName + ".jar");

                if (File.Exists(vanillaJar) && !File.Exists(targetJar))
                    File.Copy(vanillaJar, targetJar, overwrite: false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[VersionScanner] 复制原版 jar 失败：{ex.Message}");
            }
        }

        private static void MergeVanillaInto(JsonObject loader, JsonObject vanilla)
        {
            var mergedLibs = new JsonArray();

            var loaderLibs = loader["libraries"] as JsonArray;
            var vanillaLibs = vanilla["libraries"] as JsonArray;

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (loaderLibs != null)
            {
                foreach (var libNode in loaderLibs)
                {
                    var key = GetLibKey(libNode as JsonObject);
                    if (!string.IsNullOrEmpty(key))
                        seenKeys.Add(key);
                    mergedLibs.Add(libNode?.DeepClone());
                }
            }

            if (vanillaLibs != null)
            {
                foreach (var libNode in vanillaLibs)
                {
                    var key = GetLibKey(libNode as JsonObject);
                    if (!string.IsNullOrEmpty(key) && !seenKeys.Add(key))
                        continue;
                    mergedLibs.Add(libNode?.DeepClone());
                }
            }

            loader["libraries"] = mergedLibs;

            var mergedJvm = new JsonArray();
            var mergedGame = new JsonArray();

            if (vanilla["arguments"] is JsonObject vArgs)
            {
                if (vArgs["jvm"] is JsonArray vJvm)
                    foreach (var a in vJvm) mergedJvm.Add(a?.DeepClone());
                if (vArgs["game"] is JsonArray vGame)
                    foreach (var a in vGame) mergedGame.Add(a?.DeepClone());
            }

            if (loader["arguments"] is JsonObject lArgs)
            {
                if (lArgs["jvm"] is JsonArray lJvm)
                    foreach (var a in lJvm) mergedJvm.Add(a?.DeepClone());
                if (lArgs["game"] is JsonArray lGame)
                    foreach (var a in lGame) mergedGame.Add(a?.DeepClone());
            }

            loader["arguments"] = new JsonObject
            {
                ["jvm"] = mergedJvm,
                ["game"] = mergedGame
            };

            string[] carryFields =
            {
                "assets", "assetIndex", "downloads", "javaVersion",
                "minecraftArguments", "releaseTime", "time"
            };

            foreach (var field in carryFields)
            {
                if (loader[field] == null && vanilla[field] != null)
                    loader[field] = vanilla[field]!.DeepClone();
            }
        }

        private static string GetLibKey(JsonObject? lib)
        {
            if (lib == null) return "";
            var name = lib["name"]?.GetValue<string>();
            if (string.IsNullOrEmpty(name)) return "";

            var atIdx = name.IndexOf('@');
            if (atIdx >= 0) name = name.Substring(0, atIdx);

            var parts = name.Split(':');
            if (parts.Length < 2) return name;

            var group = parts[0];
            var artifact = parts[1];
            var classifier = parts.Length >= 4 ? parts[3] : "";

            return string.IsNullOrEmpty(classifier)
                ? $"{group}:{artifact}"
                : $"{group}:{artifact}:{classifier}";
        }

        public static string? BackupVanillaDir(string mcFolder, string mcVersion)
        {
            var vanillaDir = Path.Combine(mcFolder, "versions", mcVersion);
            if (!Directory.Exists(vanillaDir)) return null;

            var backupName = $".nodepulse-bak-{Guid.NewGuid():N}";
            var backupDir = Path.Combine(mcFolder, "versions", backupName);

            try
            {
                Directory.Move(vanillaDir, backupDir);
                return backupName;
            }
            catch (Exception ex)
            {
                throw new Exception(
                    $"无法备份已有原版目录 {mcVersion}，请关闭占用它的程序后重试。\n" +
                    $"错误：{ex.Message}");
            }
        }

        public static void CleanupAndRestoreVanilla(
            string mcFolder, string mcVersion, string? backupName)
        {
            var vanillaDir = Path.Combine(mcFolder, "versions", mcVersion);

            try
            {
                if (Directory.Exists(vanillaDir))
                    Directory.Delete(vanillaDir, recursive: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[VersionScanner] 清理临时原版目录失败：{ex.Message}");
            }

            if (backupName != null)
            {
                var backupDir = Path.Combine(mcFolder, "versions", backupName);
                if (Directory.Exists(backupDir))
                {
                    try { Directory.Move(backupDir, vanillaDir); }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(
                            $"[VersionScanner] 还原原版目录失败：{ex.Message}。备份留在：{backupDir}");
                    }
                }
            }
        }
    }
}