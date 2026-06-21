using System;
using System.IO;

// Пути и константы, общие для всего приложения.
// ВАЖНО: ServiceName/Port/VramTotalMB больше НЕ здесь — они в активном Profile.
static class Config
{
    public const string Root        = @"C:\llm";
    public const string LlamaDir    = @"C:\llm\llama";
    public const string NssmDir     = @"C:\llm\nssm";
    public const string NssmExe     = @"C:\llm\nssm\nssm-2.24\win64\nssm.exe";
    public const string ModelsDir   = @"C:\llm\models";

    public const string TaskName    = "LlamaToggle-Autostart";
    public const int    StartTimeoutSec = 120;   // ждать /health после старта
    public const int    StopTimeoutSec  = 30;

    public const string GithubLatest = "https://api.github.com/repos/ggml-org/llama.cpp/releases/latest";
    public const string NssmUrl      = "https://nssm.cc/release/nssm-2.24.zip";
    public const string UserAgent    = "LlamaToggle/2.0";

    // Папка, где лежит сам exe (туда же кладём profiles.json).
    public static string AppDir
    {
        get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
    }
    public static string ProfilesJson
    {
        get { return Path.Combine(AppDir, "profiles.json"); }
    }

    public static string LogPath(string serviceName)
    {
        return Path.Combine(Root, serviceName + ".log");
    }

    // Рекурсивный поиск llama-server.exe в C:\llm\llama (после распаковки он
    // может лежать как в корне архива, так и в подпапке). null если не найден.
    public static string LlamaServerExe()
    {
        try
        {
            if (!Directory.Exists(LlamaDir)) return null;
            var hits = Directory.GetFiles(LlamaDir, "llama-server.exe", SearchOption.AllDirectories);
            if (hits.Length > 0) return hits[0];
        }
        catch { }
        return null;
    }
}
