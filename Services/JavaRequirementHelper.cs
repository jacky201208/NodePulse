using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NodePulse.Services
{
    public static class JavaRequirementHelper
    {
        private static readonly Regex VanillaVersionRegex =
            new(@"^(\d+)((?:\.\d+)+)", RegexOptions.Compiled);

        private static readonly Regex VersionTokenRegex =
            new(@"[0-9]+(?:\.[0-9]+)*", RegexOptions.Compiled);

        private static readonly Regex LoaderKeywordRegex =
            new(@"(?:forge|fabric|quilt)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static (int minor, int patch) ParseMc(string v)
        {
            if (string.IsNullOrEmpty(v))
                return (0, 0);

            if (v.StartsWith("1."))
            {
                var s = v.Substring(2);
                var parts = s.Split('.');
                int minor = 0, patch = 0;
                if (parts.Length >= 1 && int.TryParse(parts[0], out var m)) minor = m;
                if (parts.Length >= 2 && int.TryParse(parts[1], out var p)) patch = p;
                return (minor, patch);
            }

            var parts2 = v.Split('.');
            int minor2 = 0, patch2 = 0;
            if (parts2.Length >= 1 && int.TryParse(parts2[0], out var a)) minor2 = a;
            if (parts2.Length >= 2 && int.TryParse(parts2[1], out var b)) patch2 = b;
            return (minor2, patch2);
        }

        public static Version? ParseVersion(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;

            var match = VersionTokenRegex.Match(text);
            if (!match.Success) return null;

            var parts = match.Value.Split('.');
            int Read(int index) =>
                index < parts.Length && int.TryParse(parts[index], out var value) ? value : 0;

            return new Version(Read(0), Read(1), Read(2), Read(3));
        }

        public static Version? ParseVanillaVersion(string? versionId)
        {
            if (string.IsNullOrWhiteSpace(versionId)) return null;

            var text = versionId.Trim();
            var match = VanillaVersionRegex.Match(text);
            if (!match.Success) return null;
            if (match.Length < text.Length && char.IsLetter(text[match.Length])) return null;

            var parts = match.Value.Split('.');
            int Read(int index) =>
                index < parts.Length && int.TryParse(parts[index], out var value) ? value : 0;

            if (parts.Length >= 2 && parts[0] == "1")
                return new Version(Read(1), 0, Read(2));

            var major = Read(0);
            if (major < 2 || major > 99) return null;
            return new Version(major, Read(1), Read(2));
        }

        public static string ParseLoaderVersion(string? versionId)
        {
            if (string.IsNullOrWhiteSpace(versionId)) return "";

            var keyword = LoaderKeywordRegex.Match(versionId);
            if (!keyword.Success) return "";

            var rest = versionId.Substring(keyword.Index + keyword.Length);
            var tokens = VersionTokenRegex.Matches(rest);
            return tokens.Count > 0 ? tokens[tokens.Count - 1].Value : "";
        }

        public static DateTime? ParseReleaseTime(string? releaseTime)
        {
            if (string.IsNullOrWhiteSpace(releaseTime)) return null;

            if (DateTime.TryParse(releaseTime, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var value))
                return value;

            return null;
        }

        public static string DetectLoader(string? versionId, string? mainClass = null,
            string? name = null, string? inheritsFrom = null)
        {
            var combined = $"{versionId} {name} {inheritsFrom}".ToLowerInvariant();

            if (combined.Contains("neoforge")) return "neoforge";
            if (combined.Contains("optifine")) return "optifine";
            if (combined.Contains("quilt")) return "quilt";
            if (combined.Contains("fabric")) return "fabric";
            if (combined.Contains("forge")) return "forge";
            if (combined.Contains("liteloader")) return "liteloader";

            var mc = mainClass ?? "";
            if (mc.StartsWith("net.fabricmc", StringComparison.OrdinalIgnoreCase))
                return "fabric";
            if (mc.StartsWith("org.quiltmc", StringComparison.OrdinalIgnoreCase))
                return "quilt";
            if (mc.StartsWith("cpw.mods", StringComparison.OrdinalIgnoreCase) ||
                mc.Contains("bootstraplauncher", StringComparison.OrdinalIgnoreCase))
                return "forge";

            return "vanilla";
        }

        public static bool IsOptiFine(string? versionId, string? mainClass = null)
        {
            if (versionId != null && versionId.Contains("optifine", StringComparison.OrdinalIgnoreCase))
                return true;
            if (mainClass != null && mainClass.Contains("optifine", StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        public static bool IsForgeFamily(string? loaderOrVersionId)
        {
            if (string.IsNullOrWhiteSpace(loaderOrVersionId))
                return false;

            return loaderOrVersionId.Contains("forge", StringComparison.OrdinalIgnoreCase);
        }

        public static (string mcVersion, string loaderType, string loaderVersion)
            ResolveLoaderInfo(
                string? versionId,
                string? inheritsFrom,
                IEnumerable<string>? libraryNames,
                string? mainClass = null,
                string? minecraftArguments = null)
        {
            var loaderType = "";
            var loaderVersion = "";
            var mcVersion = "";

            var forgeArtifactHit = false;
            var forgeLoaderHit = false;

            if (libraryNames != null)
            {
                foreach (var raw in libraryNames)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;

                    var parts = raw.Split(':');
                    if (parts.Length < 3) continue;

                    var group = parts[0].Trim().ToLowerInvariant();
                    var artifact = parts[1].Trim().ToLowerInvariant();
                    var version = parts[2].Trim();

                    if (group == "net.minecraftforge")
                    {
                        if (artifact == "forge")
                        {
                            loaderType = "forge";
                            var dash = version.IndexOf('-');
                            if (dash > 0)
                            {
                                mcVersion = version[..dash];
                                loaderVersion = version[(dash + 1)..];
                            }
                            else
                            {
                                loaderVersion = version;
                            }
                            forgeArtifactHit = true;
                            break;
                        }

                        if (!forgeLoaderHit &&
                            (artifact == "fmlloader" || artifact == "fml"))
                        {
                            loaderType = "forge";
                            var dash = version.IndexOf('-');
                            if (dash > 0)
                            {
                                if (string.IsNullOrEmpty(mcVersion))
                                    mcVersion = version[..dash];
                                loaderVersion = version[(dash + 1)..];
                            }
                            else
                            {
                                loaderVersion = version;
                            }
                            forgeLoaderHit = true;
                        }
                    }
                    else if (group == "net.neoforged" && artifact == "neoforge" &&
                             string.IsNullOrEmpty(loaderType))
                    {
                        loaderType = "neoforge";
                        loaderVersion = version;
                        if (string.IsNullOrEmpty(mcVersion))
                            mcVersion = NeoVersionToMc(version);
                    }
                    else if (group == "net.fabricmc" && artifact == "fabric-loader" &&
                             string.IsNullOrEmpty(loaderType))
                    {
                        loaderType = "fabric";
                        loaderVersion = version;
                    }
                    else if (group == "org.quiltmc" && artifact == "quilt-loader" &&
                             string.IsNullOrEmpty(loaderType))
                    {
                        loaderType = "quilt";
                        loaderVersion = version;
                    }
                }
            }

            if (!forgeArtifactHit && string.IsNullOrEmpty(loaderType))
            {
                var args = minecraftArguments ?? "";
                var mc = mainClass ?? "";

                if (args.Contains("FMLTweaker", StringComparison.OrdinalIgnoreCase) ||
                    args.Contains("net.minecraftforge", StringComparison.OrdinalIgnoreCase) ||
                    mc.Contains("forge", StringComparison.OrdinalIgnoreCase) ||
                    mc.StartsWith("cpw.mods", StringComparison.OrdinalIgnoreCase) ||
                    mc.Contains("bootstraplauncher", StringComparison.OrdinalIgnoreCase))
                {
                    loaderType = "forge";
                }
            }

            if (string.IsNullOrEmpty(mcVersion))
                mcVersion = ExtractVanillaVersion(inheritsFrom);

            if (string.IsNullOrEmpty(mcVersion))
                mcVersion = ExtractVanillaVersion(versionId);

            return (mcVersion, loaderType, loaderVersion);
        }

        private static string ExtractVanillaVersion(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";

            var value = text.Trim();
            var match = VanillaVersionRegex.Match(value);
            if (!match.Success) return "";
            if (match.Length < value.Length && char.IsLetter(value[match.Length])) return "";

            return match.Value;
        }

        private static string NeoVersionToMc(string version)
        {
            var parts = version.Split('.');
            if (parts.Length < 2) return "";

            if (!int.TryParse(parts[0], out var major) || major < 20 || major > 30)
                return "";
            if (!int.TryParse(parts[1], out var minor) || minor < 0 || minor > 99)
                return "";

            return $"1.{major}.{minor}";
        }

        public static JavaVersionRange GetRequirement(
            string? versionId,
            string? loaderType = null,
            string? loaderVersion = null,
            bool hasOptiFine = false,
            int mojangJavaMajor = 0,
            string? releaseTime = null)
        {
            var range = JavaVersionRange.All;

            void Add(JavaVersionRange constraint)
            {
                var next = range.Intersect(constraint);
                range = next.IsEmpty ? constraint : next;
            }

            var vanilla = ParseVanillaVersion(versionId);
            var time = ParseReleaseTime(releaseTime) ?? new DateTime(1970, 1, 1);
            var loader = string.IsNullOrWhiteSpace(loaderType)
                ? DetectLoader(versionId)
                : loaderType.Trim().ToLowerInvariant();
            var loaderVer = ParseVersion(
                string.IsNullOrWhiteSpace(loaderVersion) ? ParseLoaderVersion(versionId) : loaderVersion);

            if (vanilla != null)
            {
                if (vanilla.CompareTo(new Version(20, 0, 5)) >= 0)
                    Add(JavaVersionRange.AtLeast(new Version(21, 0)));
                else if (vanilla.Major >= 18)
                    Add(JavaVersionRange.AtLeast(new Version(17, 0)));
                else if (vanilla.Major >= 17)
                    Add(JavaVersionRange.AtLeast(new Version(16, 0)));
                else
                    Add(JavaVersionRange.AtLeast(new Version(8, 0)));

                if (vanilla.CompareTo(new Version(5, 2)) <= 0)
                    Add(JavaVersionRange.LessThan(new Version(9, 0)));
            }
            else
            {
                if (time >= new DateTime(2024, 4, 2))
                    Add(JavaVersionRange.AtLeast(new Version(21, 0)));
                else if (time >= new DateTime(2021, 11, 16))
                    Add(JavaVersionRange.AtLeast(new Version(17, 0)));
                else if (time >= new DateTime(2021, 6, 11))
                    Add(JavaVersionRange.AtLeast(new Version(16, 0)));
                else if (time.Year >= 2017)
                    Add(JavaVersionRange.AtLeast(new Version(8, 0)));
                else if (time <= new DateTime(2013, 5, 1) && time.Year >= 2001)
                    Add(JavaVersionRange.LessThan(new Version(9, 0)));
            }

            if (mojangJavaMajor >= 22 || (mojangJavaMajor > 0 && vanilla == null))
                Add(JavaVersionRange.AtLeast(new Version(mojangJavaMajor, 0)));

            if (hasOptiFine && vanilla != null)
            {
                if (vanilla.Major < 7)
                    Add(JavaVersionRange.LessThan(new Version(9, 0)));
                else if (vanilla.Major >= 8 && vanilla.Major < 12)
                    Add(JavaVersionRange.Between(new Version(8, 0), new Version(9, 0)));
                else if (vanilla.Major == 12)
                    Add(JavaVersionRange.LessThan(new Version(9, 0)));
            }

            if (loader == "forge")
            {
                if (vanilla != null &&
                    vanilla.CompareTo(new Version(6, 0, 1)) >= 0 &&
                    vanilla.CompareTo(new Version(7, 0, 2)) <= 0)
                    Add(JavaVersionRange.Between(new Version(7, 0), new Version(8, 0)));
                else if (vanilla != null && vanilla.Major <= 12)
                    Add(JavaVersionRange.LessThan(new Version(9, 0)));
                else if (vanilla != null && vanilla.Major <= 14)
                    Add(JavaVersionRange.Between(new Version(8, 0), new Version(11, 0)));
                else if (vanilla != null && vanilla.Major == 15)
                    Add(JavaVersionRange.Between(new Version(8, 0), new Version(16, 0)));
                else if (InRange(loaderVer, new Version(34, 0, 0), new Version(36, 2, 25)))
                    Add(JavaVersionRange.AtMost(new Version(8, 0, 320)));
                else if (InRange(loaderVer, new Version(36, 2, 26), new Version(36, 999999, 999999)))
                    Add(JavaVersionRange.LessThan(new Version(24, 0)));
                else if (InRange(loaderVer, new Version(37, 0, 0), new Version(37, 0, 79)))
                    Add(JavaVersionRange.LessThan(new Version(17, 0)));
                else if (vanilla != null && vanilla.Major == 18)
                    Add(JavaVersionRange.LessThan(new Version(19, 0)));
                else if (InRange(loaderVer, new Version(45, 0, 21), new Version(45, 0, 65)))
                    Add(JavaVersionRange.LessThan(new Version(20, 0)));
                else if (InRange(loaderVer, new Version(45, 0, 66), new Version(47, 4, 8)))
                    Add(JavaVersionRange.LessThan(new Version(22, 0)));
                else if (vanilla != null && vanilla.Major == 19)
                    Add(JavaVersionRange.LessThan(new Version(22, 0)));
            }
            else if (loader == "neoforge")
            {
                var rawLoaderVersion = string.IsNullOrWhiteSpace(loaderVersion)
                    ? ParseLoaderVersion(versionId)
                    : loaderVersion;
                var isEarlyLoader = loaderVer != null &&
                                    Compare3(loaderVer, new Version(20, 2, 62)) <= 0 &&
                                    !rawLoaderVersion.Contains("25w14craftmine", StringComparison.OrdinalIgnoreCase);

                if ((vanilla != null && Compare3(vanilla, new Version(20, 0, 1)) == 0) || isEarlyLoader)
                    Add(JavaVersionRange.LessThan(new Version(22, 0)));
            }
            else if (loader == "fabric")
            {
                if (vanilla != null)
                {
                    if (vanilla.Major >= 15 && vanilla.Major <= 16)
                        Add(JavaVersionRange.AtLeast(new Version(8, 0)));
                    else if (vanilla.Major >= 18)
                        Add(JavaVersionRange.AtLeast(new Version(17, 0)));
                }

                if (loaderVer != null && Compare3(loaderVer, new Version(0, 17, 0)) < 0)
                    Add(JavaVersionRange.LessThan(new Version(25, 0)));
            }
            else if (loader == "liteloader")
            {
                Add(JavaVersionRange.LessThan(new Version(9, 0)));
            }

            return range;
        }

        public static JavaVersionRange GetRequirementFor(string? versionId, int mojangJavaMajor = 0,
            string? loaderType = null, string? loaderVersion = null, bool hasOptiFine = false,
            string? releaseTime = null)
            => GetRequirement(versionId, loaderType, loaderVersion, hasOptiFine,
                mojangJavaMajor, releaseTime);

        public static int GetMinJavaFor(string? versionId, int mojangJavaMajor = 0)
            => GetRequirementFor(versionId, mojangJavaMajor).MinMajor;

        public static int GetMaxJavaFor(string? versionId, int mojangJavaMajor = 0)
            => GetRequirementFor(versionId, mojangJavaMajor).MaxMajor;

        private static int Compare3(Version left, Version right)
        {
            var result = left.Major.CompareTo(right.Major);
            if (result != 0) return result;
            result = left.Minor.CompareTo(right.Minor);
            if (result != 0) return result;
            return left.Build.CompareTo(right.Build);
        }

        private static bool InRange(Version? value, Version lower, Version upper)
        {
            if (value == null) return false;
            return Compare3(value, lower) >= 0 && Compare3(value, upper) <= 0;
        }

        public static bool IsLegacyVersion(string? mcVersion)
        {
            if (string.IsNullOrWhiteSpace(mcVersion))
                return false;

            var id = mcVersion.Trim().ToLowerInvariant();

            if (id.StartsWith("old_alpha") || id.StartsWith("old_beta")) return true;
            if (id.StartsWith("rd-") || id.StartsWith("inf-") || id.StartsWith("pre-classic")) return true;

            if (id.StartsWith("1."))
            {
                var (minor, _) = ParseMc(id);
                return minor <= 5;
            }

            if (id.StartsWith("0.")) return true;

            if (id.Length > 1 && (id[0] == 'a' || id[0] == 'b' || id[0] == 'c') && char.IsDigit(id[1]))
                return true;

            return false;
        }

        public static int TryGetRequiredJavaFor(string? mcVersion)
        {
            if (string.IsNullOrWhiteSpace(mcVersion))
                return 0;

            if (IsLegacyVersion(mcVersion)) return 8;

            if (!mcVersion.StartsWith("1."))
            {
                var (major, _) = ParseMc(mcVersion);
                if (major <= 0) return 0;
                return major >= 26 ? 25 : 21;
            }

            var (minor, patch) = ParseMc(mcVersion);
            if (minor <= 0) return 8;
            if (minor < 17) return 8;
            if (minor == 17) return 16;
            if (minor >= 18 && minor <= 19) return 17;
            if (minor == 20) return patch >= 5 ? 21 : 17;
            return 21;
        }

        public static int GetRequiredJavaFor(string mcVersion)
        {
            var value = TryGetRequiredJavaFor(mcVersion);
            return value > 0 ? value : 17;
        }
    }
}