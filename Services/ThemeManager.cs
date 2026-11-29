using System;
using Avalonia;
using Avalonia.Styling;
using NodePulse.Models;

namespace NodePulse.Services
{
    public static class ThemeManager
    {
        public const string DarkTheme = "dark";
        public const string LightTheme = "light";

        public static event Action<string>? ThemeChanged;

        public static string CurrentTheme { get; private set; } = DarkTheme;

        public static void Apply(string theme)
        {
            if (string.IsNullOrEmpty(theme))
                theme = DarkTheme;

            theme = theme.ToLowerInvariant();
            if (theme != DarkTheme && theme != LightTheme)
                theme = DarkTheme;

            CurrentTheme = theme;

            if (Application.Current != null)
            {
                Application.Current.RequestedThemeVariant = theme == LightTheme
                    ? ThemeVariant.Light
                    : ThemeVariant.Dark;
            }

            ThemeChanged?.Invoke(theme);
        }

        public static void LoadFromSettings()
        {
            try
            {
                var settings = GlobalSettings.Load();
                Apply(settings.Theme);
            }
            catch
            {
                Apply(DarkTheme);
            }
        }

        public static void ApplyAndSave(string theme)
        {
            Apply(theme);

            try
            {
                var settings = GlobalSettings.Load();
                settings.Theme = CurrentTheme;
                settings.Save();
            }
            catch { }
        }

        public static bool IsDark => CurrentTheme == DarkTheme;

        public static bool IsLight => CurrentTheme == LightTheme;
    }
}