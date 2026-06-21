using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.ServiceProcess;

namespace LlamaToggle
{
    struct GpuStats
    {
        public bool Ok;
        public string Name;
        public int UtilPct;
        public int TempC;
        public double PowerW;
        public int MemUsedMB;
        public int MemTotalMB;
    }

    // Read-only state helpers (service / GPU / server). No side effects.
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

        // One nvidia-smi call returning name + live stats.
        public static GpuStats Gpu()
        {
            GpuStats g = new GpuStats();
            try
            {
                var psi = new ProcessStartInfo("nvidia-smi",
                    "--query-gpu=name,utilization.gpu,temperature.gpu,power.draw,memory.used,memory.total " +
                    "--format=csv,noheader,nounits");
                psi.RedirectStandardOutput = true; psi.UseShellExecute = false; psi.CreateNoWindow = true;
                using (var p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(4000);
                    string line = (outp ?? "").Trim().Split('\n')[0].Trim();
                    var c = line.Split(',');
                    if (c.Length >= 6)
                    {
                        g.Name = c[0].Trim();
                        g.UtilPct = ParseI(c[1]);
                        g.TempC = ParseI(c[2]);
                        g.PowerW = ParseD(c[3]);
                        g.MemUsedMB = ParseI(c[4]);
                        g.MemTotalMB = ParseI(c[5]);
                        g.Ok = true;
                    }
                }
            }
            catch { }
            return g;
        }

        // Legacy convenience: VRAM used in MB (-1 if unavailable).
        public static int VramMB()
        {
            GpuStats g = Gpu();
            return g.Ok ? g.MemUsedMB : -1;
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

        // Generation speed (tok/s) from llama-server /metrics (requires --metrics).
        // Returns the last predicted_tokens_seconds gauge, or -1 if unavailable.
        public static double TokensPerSec(int port)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/metrics");
                req.Timeout = 2000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        if (line.StartsWith("llamacpp:predicted_tokens_seconds"))
                        {
                            int sp = line.LastIndexOf(' ');
                            if (sp > 0) return ParseD(line.Substring(sp + 1));
                        }
                    }
                }
            }
            catch { }
            return -1;
        }

        static int ParseI(string s)
        {
            int v; s = (s ?? "").Trim();
            if (s.Equals("[N/A]", StringComparison.OrdinalIgnoreCase)) return 0;
            return int.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0;
        }
        static double ParseD(string s)
        {
            double v; s = (s ?? "").Trim();
            return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        // Total model-cache size in bytes. Expensive — call rarely / cache it.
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
            return v.ToString(i >= 3 ? "0.0" : "0", CultureInfo.InvariantCulture) + " " + u[i];
        }
    }
}
