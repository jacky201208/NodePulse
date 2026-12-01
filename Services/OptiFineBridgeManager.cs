using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform;

namespace NodePulse.Services
{
    public static class OptiFineBridgeManager
    {
        private static readonly object _lock = new();
        private static string? _cachedLaunchwrapperPath;

        private const string AssetRoot = "avares://NodePulse/Assets/OptiFine";

        public const string LaunchwrapperVersion = "2.3";

        public const string LaunchwrapperFileName = "launchwrapper-of-2.3.jar";

        private const long LaunchwrapperMinSize = 5_000;

        public static async Task<string> EnsureLaunchwrapperAsync(
            CancellationToken ct = default)
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(_cachedLaunchwrapperPath)
                    && File.Exists(_cachedLaunchwrapperPath))
                    return _cachedLaunchwrapperPath;
            }

            string targetDir = GetResourceDir();
            Directory.CreateDirectory(targetDir);

            string targetPath = Path.Combine(targetDir, LaunchwrapperFileName);

            if (File.Exists(targetPath)
                && new FileInfo(targetPath).Length > LaunchwrapperMinSize)
            {
                lock (_lock) { _cachedLaunchwrapperPath = targetPath; }
                return targetPath;
            }

            var uri = new Uri($"{AssetRoot}/{LaunchwrapperFileName}");
            if (!AssetLoader.Exists(uri))
            {
                throw new Exception(
                    $"启动器缺少资源文件：{uri}\n\n" +
                    $"请确认项目里存在 Assets/OptiFine/{LaunchwrapperFileName}，" +
                    $"并且 NodePulse.csproj 里已加入对应的 AvaloniaResource。");
            }

            try
            {
                await using (var src = AssetLoader.Open(uri))
                await using (var dst = new FileStream(
                    targetPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    await src.CopyToAsync(dst, ct);
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"释放 launchwrapper-of 失败：{ex.Message}", ex);
            }

            if (!File.Exists(targetPath)
                || new FileInfo(targetPath).Length < LaunchwrapperMinSize)
                throw new Exception("释放出的 launchwrapper-of 异常（文件过小）");

            lock (_lock) { _cachedLaunchwrapperPath = targetPath; }

            Debug.WriteLine($"[OptiFineBridgeManager] launchwrapper-of 已释放到：{targetPath}");
            return targetPath;
        }

        public static string GetResourceDir()
            => Path.Combine(NodePulse.Helpers.PathHelper.DataDirectory, "optifine");

        public static void ClearCache()
        {
            try
            {
                var dir = GetResourceDir();
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);

                lock (_lock)
                {
                    _cachedLaunchwrapperPath = null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[OptiFineBridgeManager] 清理失败：{ex.Message}");
            }
        }

        [Obsolete("桥接工具已弃用，请使用 EnsureLaunchwrapperAsync")]
        public static Task<string> EnsureBridgeAsync(CancellationToken ct = default)
            => EnsureLaunchwrapperAsync(ct);

        [Obsolete("桥接工具已弃用，请使用 GetResourceDir")]
        public static string GetBridgeDir() => GetResourceDir();
    }
}