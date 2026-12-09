using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace NodePulse.Models
{

    public class ModrinthSearchResponse
    {
        [JsonPropertyName("hits")]
        public List<ModrinthSearchHit> Hits { get; set; } = new();

        [JsonPropertyName("offset")]
        public int Offset { get; set; }


        [JsonPropertyName("limit")]
        public int Limit { get; set; }

        [JsonPropertyName("total_hits")]
        public int TotalHits { get; set; }
    }

    public partial class ModrinthSearchHit : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("title")]
        public string Title { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("author")]
        public string Author { get; set; } = "";

        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }

        [JsonPropertyName("follows")]
        public long Follows { get; set; }

        [JsonPropertyName("categories")]
        public List<string> Categories { get; set; } = new();

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = new();

        [JsonPropertyName("project_type")]
        public string ProjectType { get; set; } = "";

        [JsonPropertyName("latest_version")]
        public string? LatestVersion { get; set; }

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private Avalonia.Media.Imaging.Bitmap? _iconBitmap;

        [System.Text.Json.Serialization.JsonIgnore]
        public string? SourceTag { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsFromCF => !string.IsNullOrEmpty(SourceTag) && SourceTag.Contains("CF");

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsFromMR => !string.IsNullOrEmpty(SourceTag) && SourceTag.Contains("MR");

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        private string? _translatedTitle;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(HasTranslatedDescription))]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(DisplayDescription))]
        private string? _translatedDescription;

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasTranslatedTitle => !string.IsNullOrEmpty(TranslatedTitle);

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasTranslatedDescription => !string.IsNullOrEmpty(TranslatedDescription);

        [System.Text.Json.Serialization.JsonIgnore]
        public string DisplayDescription =>
            HasTranslatedDescription ? TranslatedDescription! : Description;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(TitleText))]
        private string? _displayTitle;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(HasSecondaryTitle))]
        private string? _secondaryTitle;

        [System.Text.Json.Serialization.JsonIgnore]
        public string TitleText => string.IsNullOrEmpty(DisplayTitle) ? Title : DisplayTitle!;

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasSecondaryTitle => !string.IsNullOrEmpty(SecondaryTitle);

        public string DownloadsText => FormatNumber(Downloads);
        public string AuthorText => $"作者：{Author}";

        private static string FormatNumber(long n)
        {
            if (n >= 100_000_000) return $"{n / 100_000_000.0:F1}亿";
            if (n >= 10_000) return $"{n / 10_000.0:F1}万";
            if (n >= 1_000) return $"{n / 1_000.0:F1}k";
            return n.ToString();
        }
    }

    public partial class ModrinthProject : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("title")]
        public string Title { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("body")]
        public string Body { get; set; } = "";

        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }

        [JsonPropertyName("followers")]
        public long Followers { get; set; }

        [JsonPropertyName("categories")]
        public List<string> Categories { get; set; } = new();

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = new();

        [JsonPropertyName("game_versions")]
        public List<string> GameVersions { get; set; } = new();

        [JsonPropertyName("project_type")]
        public string ProjectType { get; set; } = "";

        [JsonPropertyName("source_url")]
        public string? SourceUrl { get; set; }

        [JsonPropertyName("issues_url")]
        public string? IssuesUrl { get; set; }

        [JsonPropertyName("wiki_url")]
        public string? WikiUrl { get; set; }

        [JsonPropertyName("discord_url")]
        public string? DiscordUrl { get; set; }

        [JsonPropertyName("published")]
        public string Published { get; set; } = "";

        [JsonPropertyName("updated")]
        public string Updated { get; set; } = "";

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private Avalonia.Media.Imaging.Bitmap? _iconBitmap;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        private string? _translatedTitle;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(HasTranslatedDescription))]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(DisplayDescription))]
        private string? _translatedDescription;

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasTranslatedTitle => !string.IsNullOrEmpty(TranslatedTitle);

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasTranslatedDescription => !string.IsNullOrEmpty(TranslatedDescription);

        [System.Text.Json.Serialization.JsonIgnore]
        public string DisplayDescription =>
            HasTranslatedDescription
                ? TranslatedDescription!
                : !string.IsNullOrWhiteSpace(Description) ? Description : BodyPlainText;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(TitleText))]
        private string? _displayTitle;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(HasSecondaryTitle))]
        private string? _secondaryTitle;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [System.Text.Json.Serialization.JsonIgnore]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(DisplayBodyText))]
        private string? _translatedBody;

        [System.Text.Json.Serialization.JsonIgnore]
        public string TitleText => string.IsNullOrEmpty(DisplayTitle) ? Title : DisplayTitle!;

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasSecondaryTitle => !string.IsNullOrEmpty(SecondaryTitle);

        [System.Text.Json.Serialization.JsonIgnore]
        public string DisplayBodyText =>
            !string.IsNullOrEmpty(TranslatedBody) ? TranslatedBody! : BodyPlainText;

        public string DownloadsText => FormatNumber(Downloads);
        public string FollowersText => FormatNumber(Followers);

        [System.Text.Json.Serialization.JsonIgnore]
        public string SourceName { get; set; } = "Modrinth";

        [System.Text.Json.Serialization.JsonIgnore]
        public bool HasPrimaryCategory => Categories.Count > 0;

        [System.Text.Json.Serialization.JsonIgnore]
        public string PrimaryCategoryText => Categories.Count > 0 ? Categories[0] : "";

        [System.Text.Json.Serialization.JsonIgnore]
        public string LoaderGameText
        {
            get
            {
                var loader = string.Join(" · ",
                    Loaders.Select(NormalizeLoader)
                           .Where(s => s.Length > 0)
                           .Distinct());

                var game = GameVersions.Count > 0 ? MinGameVersion(GameVersions) : "";
                if (game.Length > 0) game += "+";

                return $"{loader} {game}".Trim();
            }
        }

        [System.Text.Json.Serialization.JsonIgnore]
        public string UpdatedText
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Updated)) return "";
                if (!DateTime.TryParse(Updated, out var dt)) return "";

                var local = dt.ToLocalTime();
                var span = DateTime.Now - local;

                if (span.TotalMinutes < 0) return "刚刚";
                if (span.TotalMinutes < 1) return "刚刚";
                if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} 分钟前";
                if (span.TotalHours < 24) return $"{(int)span.TotalHours} 小时前";
                if (span.TotalDays < 30) return $"{(int)span.TotalDays} 天前";
                return local.ToString("yyyy-MM-dd");
            }
        }

        [System.Text.Json.Serialization.JsonIgnore]
        public string PageUrl
        {
            get
            {
                if (SourceName == "CurseForge")
                {
                    return !string.IsNullOrWhiteSpace(Slug)
                        ? $"https://www.curseforge.com/minecraft/mc-mods/{Slug}"
                        : $"https://www.curseforge.com/projects/{Id}";
                }

                var type = string.IsNullOrWhiteSpace(ProjectType) ? "mod" : ProjectType;
                return string.IsNullOrWhiteSpace(Slug)
                    ? $"https://modrinth.com/{type}/{Id}"
                    : $"https://modrinth.com/{type}/{Slug}";
            }
        }

        [System.Text.Json.Serialization.JsonIgnore]
        public string WikiSearchUrl =>
            $"https://search.mcmod.cn/s?key={Uri.EscapeDataString(TitleText)}";

        public void FillMetaFromVersions(IReadOnlyList<ModrinthVersion> versions)
        {
            if (versions.Count == 0) return;

            bool changed = false;

            if (GameVersions.Count == 0)
            {
                var gv = versions.SelectMany(v => v.GameVersions)
                                 .Where(s => !string.IsNullOrWhiteSpace(s))
                                 .Distinct()
                                 .ToList();
                if (gv.Count > 0)
                {
                    GameVersions = gv;
                    changed = true;
                }
            }

            if (Loaders.Count == 0)
            {
                var ld = versions.SelectMany(v => v.Loaders)
                                 .Where(s => !string.IsNullOrWhiteSpace(s))
                                 .Distinct()
                                 .ToList();
                if (ld.Count > 0)
                {
                    Loaders = ld;
                    changed = true;
                }
            }

            if (changed) OnPropertyChanged(nameof(LoaderGameText));
        }

        private static string NormalizeLoader(string loader) => loader.ToLowerInvariant() switch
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
            "" => "",
            _ => char.ToUpperInvariant(loader[0]) + loader.Substring(1)
        };

        private static string MinGameVersion(List<string> versions)
        {
            var ordered = versions
                .Select(v => (raw: v, parts: VersionParts(v)))
                .OrderBy(x => x.parts, VersionPartsComparer.Instance)
                .ToList();

            return ordered.Count > 0 ? ordered[0].raw : "";
        }

        private static List<int> VersionParts(string version)
        {
            var parts = new List<int>();
            foreach (var seg in version.Split('.'))
            {
                int n = 0;
                foreach (var ch in seg)
                {
                    if (ch < '0' || ch > '9') break;
                    n = n * 10 + (ch - '0');
                }
                parts.Add(n);
            }
            return parts;
        }

        private sealed class VersionPartsComparer : IComparer<List<int>>
        {
            public static readonly VersionPartsComparer Instance = new();

            public int Compare(List<int>? x, List<int>? y)
            {
                if (x == null || y == null) return 0;
                int len = Math.Max(x.Count, y.Count);
                for (int i = 0; i < len; i++)
                {
                    int a = i < x.Count ? x[i] : 0;
                    int b = i < y.Count ? y[i] : 0;
                    if (a != b) return a.CompareTo(b);
                }
                return 0;
            }
        }

        public string BodyPlainText
        {
            get
            {
                if (string.IsNullOrEmpty(Body)) return "";
                var text = Body;

                text = System.Text.RegularExpressions.Regex.Replace(
                    text, @"!\[[^\]]*\]\([^)]*\)", "");

                text = System.Text.RegularExpressions.Regex.Replace(
                    text, @"\[([^\]]+)\]\([^)]*\)", "$1");

                text = text.Replace("**", "").Replace("__", "");
                text = System.Text.RegularExpressions.Regex.Replace(
                    text, @"(?<!\*)\*(?!\*)", "");

                text = System.Text.RegularExpressions.Regex.Replace(
                    text, @"^\s*#+\s*", "", System.Text.RegularExpressions.RegexOptions.Multiline);

                text = System.Text.RegularExpressions.Regex.Replace(
                    text, @"<br\s*/?>", "\n",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                text = System.Text.RegularExpressions.Regex.Replace(
                    text, @"</(p|div|li|tr|h[1-6])>", "\n",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                text = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>", "");

                text = System.Net.WebUtility.HtmlDecode(text);

                text = System.Text.RegularExpressions.Regex.Replace(text, @"\n{3,}", "\n\n");

                return text.Trim();
            }
        }

        private static string FormatNumber(long n)
        {
            if (n >= 100_000_000) return $"{n / 100_000_000.0:F1}亿";
            if (n >= 10_000) return $"{n / 10_000.0:F1}万";
            if (n >= 1_000) return $"{n / 1_000.0:F1}k";
            return n.ToString();
        }
    }

    public class ModrinthVersion
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("version_number")]
        public string VersionNumber { get; set; } = "";

        [JsonPropertyName("version_type")]
        public string VersionType { get; set; } = "";

        [JsonPropertyName("game_versions")]
        public List<string> GameVersions { get; set; } = new();

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = new();

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }

        [JsonPropertyName("date_published")]
        public string DatePublished { get; set; } = "";

        [JsonPropertyName("files")]
        public List<ModrinthFile> Files { get; set; } = new();

        [JsonPropertyName("dependencies")]
        public List<ModrinthDependency> Dependencies { get; set; } = new();

        public string VersionTypeText => VersionType switch
        {
            "release" => "正式版",
            "beta" => "Beta",
            "alpha" => "Alpha",
            _ => VersionType
        };

        public string VersionTypeColor => VersionType switch
        {
            "release" => "#4CAF50",
            "beta" => "#FF9800",
            "alpha" => "#F44336",
            _ => "#888888"
        };

        public string LoadersText => Loaders.Count == 0
            ? "—"
            : string.Join(" · ", Loaders.Select(NormalizeLoaderName));

        public string GameVersionsText => GameVersions.Count == 0
            ? "—"
            : string.Join(", ", GameVersions);

        private static string NormalizeLoaderName(string loader)
        {
            if (string.IsNullOrWhiteSpace(loader)) return "";

            return loader.Trim().ToLowerInvariant() switch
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
                "cauldron" => "Cauldron",
                _ => char.ToUpperInvariant(loader.Trim()[0]) + loader.Trim().Substring(1)
            };
        }

        public string PublishedText
        {
            get
            {
                if (DateTime.TryParse(DatePublished, out var dt))
                    return dt.ToLocalTime().ToString("yyyy-MM-dd");
                return DatePublished;
            }
        }

        public ModrinthFile? PrimaryFile =>
            Files.FirstOrDefault(f => f.Primary) ?? Files.FirstOrDefault();
    }

    public class ModrinthFile
    {
        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("filename")]
        public string Filename { get; set; } = "";

        [JsonPropertyName("primary")]
        public bool Primary { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }

        [JsonPropertyName("hashes")]
        public Dictionary<string, string> Hashes { get; set; } = new();

        public string SizeText
        {
            get
            {
                if (Size < 1024) return $"{Size} B";
                if (Size < 1024 * 1024) return $"{Size / 1024.0:F1} KB";
                if (Size < 1024L * 1024 * 1024) return $"{Size / 1024.0 / 1024:F1} MB";
                return $"{Size / 1024.0 / 1024 / 1024:F2} GB";
            }
        }
    }

    public class ModrinthDependency
    {
        [JsonPropertyName("version_id")]
        public string? VersionId { get; set; }

        [JsonPropertyName("project_id")]
        public string? ProjectId { get; set; }

        [JsonPropertyName("dependency_type")]
        public string DependencyType { get; set; } = "";
    }

    public partial class VersionGroup : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        public VersionGroup(string gameVersion, string loader)
        {
            GameVersion = gameVersion;
            Loader = loader;
        }

        public string GameVersion { get; }

        public string Loader { get; }

        public System.Collections.ObjectModel.ObservableCollection<ModrinthVersion> Versions { get; } = new();

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(Arrow))]
        [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(ExpandHint))]
        private bool _isExpanded;

        public string HeaderText => Loader == "通用"
            ? $"{GameVersion}（{Versions.Count} 个版本）"
            : $"{GameVersion} - {Loader}（{Versions.Count} 个版本）";

        public string Arrow => IsExpanded ? "▾" : "▸";

        public string ExpandHint => IsExpanded ? "点击收起" : "点击展开";

        [CommunityToolkit.Mvvm.Input.RelayCommand]
        private void Toggle() => IsExpanded = !IsExpanded;
    }

    public partial class ModDownloadJob : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        public string ModName { get; set; } = "";
        public string FileName { get; set; } = "";
        public string TargetPath { get; set; } = "";

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private double _percent;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private long _downloadedBytes;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private long _totalBytes;

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private string _state = "等待中";

        public string SizeText => TotalBytes > 0
            ? $"{FormatSize(DownloadedBytes)} / {FormatSize(TotalBytes)}"
            : FormatSize(DownloadedBytes);

        partial void OnDownloadedBytesChanged(long value) => OnPropertyChanged(nameof(SizeText));
        partial void OnTotalBytesChanged(long value) => OnPropertyChanged(nameof(SizeText));

        private static string FormatSize(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1024.0 / 1024:F1} MB";
            return $"{bytes / 1024.0 / 1024 / 1024:F2} GB";
        }
    }
}