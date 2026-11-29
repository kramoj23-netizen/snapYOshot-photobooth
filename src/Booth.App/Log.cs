using System.IO;

namespace Booth.App;

/// <summary>Minimal daily log file. Swap for Serilog when the app grows.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _folder;

    public static void Init(string folder)
    {
        Directory.CreateDirectory(folder);
        _folder = folder;
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception ex) => Write("ERROR", $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        if (_folder == null) return;
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} {level} {message}{Environment.NewLine}";
        lock (Gate)
        {
            try { File.AppendAllText(Path.Combine(_folder, $"snapyoshot-{DateTime.Now:yyyy-MM-dd}.log"), line); }
            catch (IOException) { /* never crash the booth over a log line */ }
        }
    }
}
