using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace NodePulse.Models
{

    public class CfSearchResponse
    {
        [JsonPropertyName("data")]
        public List<CfSearchHit> Data { get; set; } = new();

        [JsonPropertyName("pagination")]
        public CfPagination? Pagination { get; set; }
    }

    public class CfSearchHit
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("summary")]
        public string Summary { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("authors")]
        public List<CfAuthor> Authors { get; set; } = new();

        [JsonPropertyName("logo")]
        public CfAttachment? Logo { get; set; }

        [JsonPropertyName("downloadCount")]
        public long DownloadCount { get; set; }

        [JsonPropertyName("dateModified")]
        public string DateModified { get; set; } = "";

        [JsonPropertyName("categories")]
        public List<CfCategory> Categories { get; set; } = new();

        [JsonPropertyName("latestFiles")]
        public List<CfLatestFile> LatestFiles { get; set; } = new();

        [JsonPropertyName("gamePopularityRank")]
        public long GamePopularityRank { get; set; }
    }

    public class CfModDetailResponse
    {
        [JsonPropertyName("data")]
        public CfModDetail? Data { get; set; }
    }

    public class CfDescriptionResponse
    {
        [JsonPropertyName("data")]
        public string Data { get; set; } = "";
    }

    public class CfModDetail
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("summary")]
        public string Summary { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("authors")]
        public List<CfAuthor> Authors { get; set; } = new();

        [JsonPropertyName("logo")]
        public CfAttachment? Logo { get; set; }

        [JsonPropertyName("downloadCount")]
        public long DownloadCount { get; set; }

        [JsonPropertyName("dateCreated")]
        public string DateCreated { get; set; } = "";

        [JsonPropertyName("dateModified")]
        public string DateModified { get; set; } = "";

        [JsonPropertyName("categories")]
        public List<CfCategory> Categories { get; set; } = new();

        [JsonPropertyName("links")]
        public CfLinks? Links { get; set; }

        [JsonPropertyName("screenshots")]
        public List<CfAttachment> Screenshots { get; set; } = new();
    }

    public class CfFilesResponse
    {
        [JsonPropertyName("data")]
        public List<CfFile> Data { get; set; } = new();

        [JsonPropertyName("pagination")]
        public CfPagination? Pagination { get; set; }
    }

    public class CfFileResponse
    {
        [JsonPropertyName("data")]
        public CfFile? Data { get; set; }
    }

    public class CfFile
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("displayName")]
        public string DisplayName { get; set; } = "";

        [JsonPropertyName("fileName")]
        public string FileName { get; set; } = "";

        [JsonPropertyName("fileLength")]
        public long FileLength { get; set; }

        [JsonPropertyName("downloadUrl")]
        public string? DownloadUrl { get; set; }

        [JsonPropertyName("gameVersions")]
        public List<string> GameVersions { get; set; } = new();

        [JsonPropertyName("releaseType")]
        public int ReleaseType { get; set; }

        [JsonPropertyName("fileDate")]
        public string FileDate { get; set; } = "";

        [JsonPropertyName("modules")]
        public List<CfFileModule> Modules { get; set; } = new();

        [JsonPropertyName("dependencies")]
        public List<CfDependency> Dependencies { get; set; } = new();
    }

    public class CfFileModule
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";
    }

    public class CfDownloadUrlResponse
    {
        [JsonPropertyName("data")]
        public string Data { get; set; } = "";
    }

    public class CfCategoryListResponse
    {
        [JsonPropertyName("data")]
        public List<CfCategoryClass> Data { get; set; } = new();
    }

    public class CfPagination
    {
        [JsonPropertyName("index")]
        public int Index { get; set; }

        [JsonPropertyName("pageSize")]
        public int PageSize { get; set; }

        [JsonPropertyName("resultCount")]
        public int ResultCount { get; set; }

        [JsonPropertyName("totalCount")]
        public int TotalCount { get; set; }
    }

    public class CfAuthor
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("url")]
        public string? Url { get; set; }
    }

    public class CfAttachment
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("thumbnailUrl")]
        public string? ThumbnailUrl { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }
    }

    public class CfCategory
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("classId")]
        public long ClassId { get; set; }

        [JsonPropertyName("isClass")]
        public bool? IsClass { get; set; }

        [JsonPropertyName("gameId")]
        public long GameId { get; set; }
    }

    public class CfCategoryClass
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("slug")]
        public string Slug { get; set; } = "";

        [JsonPropertyName("categories")]
        public List<CfCategory> Categories { get; set; } = new();
    }

    public class CfLatestFile
    {
        [JsonPropertyName("gameVersions")]
        public List<string> GameVersions { get; set; } = new();
    }

    public class CfLinks
    {
        [JsonPropertyName("websiteUrl")]
        public string? WebsiteUrl { get; set; }

        [JsonPropertyName("sourceUrl")]
        public string? SourceUrl { get; set; }

        [JsonPropertyName("issuesUrl")]
        public string? IssuesUrl { get; set; }

        [JsonPropertyName("wikiUrl")]
        public string? WikiUrl { get; set; }
    }

    public class CfDependency
    {
        [JsonPropertyName("modId")]
        public long ModId { get; set; }

        [JsonPropertyName("type")]
        public int Type { get; set; }
    }

    public static class CurseForgeConverter
    {
        public static ModrinthSearchHit ToSearchHit(CfSearchHit cf)
        {
            return new ModrinthSearchHit
            {
                ProjectId = cf.Id.ToString(),
                Slug = cf.Slug,
                Title = cf.Name,
                Description = cf.Summary ?? "",
                Author = cf.Authors.FirstOrDefault()?.Name ?? "",
                IconUrl = cf.Logo?.ThumbnailUrl ?? cf.Logo?.Url,
                Downloads = cf.DownloadCount,
                Follows = 0,
                Categories = cf.Categories.Select(c => c.Name).ToList(),
                Loaders = new(),
                ProjectType = "mod",
                LatestVersion = "",
                IconBitmap = null,
                SourceTag = "CF"
            };
        }

        public static ModrinthProject ToProject(CfModDetail cf)
        {
            return new ModrinthProject
            {
                Id = cf.Id.ToString(),
                Slug = cf.Slug,
                Title = cf.Name,
                Description = cf.Summary ?? "",
                Body = cf.Description ?? "",
                IconUrl = cf.Logo?.ThumbnailUrl ?? cf.Logo?.Url,
                Downloads = cf.DownloadCount,
                Followers = 0,
                Categories = cf.Categories.Select(c => c.Name).ToList(),
                Loaders = new(),
                GameVersions = new(),
                ProjectType = "mod",
                Published = cf.DateCreated,
                Updated = cf.DateModified,
                SourceUrl = cf.Links?.SourceUrl,
                IssuesUrl = cf.Links?.IssuesUrl,
                WikiUrl = cf.Links?.WikiUrl,
                DiscordUrl = null,
                IconBitmap = null,
                SourceName = "CurseForge"
            };
        }

        public static ModrinthProject ToProject(ModrinthSearchHit hit)
        {
            return new ModrinthProject
            {
                Id = hit.ProjectId,
                Slug = hit.Slug,
                Title = hit.Title,
                Description = hit.Description ?? "",
                Body = hit.Description ?? "",
                IconUrl = hit.IconUrl,
                Downloads = hit.Downloads,
                Followers = hit.Follows,
                Categories = hit.Categories ?? new(),
                Loaders = hit.Loaders ?? new(),
                GameVersions = new(),
                ProjectType = hit.ProjectType,
                Published = "",
                Updated = "",
                SourceUrl = null,
                IssuesUrl = null,
                WikiUrl = null,
                DiscordUrl = null,
                IconBitmap = null
            };
        }

        public static ModrinthVersion ToVersion(CfFile cf)
        {
            var (loaders, gameVersions) = SplitLoadersAndGameVersions(cf.GameVersions);

            return new ModrinthVersion
            {
                Id = cf.Id.ToString(),
                ProjectId = "",
                Name = cf.DisplayName,
                VersionNumber = cf.DisplayName,
                VersionType = cf.ReleaseType switch { 1 => "release", 2 => "beta", 3 => "alpha", _ => "release" },
                GameVersions = gameVersions,
                Loaders = loaders,
                Downloads = 0,
                DatePublished = cf.FileDate,
                Files = new List<ModrinthFile>
                {
                    new ModrinthFile
                    {
                        Url = cf.DownloadUrl ?? "",
                        Filename = cf.FileName,
                        Size = cf.FileLength,
                        Primary = true
                    }
                },
                Dependencies = new()
            };
        }

        // CF 的 gameVersions 数组把加载器、运行环境与真实游戏版本混在一起
        // （如 ["Client", "Forge", "26.3"]），这里拆开以便按「游戏版本 + 加载器」分组展示
        private static (List<string> Loaders, List<string> GameVersions)
            SplitLoadersAndGameVersions(List<string>? raw)
        {
            var loaders = new List<string>();
            var games = new List<string>();

            if (raw == null) return (loaders, games);

            foreach (var item in raw)
            {
                if (string.IsNullOrWhiteSpace(item)) continue;

                var key = item.Trim().ToLowerInvariant();

                switch (key)
                {
                    case "client":
                    case "server":
                        continue;

                    case "forge":
                    case "fabric":
                    case "neoforge":
                    case "quilt":
                    case "liteloader":
                    case "rift":
                    case "iris":
                    case "optifine":
                    case "cauldron":
                    case "bukkit":
                    case "spigot":
                    case "paper":
                    case "purpur":
                    case "folia":
                    case "datapack":
                        if (!loaders.Contains(key, StringComparer.OrdinalIgnoreCase))
                            loaders.Add(key);
                        continue;
                }

                if (!games.Contains(item, StringComparer.OrdinalIgnoreCase))
                    games.Add(item);
            }

            return (loaders, games);
        }
    }
}