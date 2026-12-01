using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NodePulse.Helpers;
using NodePulse.Services;

namespace NodePulse.Models
{
    public class JavaInfo
    {
        [JsonPropertyName("javaPath")]
        public string JavaPath { get; set; } = "";

        [JsonPropertyName("majorVersion")]
        public int MajorVersion { get; set; } = 0;

        [JsonPropertyName("fullVersion")]
        public string FullVersion { get; set; } = "";

        [JsonPropertyName("vendor")]
        public string Vendor { get; set; } = "";

        [JsonIgnore]
        public string DisplayText =>
            $"Java {MajorVersion,-2}  ({FullVersion})  -  {JavaPath}";

        [JsonIgnore]
        public Version? VersionValue
        {
            get
            {
                var parsed = ParseVersionString(FullVersion);
                if (parsed != null) return parsed;
                return MajorVersion > 0 ? new Version(MajorVersion, 0) : null;
            }
        }

        public static Version? ParseVersionString(string? fullVersion)
        {
            if (string.IsNullOrWhiteSpace(fullVersion)) return null;

            var text = fullVersion.Trim();
            if (text.StartsWith("1.")) text = text.Substring(2);

            var match = Regex.Match(text, @"^(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
            if (!match.Success) return null;

            int Read(int index) =>
                index < match.Groups.Count && match.Groups[index].Success &&
                int.TryParse(match.Groups[index].Value, out var value) ? value : 0;

            return new Version(Read(1), Read(2), Read(3), Read(4));
        }

        private static readonly string[] PreferredFolderFragments =
        {
            @"\.minecraft\runtime",
            @".minecraft/runtime",
            @"\.hmcl\java",
            @".hmcl/java",
            @"atlauncher\runtimes",
            @"atlauncher/runtimes",
            @"modrinthapp\meta\java_versions",
            @"modrinthapp/meta/java_versions",
            @"prismlauncher\java",
            @"prismlauncher/java",
            @"curseforge\minecraft\install\runtime",
            @"curseforge/minecraft/install/runtime",
            @".jdks",
            @".sdkman\candidates\java",
            @".sdkman/candidates/java",
            @".ftba\bin\runtime",
            @".ftba/bin/runtime",
            @"minecraft launcher\runtime",
            @"\runtime\",
            @"/runtime/",
            @"program files\java",
            @"program files/eclipse adoptium",
            @"program files\eclipse adoptium",
            @"program files\amazon corretto",
            @"program files\zulu",
            @"program files\microsoft\jdk",
        };

        public static bool IsPreferredFolder(string? javaPath)
        {
            if (string.IsNullOrWhiteSpace(javaPath)) return false;

            var lower = javaPath.Replace('/', '\\').ToLowerInvariant();
            foreach (var fragment in PreferredFolderFragments)
            {
                var normalized = fragment.Replace('/', '\\');
                if (lower.Contains(normalized, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static string GetCachePath()
            => Path.Combine(PathHelper.DataDirectory, "cache", "java-list.json");

        private static readonly JsonSerializerOptions CacheJsonOpts = new()
        {
            WriteIndented = true
        };

        private static List<JavaInfo>? LoadCache()
        {
            try
            {
                var path = GetCachePath();
                if (!File.Exists(path)) return null;
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<List<JavaInfo>>(json, CacheJsonOpts);
            }
            catch { return null; }
        }

        private static void SaveCache(List<JavaInfo> list)
        {
            try
            {
                var path = GetCachePath();
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var json = JsonSerializer.Serialize(list, CacheJsonOpts);
                File.WriteAllText(path, json);
            }
            catch { }
        }

        public static void ClearCache()
        {
            try
            {
                var path = GetCachePath();
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }

        public static void AppendToCache(JavaInfo info)
        {
            if (info == null) return;
            try
            {
                var list = LoadCache() ?? new List<JavaInfo>();
                if (list.Any(j => string.Equals(j.JavaPath, info.JavaPath,
                        StringComparison.OrdinalIgnoreCase)))
                    return;

                list.Insert(0, info);
                SaveCache(list);
            }
            catch { }
        }

        public static List<JavaInfo> ScanAll(bool forceRefresh = false)
        {
            if (!forceRefresh)
            {
                var cached = LoadCache();
                if (cached != null && cached.Count > 0)
                {
                    var valid = cached
                        .Where(j => !string.IsNullOrEmpty(j.JavaPath)
                                    && File.Exists(j.JavaPath))
                        .ToList();

                    if (valid.Count > 0)
                        return valid;

                }
            }

            var result = ScanAllCore();
            SaveCache(result);
            return result;
        }

        private static List<JavaInfo> ScanAllCore()
        {
            var candidates = new List<(JavaInfo Info, bool HasReparsePoint, bool IsSpecialPath)>();

            var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var probeName = Services.PlatformHelper.IsWindows ? "java.exe" : "java";
            var exeName = Services.PlatformHelper.GetJavaExecutableName();

            void TryAdd(string exePath)
            {
                try
                {
                    if (string.IsNullOrEmpty(exePath)) return;
                    if (!File.Exists(exePath)) return;

                    var dir = Path.GetDirectoryName(exePath);
                    if (string.IsNullOrEmpty(dir)) return;
                    if (!seenDirs.Add(dir)) return;

                    var info = Probe(exePath);
                    if (info is null) return;

                    candidates.Add((info, HasReparsePoint(exePath), IsSpecialPath(dir)));
                }
                catch { }
            }

            void TryAddDir(string binDir)
            {
                try
                {
                    if (string.IsNullOrEmpty(binDir)) return;
                    if (!Directory.Exists(binDir)) return;

                    var javaExe = Path.Combine(binDir, probeName);
                    if (File.Exists(javaExe)) { TryAdd(javaExe); return; }

                    var exe = Path.Combine(binDir, exeName);
                    if (File.Exists(exe)) TryAdd(exe);
                }
                catch { }
            }

            void ScanRuntimeRoot(string runtimeRoot)
            {
                try
                {
                    if (!Directory.Exists(runtimeRoot)) return;
                    foreach (var dir in Directory.GetDirectories(runtimeRoot))
                    {
                        TryAddDir(Path.Combine(dir, "bin"));
                        TryAddDir(Path.Combine(dir, "Contents", "Home", "bin"));
                    }
                }
                catch { }
            }

            void ScanJdkRoot(string root)
            {
                try
                {
                    if (!Directory.Exists(root)) return;

                    TryAddDir(Path.Combine(root, "bin"));
                    TryAddDir(Path.Combine(root, "Contents", "Home", "bin"));

                    foreach (var dir in Directory.GetDirectories(root))
                    {
                        TryAddDir(Path.Combine(dir, "bin"));
                        TryAddDir(Path.Combine(dir, "Contents", "Home", "bin"));

                        try
                        {
                            foreach (var sub in Directory.GetDirectories(dir))
                            {
                                TryAddDir(Path.Combine(sub, "bin"));
                                TryAddDir(Path.Combine(sub, "Contents", "Home", "bin"));

                                try
                                {
                                    foreach (var sub2 in Directory.GetDirectories(sub))
                                    {
                                        TryAddDir(Path.Combine(sub2, "bin"));
                                        TryAddDir(Path.Combine(sub2, "Contents", "Home", "bin"));
                                    }
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            try
            {
                ScanRuntimeRoot(Path.Combine(
                    Services.VersionScanner.MinecraftFolder, "runtime"));

                var appData = Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData);
                var localAppData = Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);

                ScanRuntimeRoot(Path.Combine(appData, ".minecraft", "runtime"));
                ScanRuntimeRoot(Path.Combine(localAppData, ".minecraft", "runtime"));
            }
            catch { }

            try
            {
                var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var dir in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    TryAddDir(dir.Trim());
                }
            }
            catch { }

            try
            {
                var jh = Environment.GetEnvironmentVariable("JAVA_HOME");
                if (!string.IsNullOrEmpty(jh))
                    TryAddDir(Path.Combine(jh, "bin"));

                var jdkHome = Environment.GetEnvironmentVariable("JDK_HOME");
                if (!string.IsNullOrEmpty(jdkHome))
                    TryAddDir(Path.Combine(jdkHome, "bin"));
            }
            catch { }

            var roots = new List<string>();

            string userProfile = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            string appDataDir = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData);
            string localAppDir = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);

            if (Services.PlatformHelper.IsWindows)
            {
                roots.Add(Path.Combine(userProfile, ".jdks"));
                roots.Add(Path.Combine(userProfile, "scoop", "apps"));
                roots.Add(Path.Combine(localAppDir, "Programs"));
                roots.Add(Path.Combine(appDataDir, "Programs"));
                roots.Add(Path.Combine(localAppDir, "Packages"));

                roots.Add(@"C:\Program Files\Java");
                roots.Add(@"C:\Program Files (x86)\Java");
                roots.Add(@"C:\Program Files\Eclipse Adoptium");
                roots.Add(@"C:\Program Files\Microsoft\jdk");
                roots.Add(@"C:\Program Files\Zulu");
                roots.Add(@"C:\Program Files\BellSoft");
                roots.Add(@"C:\Program Files\Amazon Corretto");
                roots.Add(@"C:\Program Files\AdoptOpenJDK");
                roots.Add(@"C:\Program Files\OpenJDK");
                roots.Add(@"C:\Program Files\Semeru");
                roots.Add(@"C:\Program Files\Kona");
                roots.Add(@"C:\Program Files\RedHat");
                roots.Add(@"C:\Program Files\SapMachine");
                roots.Add(@"C:\Program Files\JetBrains");
                roots.Add(@"C:\Program Files\Common Files\Oracle\Java");
                roots.Add(@"C:\Program Files (x86)\Common Files\Oracle\Java");
                roots.Add(@"C:\Program Files\Android\Android Studio\jbr");
                roots.Add(@"D:\Program Files\Java");
                roots.Add(@"D:\Java");
                roots.Add(@"D:\Program Files\Eclipse Adoptium");
                roots.Add(@"E:\Java");
                roots.Add(@"E:\Program Files\Java");
                roots.Add(@"E:\Program Files\Eclipse Adoptium");

                roots.Add(Path.Combine(userProfile, ".hmcl", "java"));
                roots.Add(Path.Combine(userProfile, ".bakaXL", "java"));
                roots.Add(Path.Combine(userProfile, "curseforge", "minecraft", "Install", "runtime"));
                roots.Add(Path.Combine(appDataDir, ".minecraft", "runtime"));
                roots.Add(Path.Combine(appDataDir, "ATLauncher", "runtimes", "minecraft"));
                roots.Add(Path.Combine(appDataDir, "ModrinthApp", "meta", "java_versions"));
                roots.Add(Path.Combine(appDataDir, "PrismLauncher", "java"));
                roots.Add(Path.Combine(localAppDir, ".minecraft", "runtime"));
                roots.Add(Path.Combine(localAppDir, ".ftba", "bin", "runtime"));
                roots.Add(Path.Combine(localAppDir, "Packages",
                    "Microsoft.4297127D64EC6_8wekyb3d8bbwe", "LocalCache", "Local", "runtime"));
                roots.Add(Path.Combine(localAppDir, "Packages",
                    "Microsoft.4297127D64EC6_8wekyb3d8bbwe", "LocalCache", "Local", "runtime",
                    "java-runtime-delta"));

                var programFilesX86 = Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFilesX86);
                var documents = Environment.GetFolderPath(
                    Environment.SpecialFolder.MyDocuments);
                roots.Add(Path.Combine(programFilesX86, "Minecraft Launcher", "runtime"));
                roots.Add(Path.Combine(programFilesX86, "Minecraft", "runtime"));
                roots.Add(Path.Combine(documents, "Curse", "Minecraft", "Install", "runtime"));
            }
            else if (Services.PlatformHelper.IsLinux)
            {
                roots.AddRange(new[]
                {
                    "/usr/lib/jvm",
                    "/usr/java",
                    "/opt/java",
                    "/opt/jdk",
                    "/opt/jre",
                    "/usr/local/java",
                    "/usr/local/jdk",
                    "/usr/local/jre",
                });
                roots.Add(Path.Combine(userProfile, ".sdkman", "candidates", "java"));
                roots.Add(Path.Combine(userProfile, ".jdks"));
            }
            else
            {
                roots.AddRange(new[]
                {
                    "/Library/Java/JavaVirtualMachines",
                    "/System/Library/Java/JavaVirtualMachines",
                    "/opt/homebrew/opt",
                    "/usr/local/opt",
                });
                roots.Add(Path.Combine(userProfile, ".sdkman", "candidates", "java"));
                roots.Add(Path.Combine(userProfile, ".jdks"));
            }

            foreach (var root in roots)
                ScanJdkRoot(root);

            var selected = candidates;

            if (selected.Count > 0)
            {
                if (!selected.All(c => c.HasReparsePoint))
                    selected = selected.Where(c => !c.HasReparsePoint).ToList();

                if (!selected.All(c => c.IsSpecialPath))
                    selected = selected.Where(c => !c.IsSpecialPath).ToList();
            }

            return selected
                .Select(c => c.Info)
                .OrderBy(j => IsPreferredFolder(j.JavaPath) ? 0 : 1)
                .ThenBy(GetPriorityDistance)
                .ThenByDescending(j => j.MajorVersion)
                .ToList();
        }

        public static JavaInfo? Probe(string javaExePath)
        {
            try
            {
                if (!File.Exists(javaExePath)) return null;

                var dir = Path.GetDirectoryName(javaExePath);
                if (dir is null) return null;

                var probeExe = Path.Combine(dir,
                    Services.PlatformHelper.IsWindows ? "java.exe" : "java");
                if (!File.Exists(probeExe))
                    probeExe = javaExePath;

                var psi = new ProcessStartInfo
                {
                    FileName = probeExe,
                    Arguments = "-version",
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var p = Process.Start(psi);
                if (p is null) return null;

                var stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(3000);

                var m = Regex.Match(stderr, @"version\s+""([^""]+)""");
                if (!m.Success) return null;

                var fullVer = m.Groups[1].Value;
                int major = 0;

                if (fullVer.StartsWith("1."))
                {
                    var parts = fullVer.Substring(2).Split('.');
                    if (parts.Length > 0 && int.TryParse(parts[0], out var v8))
                        major = v8;
                }
                else
                {
                    var parts = fullVer.Split('.');
                    if (parts.Length > 0 && int.TryParse(parts[0], out var v))
                        major = v;
                }

                if (major == 0) return null;

                var vendor = "Unknown";
                if (stderr.Contains("OpenJDK")) vendor = "OpenJDK";
                if (stderr.Contains("Adoptium")) vendor = "Adoptium";
                if (stderr.Contains("Zulu")) vendor = "Zulu";
                if (stderr.Contains("Corretto")) vendor = "Corretto";
                if (stderr.Contains("Microsoft")) vendor = "Microsoft";
                if (stderr.Contains("Oracle")) vendor = "Oracle";
                if (stderr.Contains("GraalVM")) vendor = "GraalVM";

                return new JavaInfo
                {
                    JavaPath = javaExePath,
                    MajorVersion = major,
                    FullVersion = fullVer,
                    Vendor = vendor
                };
            }
            catch { return null; }
        }

        private static int GetPriorityDistance(JavaInfo java)
        {
            var version = java.VersionValue;
            return version is null ? int.MaxValue : Math.Abs(version.Major - 21);
        }

        private static bool IsPreferredRuntimePath(string javaPath)
        {
            try
            {
                var runtimeRoot = Path.Combine(
                    Services.VersionScanner.MinecraftFolder, "runtime");
                var full = Path.GetFullPath(javaPath);
                var root = Path.GetFullPath(runtimeRoot);
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool HasReparsePoint(string javaExePath)
        {
            try
            {
                if (IsPreferredRuntimePath(javaExePath)) return false;

                FileSystemInfo? info = new FileInfo(javaExePath);
                while (info is not null && !string.IsNullOrEmpty(info.FullName))
                {
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                        return true;

                    if (info is FileInfo fileInfo)
                        info = fileInfo.Directory;
                    else if (info is DirectoryInfo dirInfo)
                        info = dirInfo.Parent;
                    else
                        break;
                }
            }
            catch { }
            return false;
        }

        private static bool IsSpecialPath(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;

            var lower = folder.ToLowerInvariant();
            return lower.Contains("java8path_target_") ||
                   lower.Contains("javapath_target_") ||
                   lower.Contains("javatmp") ||
                   lower.Contains("system32");
        }

        public static JavaInfo? PickBest(IEnumerable<JavaInfo> all, int needed, int maxMajor = 0)
        {
            try
            {
                if (all is null) return null;

                var list = all as IList<JavaInfo> ?? all.ToList();
                if (list.Count == 0) return null;

                var candidates = list
                    .Where(j => j.MajorVersion >= needed &&
                                (maxMajor <= 0 || j.MajorVersion <= maxMajor))
                    .ToList();

                if (candidates.Count > 0)
                {
                    return candidates
                        .OrderBy(j => IsPreferredFolder(j.JavaPath) ? 0 : 1)
                        .ThenBy(GetPriorityDistance)
                        .ThenByDescending(j => j.MajorVersion)
                        .First();
                }

                if (maxMajor > 0) return null;

                return list.OrderByDescending(j => j.MajorVersion).FirstOrDefault();
            }
            catch { return null; }
        }
    }
}