using System;
using System.IO;

namespace SS.Services;

/// <summary>
/// Carga variables desde un archivo .env (como load_dotenv en Gest).
/// Las variables ya definidas en el entorno tienen prioridad.
/// </summary>
public static class DotEnv
{
    public static void Load()
    {
        var path = FindEnvFile();
        if (path is null) return;

        AiLogger.Write($"Configuración cargada desde {path}");
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var separator = line.IndexOf('=');
            if (separator <= 0) continue;

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim().Trim('"');
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindEnvFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        var cwd = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (cwd is not null)
        {
            var candidate = Path.Combine(cwd.FullName, ".env");
            if (File.Exists(candidate)) return candidate;
            cwd = cwd.Parent;
        }

        return null;
    }
}
