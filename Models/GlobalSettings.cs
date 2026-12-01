using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NodePulse.Helpers;

namespace NodePulse.Models
{
    public class GlobalSettings
    {
        [JsonPropertyName("javaPath")]
        public string JavaPath { get; set; } = "";

        [JsonPropertyName("useAutoJava")]
        public bool UseAutoJava { get; set; } = true;

        [JsonPropertyName("maxMemoryMB")]
        public int MaxMemoryMB { get; set; } = 2048;

        [JsonPropertyName("minMemoryMB")]
        public int MinMemoryMB { get; set; } = 512;

        [JsonPropertyName("memoryMode")]
        public string MemoryMode { get; set; } = "auto";

        [JsonPropertyName("useMirror")]
        public bool UseMirror { get; set; } = true;

        [JsonPropertyName("minecraftFolder")]
        public string MinecraftFolder { get; set; } = "";

        [JsonPropertyName("minecraftFolders")]
        public List<string> MinecraftFolders { get; set; } = new();

        [JsonPropertyName("minecraftFolderNames")]
        public Dictionary<string, string> MinecraftFolderNames { get; set; } = new();

        [JsonPropertyName("language")]
        public string Language { get; set; } = "zh_CN";

        [JsonPropertyName("gameLanguage")]
        public string GameLanguage { get; set; } = "zh_CN";

        [JsonPropertyName("lastVersion")]
        public string LastVersion { get; set; } = "";

        [JsonPropertyName("downloadThreadCount")]
        public int DownloadThreadCount { get; set; } = 64;

        [JsonPropertyName("downloadRetryCount")]
        public int DownloadRetryCount { get; set; } = 2;

        [JsonPropertyName("limitDownloadSpeedMB")]
        public int LimitDownloadSpeedMB { get; set; } = 0;

        [JsonPropertyName("theme")]
        public string Theme { get; set; } = "dark";

        [JsonPropertyName("customDownloadSaveDir")]
        public string CustomDownloadSaveDir { get; set; } = "";

        [JsonPropertyName("updateSource")]
        public string UpdateSource { get; set; } = "auto";

        [JsonPropertyName("autoCheckUpdate")]
        public bool AutoCheckUpdate { get; set; } = true;

        [JsonPropertyName("firstRunComplete")]
        public bool FirstRunComplete { get; set; } = false;

        [JsonPropertyName("skipVersion")]
        public string SkipVersion { get; set; } = "";

        [JsonPropertyName("checkFileIntegrity")]
        public bool CheckFileIntegrity { get; set; } = true;

        [JsonPropertyName("autoRepairMissing")]
        public bool AutoRepairMissing { get; set; } = true;

        [JsonPropertyName("minimizeOnLaunch")]
        public bool MinimizeOnLaunch { get; set; } = false;

        [JsonPropertyName("fullscreenLaunch")]
        public bool FullscreenLaunch { get; set; } = false;

        [JsonPropertyName("autoJoinServer")]
        public string AutoJoinServer { get; set; } = "";

        [JsonPropertyName("windowWidth")]
        public double WindowWidth { get; set; } = 1100;

        [JsonPropertyName("windowHeight")]
        public double WindowHeight { get; set; } = 720;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true
        };

        private static bool _migrated;

        public static string GetSettingsPath()
        {
            try
            {
                var target = Path.Combine(PathHelper.DataDirectory, "global-settings.json");
                if (!_migrated)
                {
                    _migrated = true;
                    try
                    {
                        var legacy = Path.Combine(
                            PathHelper.LauncherDirectory, "global-settings.json");
                        if (File.Exists(legacy) && !File.Exists(target))
                            File.Move(legacy, target);
                    }
                    catch { }
                }
                return target;
            }
            catch
            {
                return "global-settings.json";
            }
        }

        public static GlobalSettings Load()
        {
            try
            {
                var path = GetSettingsPath();
                if (!File.Exists(path)) return new GlobalSettings();

                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<GlobalSettings>(json, JsonOpts)
                       ?? new GlobalSettings();
            }
            catch
            {
                return new GlobalSettings();
            }
        }

        public void Save()
        {
            try
            {
                var path = GetSettingsPath();
                var json = JsonSerializer.Serialize(this, JsonOpts);
                File.WriteAllText(path, json);
            }
            catch { }
        }
    }
}