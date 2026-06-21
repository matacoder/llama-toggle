using System;
using System.Diagnostics;
using System.IO;
using System.Text;

// Управление Windows-сервисом через nssm.exe. Каждая операция — отдельный вызов.
static class NssmManager
{
    // Кавычим токен, если есть пробел/пусто; экранируем внутренние кавычки.
    public static string Quote(string s)
    {
        if (s == null) s = "";
        if (s.Length == 0 || s.IndexOf(' ') >= 0)
            return "\"" + s.Replace("\"", "\\\"") + "\"";
        return s;
    }

    static string Join(string[] args)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < args.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(Quote(args[i]));
        }
        return sb.ToString();
    }

    // Возвращает exit code (-1 при исключении). out-параметры — захваченный вывод.
    public static int Run(string[] args, out string output)
    {
        output = "";
        try
        {
            var psi = new ProcessStartInfo(Config.NssmExe, Join(args));
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string so = p.StandardOutput.ReadToEnd();
                string se = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                output = (so + se);
                return p.ExitCode;
            }
        }
        catch (Exception ex) { output = ex.Message; return -1; }
    }

    public static int Run(params string[] args) { string _; return Run(args, out _); }

    public static void RemoveIfExists(string svc)
    {
        if (!ServiceOps.ServiceExists(svc)) return;
        Run("stop", svc);
        Run("remove", svc, "confirm");
    }

    // Полная установка сервиса под профиль (idempotent через RemoveIfExists).
    public static void Install(Profile p, string serverExe)
    {
        RemoveIfExists(p.ServiceName);
        Run("install", p.ServiceName, serverExe, p.BuildLlamaArgs());
        SetAll(p, serverExe);
    }

    // Все nssm set: каталог, автозапуск, рестарт при краше, логи+ротация, env-кэш.
    public static void SetAll(Profile p, string serverExe)
    {
        string svc = p.ServiceName;
        string dir = Path.GetDirectoryName(serverExe);
        string log = Config.LogPath(svc);

        Run("set", svc, "AppDirectory", dir);
        Run("set", svc, "Start", "SERVICE_AUTO_START");
        Run("set", svc, "AppExit", "Default", "Restart");
        Run("set", svc, "AppRestartDelay", "5000");
        Run("set", svc, "AppStdout", log);
        Run("set", svc, "AppStderr", log);
        Run("set", svc, "AppStdoutCreationDisposition", "2");
        Run("set", svc, "AppStderrCreationDisposition", "2");
        Run("set", svc, "AppRotateFiles", "1");
        Run("set", svc, "AppRotateOnline", "1");
        Run("set", svc, "AppRotateBytes", "10485760");
        Run("set", svc, "DisplayName", string.IsNullOrEmpty(p.DisplayName) ? svc : p.DisplayName);
        // Модели в видимую папку, а не в профиль SYSTEM.
        Run("set", svc, "AppEnvironmentExtra",
            "LLAMA_CACHE=" + Config.ModelsDir, "HF_HOME=" + Config.ModelsDir);
    }

    public static int Start(string svc) { return Run("start", svc); }
    public static int Stop(string svc)  { return Run("stop", svc); }
}
