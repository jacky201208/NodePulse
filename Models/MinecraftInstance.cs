using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia.Media.Imaging;
using NodePulse.Helpers;
using NodePulse.Services;

namespace NodePulse.Models
{
    public class MinecraftInstance
    {
        public string Name { get; set; } = "";
        public string Id { get; set; } = "";
        public string Type { get; set; } = "";
        public string MainClass { get; set; } = "";

        public int JavaMajor { get; set; } = 8;

        public string InheritsFrom { get; set; } = "";
        public string AssetsIndex { get; set; } = "";
        public string ReleaseTime { get; set; } = "";
        public long TotalSize { get; set; } = 0;

        public int EffectiveJavaMajor { get; set; } = 0;

        public string EffectiveJavaPath { get; set; } = "";

        public bool JavaIsManual { get; set; } = false;

        public int DisplayJavaMajor =>
            EffectiveJavaMajor > 0 ? EffectiveJavaMajor : JavaMajor;

        public bool JavaMissing =>
            EffectiveJavaMajor <= 0 || EffectiveJavaMajor < JavaMajor;

        public string JavaText
        {
            get
            {
                if (JavaMissing)
                {
                    return EffectiveJavaMajor <= 0
                        ? $"缺 Java {JavaMajor}"
                        : $"Java {EffectiveJavaMajor}≠{JavaMajor}";
                }

                return JavaIsManual ? $"Java {EffectiveJavaMajor}*" : $"Java {EffectiveJavaMajor}";
            }
        }

        public string LoaderType { get; set; } = "vanilla";
        public string McVersion { get; set; } = "";
        public string LoaderVersion { get; set; } = "";
        public Bitmap? IconBitmap { get; set; }

        public string VersionText =>
            string.IsNullOrEmpty(McVersion) ? Id : McVersion;

        public const string ImportedMarker = ".nodepulse-imported";

        public bool IsImported { get; set; } = false;

        public double BoxSize => 48;

        public double IconSize => LoaderType switch
        {
            "vanilla" => 36,
            "optifine" => 44,
            "quilt" => 44,
            "forge" => 38,
            _ => 40
        };

        public string DisplayText
        {
            get
            {
                var javaText = JavaText;
                return $"{Name,-24}  [{Type,-8}]  {javaText,-10}  {FormatSize(TotalSize)}";
            }
        }

        private static string GetLogPath()
            => Path.Combine(PathHelper.LogsDirectory, "instance-scan.log");

        private static void Log(string msg)
        {
            try
            {
                File.AppendAllText(GetLogPath(),
                    $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
            }
            catch { }
            Debug.WriteLine($"[Instance] {msg}");
        }

        public static List<MinecraftInstance> ScanAll()
        {
            try { File.WriteAllText(GetLogPath(), ""); } catch { }

            var result = new List<MinecraftInstance>();
            var versionsDir = Path.Combine(
                VersionScanner.MinecraftFolder, "versions");

            Log($"扫描目录：{versionsDir}");

            if (!Directory.Exists(versionsDir))
            {
                Log("目录不存在，返回");
                return result;
            }

            List<JavaInfo> allJava;
            try
            {
                allJava = JavaInfo.ScanAll();
                Log($"已发现 {allJava.Count} 个 Java");
            }
            catch (Exception ex)
            {
                allJava = new List<JavaInfo>();
                Log($"Java 扫描失败：{ex.Message}");
            }

            foreach (var dir in Directory.GetDirectories(versionsDir))
            {
                var name = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(name)) continue;
                if (name.StartsWith(".")) continue;

                string? jsonPath = null;

                var standardJson = Path.Combine(dir, name + ".json");
                if (File.Exists(standardJson))
                {
                    jsonPath = standardJson;
                }
                else
                {
                    try
                    {
                        var candidates = Directory.GetFiles(dir, "*.json");
                        if (candidates.Length > 0)
                        {
                            jsonPath = candidates
                                .OrderByDescending(f =>
                                {
                                    try { return new FileInfo(f).Length; }
                                    catch { return 0L; }
                                })
                                .First();
                            Log($"{name}：标准 JSON 不存在，改用 {Path.GetFileName(jsonPath)}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"{name}：查找 JSON 出错 {ex.Message}");
                    }
                }

                if (jsonPath == null)
                {
                    Log($"{name}：目录里没有 .json，跳过");
                    continue;
                }

                try
                {
                    var text = File.ReadAllText(jsonPath);
                    var root = JsonNode.Parse(text)?.AsObject();
                    if (root == null)
                    {
                        Log($"{name}：JSON 解析失败");
                        continue;
                    }

                    var inheritsFrom = GetString(root, "inheritsFrom") ?? "";

                    var loaderInfo = JavaRequirementHelper.ResolveLoaderInfo(
                        name,
                        inheritsFrom,
                        CollectLibraryNames(root),
                        GetString(root, "mainClass") ?? "",
                        GetString(root, "minecraftArguments") ?? "");

                    var inst = new MinecraftInstance
                    {
                        Name = name,
                        Id = GetString(root, "id") ?? name,
                        Type = GetString(root, "type") ?? "release",
                        MainClass = GetString(root, "mainClass") ?? "",
                        JavaMajor = ResolveJavaMajor(root, name, inheritsFrom, versionsDir),
                        InheritsFrom = inheritsFrom,
                        AssetsIndex = GetString(root, "assets") ?? "",
                        ReleaseTime = GetString(root, "releaseTime") ?? "",
                        TotalSize = GetDirectorySize(dir),
                        IsImported = File.Exists(Path.Combine(dir, ImportedMarker)),
                        McVersion = loaderInfo.mcVersion,
                        LoaderVersion = loaderInfo.loaderVersion
                    };

                    inst.LoaderType = string.IsNullOrEmpty(loaderInfo.loaderType)
                        ? DetectLoaderType(inst)
                        : loaderInfo.loaderType;

                    ComputeEffectiveJava(inst, allJava);

                    result.Add(inst);

                    var javaTag = inst.JavaIsManual ? "(手动)" : "(自动)";
                    Log($"{name}：成功 [{inst.LoaderType}] Java {inst.DisplayJavaMajor} {javaTag}");
                }
                catch (Exception ex)
                {
                    Log($"{name}：解析异常 {ex.GetType().Name}: {ex.Message}");
                }
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            Log($"扫描完成，共 {result.Count} 个实例");
            return result;
        }

        private static void ComputeEffectiveJava(
            MinecraftInstance inst, List<JavaInfo> allJava)
        {
            try
            {
                var s = InstanceSettings.Load(inst.Name);

                if (!s.UseAutoJava && !string.IsNullOrEmpty(s.JavaPath))
                {
                    var match = allJava.FirstOrDefault(j =>
                        string.Equals(j.JavaPath, s.JavaPath,
                            StringComparison.OrdinalIgnoreCase));

                    if (match == null && File.Exists(s.JavaPath))
                    {
                        try { match = JavaInfo.Probe(s.JavaPath); } catch { }
                    }

                    if (match != null)
                    {
                        inst.EffectiveJavaMajor = match.MajorVersion;
                        inst.EffectiveJavaPath = match.JavaPath;
                        inst.JavaIsManual = true;
                        return;
                    }

                }

                var versionId = string.IsNullOrEmpty(inst.Id) ? inst.Name : inst.Id;
                var requirementVersion = string.IsNullOrEmpty(inst.McVersion)
                    ? versionId
                    : inst.McVersion;

                var range = JavaRequirementHelper.GetRequirement(
                    requirementVersion,
                    inst.LoaderType,
                    inst.LoaderVersion,
                    inst.LoaderType == "optifine",
                    inst.JavaMajor,
                    inst.ReleaseTime);

                var minJava = range.MinMajor;
                var maxJava = range.MaxMajor;
                var auto = JavaInfo.PickBest(allJava, minJava, maxJava);
                if (auto != null && auto.MajorVersion >= inst.JavaMajor)
                {
                    inst.EffectiveJavaMajor = auto.MajorVersion;
                    inst.EffectiveJavaPath = auto.JavaPath;
                    inst.JavaIsManual = false;
                }
                else
                {
                    inst.EffectiveJavaMajor = 0;
                    inst.EffectiveJavaPath = "";
                    inst.JavaIsManual = false;
                }
            }
            catch
            {
                inst.EffectiveJavaMajor = 0;
                inst.EffectiveJavaPath = "";
                inst.JavaIsManual = false;
            }
        }

        public void LoadIcon()
        {
            try
            {
                var fileName = LoaderType switch
                {
                    "fabric" => "Fabric.png",
                    "forge" => "Anvil.png",
                    "neoforge" => "NeoForge.png",
                    "quilt" => "CommandBlock.png",
                    "optifine" => "OptiFabric.png",
                    _ => VanillaIconFile()
                };

                var bmp = IconLoader.Load(fileName);
                if (bmp == null)
                    Log($"{Name}：图标 {fileName} 加载失败（返回 null）");

                IconBitmap = bmp;
            }
            catch (Exception ex)
            {
                Log($"{Name}：加载图标异常 {ex.Message}");
                IconBitmap = null;
            }
        }

        private string VanillaIconFile()
        {
            var mcId = InheritsFrom;
            if (string.IsNullOrWhiteSpace(mcId))
                mcId = Id;
            if (string.IsNullOrWhiteSpace(mcId))
                mcId = Name;

            if (VersionInfo.HasAprilFoolsMarker(mcId) ||
                VersionInfo.HasAprilFoolsMarker(Name))
                return "GoldBlock.png";

            if (Type.Equals("old_alpha", StringComparison.OrdinalIgnoreCase) ||
                Type.Equals("old_beta", StringComparison.OrdinalIgnoreCase))
                return "CobbleStone.png";

            if (Type.Equals("release", StringComparison.OrdinalIgnoreCase))
                return "Grass.png";

            return "CommandBlock.png";
        }

        private static string? GetString(JsonObject root, string key)
        {
            try
            {
                var node = root[key];
                if (node == null) return null;
                if (node is JsonValue v && v.TryGetValue<string>(out var s))
                    return s;
                return null;
            }
            catch { return null; }
        }

        private static int GetJavaMajor(JsonObject root)
        {
            try
            {
                var jv = root["javaVersion"];
                if (jv is JsonObject o)
                {
                    var mv = o["majorVersion"];
                    if (mv is JsonValue v && v.TryGetValue<int>(out var i))
                        return i;
                    if (mv is JsonValue v2 && v2.TryGetValue<string>(out var s) &&
                        int.TryParse(s, out var i2))
                        return i2;
                }
            }
            catch { }
            return 0;
        }

        private static int ResolveJavaMajor(
            JsonObject root, string name, string inheritsFrom, string versionsDir)
        {
            var direct = GetJavaMajor(root);
            if (direct > 0) return direct;

            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parent = inheritsFrom;

            while (!string.IsNullOrEmpty(parent) && visited.Add(parent))
            {
                try
                {
                    var parentJson = Path.Combine(versionsDir, parent, parent + ".json");
                    if (!File.Exists(parentJson)) break;

                    var parentRoot = JsonNode.Parse(File.ReadAllText(parentJson))?.AsObject();
                    if (parentRoot is null) break;

                    var parentJava = GetJavaMajor(parentRoot);
                    if (parentJava > 0) return parentJava;

                    parent = GetString(parentRoot, "inheritsFrom") ?? "";
                }
                catch { break; }
            }

            var fromName = JavaRequirementHelper.TryGetRequiredJavaFor(name);
            return fromName > 0 ? fromName : 8;
        }

        private static List<string> CollectLibraryNames(JsonObject root)
        {
            var names = new List<string>();

            try
            {
                if (root["libraries"] is not JsonArray libraries) return names;

                foreach (var item in libraries)
                {
                    if (item is not JsonObject lib) continue;

                    var libName = GetString(lib, "name");
                    if (!string.IsNullOrWhiteSpace(libName))
                        names.Add(libName!);
                }
            }
            catch { }

            return names;
        }

        private static string DetectLoaderType(MinecraftInstance inst)
        {
            var mainClass = inst.MainClass ?? "";
            var combined = $"{inst.Id} {inst.Name} {inst.InheritsFrom}".ToLowerInvariant();

            if (combined.Contains("neoforge")) return "neoforge";
            if (combined.Contains("optifine")) return "optifine";
            if (combined.Contains("quilt")) return "quilt";
            if (combined.Contains("fabric")) return "fabric";
            if (combined.Contains("forge")) return "forge";

            if (mainClass.StartsWith("net.fabricmc", StringComparison.OrdinalIgnoreCase))
                return "fabric";
            if (mainClass.StartsWith("org.quiltmc", StringComparison.OrdinalIgnoreCase))
                return "quilt";
            if (mainClass.StartsWith("cpw.mods", StringComparison.OrdinalIgnoreCase) ||
                mainClass.Contains("bootstraplauncher", StringComparison.OrdinalIgnoreCase))
                return "forge";

            return "vanilla";
        }

        private static long GetDirectorySize(string path)
        {
            try
            {
                return new DirectoryInfo(path).EnumerateFiles("*",
                    SearchOption.AllDirectories).Sum(f => f.Length);
            }
            catch { return 0; }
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