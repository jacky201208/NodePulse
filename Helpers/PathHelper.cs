using System;
using System.IO;

namespace NodePulse.Helpers
{
    public static class PathHelper
    {
        private static string? _launcherDir;

        public static string LauncherDirectory
        {
            get
            {
                if (_launcherDir is not null) return _launcherDir;

                try
                {
                    var exe = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exe))
                    {
                        var dir = Path.GetDirectoryName(exe);
                        if (!string.IsNullOrEmpty(dir))
                        {
                            _launcherDir = dir;
                            return _launcherDir;
                        }
                    }
                }
                catch { }

                var fallback = AppContext.BaseDirectory;
                _launcherDir = fallback.TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.IsNullOrEmpty(_launcherDir))
                    _launcherDir = fallback;
                return _launcherDir;
            }
        }

        public static string DataDirectory
        {
            get
            {
                var dir = Path.Combine(LauncherDirectory, ".NodePulse");
                EnsureCreated(dir);
                return dir;
            }
        }

        public static string LogsDirectory
        {
            get
            {
                var dir = Path.Combine(DataDirectory, "logs");
                EnsureCreated(dir);
                return dir;
            }
        }

        public static void EnsureCreated(string dir)
        {
            try
            {
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
            }
            catch { }
        }

        public static bool IsUnder(string? path, string? root)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(root))
                return false;

            var p = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var r = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (r.Length == 0 || p.Length == 0) return false;
            if (!p.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
            if (p.Length == r.Length) return true;

            var sep = p[r.Length];
            return sep == Path.DirectorySeparatorChar || sep == Path.AltDirectorySeparatorChar;
        }
    }
}