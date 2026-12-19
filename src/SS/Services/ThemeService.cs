using System;
using System.IO;
using Avalonia;
using Avalonia.Styling;

namespace SS.Services;

public static class ThemeService
{
    private const string DarkMarker = "dark";
    private const string LightMarker = "light";

    public static bool IsDark { get; private set; }

    public static void Initialize()
    {
        IsDark = LoadPreference();
        Apply();
    }

    public static void Toggle()
    {
        IsDark = !IsDark;
        try
        {
            AppPaths.EnsureCreated();
            File.WriteAllText(AppPaths.ThemeFile, IsDark ? DarkMarker : LightMarker);
        }
        catch
        {
            // Si no se puede persistir, el cambio de tema sigue funcionando en la sesión actual.
        }
        Apply();
    }

    public static void Apply()
    {
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    private static bool LoadPreference()
    {
        try
        {
            if (!File.Exists(AppPaths.ThemeFile)) return false;
            return File.ReadAllText(AppPaths.ThemeFile).Trim()
                .Equals(DarkMarker, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
