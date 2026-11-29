using System;
using System.IO;
using System.Runtime.InteropServices;

namespace NodePulse.Services
{
    public static class PlatformHelper
    {
        public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        public static bool IsLinux => RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
        public static bool IsMacOs => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

        public static string GetJavaExecutableName()
            => IsWindows ? "javaw.exe" : "java";

        public static string ClassPathSeparator => IsWindows ? ";" : ":";

        public static string RulesOsName
            => IsWindows ? "windows" : IsLinux ? "linux" : "osx";

        public static string RulesOsArch
        {
            get
            {
                var arch = RuntimeInformation.OSArchitecture;
                return arch switch
                {
                    Architecture.X64 => "x86_64",
                    Architecture.X86 => "x86",
                    Architecture.Arm64 => "arm64",
                    Architecture.Arm => "arm",
                    _ => "x86_64"
                };
            }
        }

        public static string JavaRuntimePlatformKey
        {
            get
            {
                var arch = RuntimeInformation.OSArchitecture;
                if (IsWindows)
                {
                    return arch switch
                    {
                        Architecture.X64 => "windows-x64",
                        Architecture.X86 => "windows-x86",
                        Architecture.Arm64 => "windows-arm64",
                        _ => "windows-x64"
                    };
                }
                if (IsLinux)
                {
                    return arch switch
                    {
                        Architecture.X64 => "linux",
                        Architecture.X86 => "linux-i386",
                        Architecture.Arm64 => "linux-arm64",
                        _ => "linux"
                    };
                }
                return arch switch
                {
                    Architecture.Arm64 => "mac-os-arm64",
                    _ => "mac-os"
                };
            }
        }

        public static string NativesKey => RulesOsName;

        public static string NativesClassifierPrefix
        {
            get
            {
                if (IsWindows) return "natives-windows";
                if (IsLinux) return "natives-linux";
                return "natives-osx";
            }
        }

        public static string GetNativeLibraryExtension()
        {
            if (IsWindows) return ".dll";
            if (IsLinux) return ".so";
            if (IsMacOs) return ".dylib";
            return string.Empty;
        }

        public static string GetDefaultMinecraftFolder()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (IsWindows)
                return Path.Combine(home, "AppData", "Roaming", ".minecraft");
            return Path.Combine(home, ".minecraft");
        }
    }
}