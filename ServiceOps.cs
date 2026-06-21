using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.ServiceProcess;

// Помощники чтения состояния сервиса/GPU/сервера. Без побочных эффектов.
static class ServiceOps
{
    public static bool ServiceExists(string name)
    {
        try
        {
            foreach (var sc in ServiceController.GetServices())
                if (string.Equals(sc.ServiceName, name, StringComparison.OrdinalIgnoreCase))
                    return true;
        }
        catch { }
        return false;
    }

    public static bool IsRunning(string name)
    {
        try
        {
            using (var sc = new ServiceController(name))
                return sc.Status == ServiceControllerStatus.Running
                    || sc.Status == ServiceControllerStatus.StartPending;
        }
        catch { return false; }
    }

    public static int VramMB()
    {
        try
        {
            var psi = new ProcessStartInfo("nvidia-smi",
                "--query-gpu=memory.used --format=csv,noheader,nounits");
            psi.RedirectStandardOutput = true; psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using (var p = Process.Start(psi))
            {
                string outp = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);
                int mb; var first = (outp ?? "").Trim().Split('\n')[0].Trim();
                if (int.TryParse(first, out mb)) return mb;
            }
        }
        catch { }
        return -1;
    }

    public static bool HealthOk(int port)
    {
        try
        {
            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/health");
            req.Timeout = 2500;
            using (var resp = (HttpWebResponse)req.GetResponse())
                return (int)resp.StatusCode == 200;
        }
        catch { return false; }
    }

    // Суммарный размер кэша моделей (байты). Дорого — вызывать редко/кэшировать.
    public static long DirSizeBytes(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return 0;
            long total = 0;
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(f).Length; } catch { }
            }
            return total;
        }
        catch { return 0; }
    }

    public static string HumanSize(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return v.ToString(i >= 3 ? "0.0" : "0") + " " + u[i];
    }
}
