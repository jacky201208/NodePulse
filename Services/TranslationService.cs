using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NodePulse.Models;

namespace NodePulse.Services;

/// <summary>
/// 离线中文译名服务。
/// 使用内置的 MC 百科译名数据库（WikiEntries.txt），不依赖任何在线翻译接口。
/// </summary>
public static class TranslationService
{
    private static object _loadLock = new();
    private static bool _loaded;
    private static Dictionary<string, string>? _cfNames;
    private static Dictionary<string, string>? _mrNames;
    private static List<WikiRecord>? _records;

    private sealed record WikiRecord(string? CfSlug, string? MrSlug, string ChineseName);

    /// <summary>
    /// 从内置资源加载 MC 百科译名数据库（惰性加载，只加载一次）。
    /// </summary>
    private static void EnsureLoaded()
    {
        if (_loaded) return;
        lock (_loadLock)
        {
            if (_loaded) return;
            _cfNames = new(StringComparer.OrdinalIgnoreCase);
            _mrNames = new(StringComparer.OrdinalIgnoreCase);
            _records = new List<WikiRecord>();

            try
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(
                    new Uri("avares://NodePulse/Assets/Data/WikiEntries.txt"));
                using var reader = new StreamReader(stream);

                var lines = new List<string>();
                while (reader.ReadLine() is { } line)
                    lines.Add(line);

                // 最后一行是 base86 编码的浏览量（每 3 字符一个），与译名无关，跳过。
                if (lines.Count > 0)
                    lines.RemoveAt(lines.Count - 1);

                foreach (var raw in lines)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;

                    foreach (var entryData in raw.Split('¨'))
                    {
                        if (string.IsNullOrWhiteSpace(entryData)) continue;
                        var parts = entryData.Split('|');
                        if (parts.Length == 0) continue;

                        var slugs = parts[0];
                        string? chineseName = parts.Length >= 2 ? parts[^1] : null;
                        if (string.IsNullOrWhiteSpace(chineseName)) continue;

                        string? cfSlug = null;
                        string? mrSlug = null;

                        if (slugs.Contains('@'))
                        {
                            var split = slugs.Split('@');
                            var left = split[0].TrimEnd('@');
                            var right = split.Length >= 2 ? split[1].TrimStart('@') : "";
                            if (left.Length > 0) cfSlug = left;
                            if (right.Length > 0) mrSlug = right;
                            else if (left.Length > 0) mrSlug = left;
                        }
                        else
                        {
                            // 无 @：同一 slug 在 CF 和 MR 上通用
                            if (slugs.Length > 0)
                            {
                                cfSlug = slugs;
                                mrSlug = slugs;
                            }
                        }

                        if (cfSlug != null) _cfNames[cfSlug] = chineseName;
                        if (mrSlug != null) _mrNames[mrSlug] = chineseName;
                        _records.Add(new WikiRecord(cfSlug, mrSlug, chineseName));
                    }
                }
            }
            catch
            {
                // 数据库加载失败则保持空字典，所有查询返回 null（英文原名）
            }

            _loaded = true;
        }
    }

    /// <summary>
    /// 获取项目的离线中文译名。
    /// </summary>
    /// <param name="name">英文原名（兜底）。</param>
    /// <param name="slug">项目 slug（用于精确匹配数据库）。</param>
    /// <param name="isCurseForge">是否为 CurseForge 来源。</param>
    /// <returns>中文译名；数据库未命中时返回 null（调用方应回退英文原名）。</returns>
    public static string? GetChineseName(string? name, string? slug, bool isCurseForge)
    {
        EnsureLoaded();

        if (!string.IsNullOrWhiteSpace(slug))
        {
            var table = isCurseForge ? _cfNames : _mrNames;
            if (table != null && table.TryGetValue(slug.Trim(), out var cn) && !string.IsNullOrWhiteSpace(cn))
                return cn;
        }

        // 用原名（去空格转小写）模糊匹配一次，提升命中率
        if (!string.IsNullOrWhiteSpace(name))
        {
            var key = name.Trim().ToLowerInvariant();
            var any = isCurseForge ? _cfNames : _mrNames;
            if (any != null && any.TryGetValue(key, out var cn) && !string.IsNullOrWhiteSpace(cn))
                return cn;
        }

        return null;
    }

    /// <summary>
    /// 判断文本是否包含中文字符。
    /// </summary>
    public static bool ContainsChinese(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var ch in text)
        {
            if (ch >= '\u4E00' && ch <= '\u9FFF') return true;
        }
        return false;
    }

    /// <summary>
    /// 将中文关键词反查为可用于接口搜索的英文关键词（按匹配度排序）。
    /// 用于支持“搜中文也能搜到模组”。
    /// </summary>
    public static List<string> GetSearchKeywords(string query)
    {
        EnsureLoaded();

        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(query) || _records == null) return result;

        var q = query.Trim();

        var matches = _records
            .Where(r => r.ChineseName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.ChineseName.Equals(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(r => r.ChineseName.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(r => r.ChineseName.Length)
            .Take(10)
            .ToList();

        foreach (var record in matches)
        {
            var english = ExtractEnglishName(record);
            if (!string.IsNullOrWhiteSpace(english) &&
                !result.Contains(english, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(english);
            }
        }

        return result;
    }

    private static string ExtractEnglishName(WikiRecord record)
    {
        // 中文名常形如 "JEI物品管理器 (Just Enough Items)"，优先取括号内的英文名
        var m = System.Text.RegularExpressions.Regex.Match(record.ChineseName, @"\(([^()]+)\)");
        if (m.Success)
        {
            var inner = m.Groups[1].Value.Trim();
            if (inner.Length > 0 && !ContainsChinese(inner)) return inner;
        }

        var slug = record.CfSlug ?? record.MrSlug;
        return slug?.Replace('-', ' ') ?? "";
    }
}