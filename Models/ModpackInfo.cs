using System.Collections.Generic;
using System.IO;

namespace NodePulse.Models
{
    public class ModpackFileEntry
    {
        public string Path { get; set; } = "";
        public string Url { get; set; } = "";
        public long Size { get; set; }
        public bool Required { get; set; } = true;
        public long ProjectId { get; set; }
        public long FileId { get; set; }

        public string FileName =>
            string.IsNullOrEmpty(Path) ? "" : System.IO.Path.GetFileName(Path);
    }

    public class ModpackInfo
    {
        public string Source { get; set; } = "modrinth";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "";
        public string Author { get; set; } = "";
        public string Summary { get; set; } = "";
        public string McVersion { get; set; } = "";
        public ModLoaderType LoaderType { get; set; } = ModLoaderType.None;
        public string LoaderVersion { get; set; } = "";
        public string OverridesPrefix { get; set; } = "overrides";
        public string RootPrefix { get; set; } = "";
        public string FilePath { get; set; } = "";

        public List<ModpackFileEntry> Files { get; } = new();
    }

    public class ModpackInstallProgress
    {
        public string Stage { get; set; } = "";
        public string CurrentFile { get; set; } = "";
        public int Done { get; set; }
        public int Total { get; set; }
        public long DownloadedBytes { get; set; }
    }

    public class ModpackInstallResult
    {
        public int TotalFiles { get; set; }
        public int SkippedFiles { get; set; }
        public int OverrideFiles { get; set; }
        public List<string> FailedFiles { get; } = new();
    }
}