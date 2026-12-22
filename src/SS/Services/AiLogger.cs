using System;
using System.IO;

namespace SS.Services;

public static class AiLogger
{
    public static void Write(string message)
    {
        try
        {
            AppPaths.EnsureCreated();
            File.AppendAllText(AppPaths.AiLogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch { }
    }
}
