using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System;
using System.Collections.Generic;
using System.IO;

namespace NodePulse.Services
{
    public static class BuiltInSkinService
    {
        public const string PathPrefix = "builtin:";

        private static readonly string[] _names =
        {
            "Steve", "Alex", "Ari", "Efe", "Kai",
            "Makena", "Noor", "Sunny", "Zuri"
        };

        public static IReadOnlyList<string> Names => _names;

        public static string ToPath(string name) => PathPrefix + name;

        public static bool TryGetName(string? path, out string name)
        {
            name = "";
            if (string.IsNullOrEmpty(path) ||
                !path.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            name = path.Substring(PathPrefix.Length).Trim();
            return name.Length > 0;
        }

        public static string DisplayName(string name)
        {
            return name switch
            {
                "Steve" => "史蒂夫 Steve",
                "Alex" => "艾利克斯 Alex",
                _ => name
            };
        }

        public static byte[]? ReadBytes(string name)
        {
            try
            {
                var assemblyName = System.Reflection.Assembly
                    .GetExecutingAssembly().GetName().Name ?? "NodePulse";

                var uri = new Uri($"avares://{assemblyName}/Assets/Skins/{name}.png");

                if (AssetLoader.Exists(uri))
                {
                    using var stream = AssetLoader.Open(uri);
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }

                var diskPath = Path.Combine(AppContext.BaseDirectory,
                    "Assets", "Skins", name + ".png");
                if (File.Exists(diskPath))
                    return File.ReadAllBytes(diskPath);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[BuiltInSkinService] 加载 {name} 失败: {ex.Message}");
            }

            return null;
        }

        public static Bitmap? LoadBitmap(string name)
        {
            var bytes = ReadBytes(name);
            if (bytes == null) return null;

            try
            {
                using var ms = new MemoryStream(bytes);
                return new Bitmap(ms);
            }
            catch
            {
                return null;
            }
        }
    }
}