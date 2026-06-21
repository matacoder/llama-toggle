using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace LlamaToggle
{
    // Drives the Windows service through nssm.exe. One process call per operation.
    static class NssmManager
    {
        // Quote a token if it contains a space or is empty; escape inner quotes.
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

        // Returns exit code (-1 on exception). Captured output via out param.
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
                    output = so + se;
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

        // Full (re)install of the service for a profile. Idempotent via RemoveIfExists.
        // The model is passed explicitly as a local file (-m), so llama-server never
        // touches the network at runtime.
        public static void Install(Profile p, string serverExe, string modelPath, string mmprojPath)
        {
            RemoveIfExists(p.ServiceName);
            Run("install", p.ServiceName, serverExe, p.BuildLlamaArgs(modelPath, mmprojPath));
            SetAll(p, serverExe);
        }

        // All nssm settings: working dir, auto-start, crash restart, logging + rotation.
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
        }

        public static int Start(string svc) { return Run("start", svc); }
        public static int Stop(string svc)  { return Run("stop", svc); }
    }
}
