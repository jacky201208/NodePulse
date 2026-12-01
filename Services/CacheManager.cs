using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NodePulse.Helpers;

namespace NodePulse.Services
{
    public static class CacheManager
    {
        private static readonly object _lock = new();

        public static string GetCacheDir()
            => Path.Combine(PathHelper.DataDirectory, "cache");

        public static string GetCategoryDir(string category)
        {
            var dir = Path.Combine(GetCacheDir(), category);
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        public static string GetFilePath(string category, string key, string extension = ".bin")
        {
            if (string.IsNullOrEmpty(extension)) extension = ".bin";
            if (!extension.StartsWith(".")) extension = "." + extension;

            string hash = Sha1Hex(key);
            return Path.Combine(GetCategoryDir(category), hash + extension);
        }

        public static byte[]? Read(
            string category, string key,
            string extension = ".bin",
            TimeSpan? ttl = null)
        {
            try
            {
                var path = GetFilePath(category, key, extension);
                if (!File.Exists(path)) return null;

                if (ttl.HasValue)
                {
                    var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(path);
                    if (age > ttl.Value) return null;
                }

                return File.ReadAllBytes(path);
            }
            catch { return null; }
        }

        public static void Write(
            string category, string key, byte[] data,
            string extension = ".bin")
        {
            if (data == null || data.Length == 0) return;

            try
            {
                var path = GetFilePath(category, key, extension);
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var tempPath = path + ".tmp";
                File.WriteAllBytes(tempPath, data);

                if (File.Exists(path))
                {
                    try { File.Delete(path); } catch { }
                }
                File.Move(tempPath, path);
            }
            catch { }
        }

        public static bool Exists(
            string category, string key,
            string extension = ".bin",
            TimeSpan? ttl = null)
        {
            try
            {
                var path = GetFilePath(category, key, extension);
                if (!File.Exists(path)) return false;

                if (ttl.HasValue)
                {
                    var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(path);
                    if (age > ttl.Value) return false;
                }

                return true;
            }
            catch { return false; }
        }

        public static void Clear(string category)
        {
            try
            {
                var dir = Path.Combine(GetCacheDir(), category);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { }
        }

        public static void ClearAll()
        {
            try
            {
                var dir = GetCacheDir();
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { }
        }

        public static long GetTotalSize()
        {
            try
            {
                var dir = GetCacheDir();
                if (!Directory.Exists(dir)) return 0;

                long total = 0;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
                return total;
            }
            catch { return 0; }
        }

        private static string Sha1Hex(string input)
        {
            using var sha = SHA1.Create();
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (var b in bytes)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }
}