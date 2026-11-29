using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NodePulse.Models;

namespace NodePulse.Services
{
    public static class JavaLocator
    {
        public static string FindJavaWithOverride(int requireMajor, string? manualPath, int maxMajor = 0)
        {
            string? rejectedManual = null;

            if (!string.IsNullOrWhiteSpace(manualPath) && File.Exists(manualPath))
            {
                string path = manualPath;

                if (PlatformHelper.IsWindows &&
                    path.EndsWith("java.exe", StringComparison.OrdinalIgnoreCase))
                {
                    var alt = Path.Combine(Path.GetDirectoryName(path)!, "javaw.exe");
                    if (File.Exists(alt)) path = alt;
                }

                if (maxMajor <= 0 || IsPathCompatible(path, requireMajor, maxMajor))
                    return path;

                rejectedManual = path;
            }

            var allJava = JavaInfo.ScanAll();
            var chosen = Pick(allJava, requireMajor, maxMajor);

            if (chosen == null)
            {
                allJava = JavaInfo.ScanAll(forceRefresh: true);
                chosen = Pick(allJava, requireMajor, maxMajor);
            }

            if (chosen != null)
                return chosen.JavaPath;

            var manualNote = rejectedManual is null
                ? ""
                : $"实例设置中指定的 Java 路径（{rejectedManual}）与该版本不兼容。";

            if (allJava.Count == 0)
                throw new Exception("系统中未找到任何 Java 运行时。" + manualNote);

            var highest = allJava.OrderByDescending(j => j.MajorVersion).First();

            if (maxMajor > 0 && highest.MajorVersion > maxMajor)
                throw new Exception(
                    $"该版本需要 Java {requireMajor}（最高兼容 Java {maxMajor}），" +
                    $"但当前系统里最合适的只有 Java {highest.MajorVersion}。" +
                    manualNote +
                    $"请重新下载该版本以自动获取 Java {requireMajor} 运行时，或在实例设置中指定兼容的 Java 路径。");

            throw new Exception(
                $"该版本需要 Java {requireMajor} 或更高版本，但当前系统最高只有 Java {highest.MajorVersion}。" +
                manualNote +
                $"请在实例设置中指定 Java 路径，或重新下载该版本以自动获取 Java {requireMajor} 运行时。");
        }

        private static bool IsPathCompatible(string path, int requireMajor, int maxMajor)
        {
            try
            {
                var info = JavaInfo.Probe(path);
                if (info is null || info.MajorVersion <= 0)
                    return true;

                return info.MajorVersion >= requireMajor && info.MajorVersion <= maxMajor;
            }
            catch { return true; }
        }

        private static JavaInfo? Pick(List<JavaInfo> allJava, int requireMajor, int maxMajor)
            => JavaInfo.PickBest(allJava, requireMajor, maxMajor);
    }
}