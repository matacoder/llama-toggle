using System;
using System.IO;

namespace LlamaToggle
{
    // Portable layout: everything lives next to the executable, so the whole
    // folder can be moved and re-provisioned in place. There are no hardcoded
    // absolute paths — all directories derive from BaseDir (the exe folder).
    //
    // Per-model settings (service name, port, VRAM, context, args) live in the
    // active Profile, not here.
    static class Config
    {
        // Folder containing the running executable.
        public static string BaseDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
        }

        public static string LlamaDir  { get { return Path.Combine(BaseDir, "llama"); } }
        public static string NssmDir   { get { return Path.Combine(BaseDir, "nssm"); } }
        public static string NssmExe   { get { return Path.Combine(NssmDir, @"nssm-2.24\win64\nssm.exe"); } }
        public static string ModelsDir { get { return Path.Combine(BaseDir, "models"); } }
        public static string ProfilesJson { get { return Path.Combine(BaseDir, "profiles.json"); } }

        public const string TaskName        = "LlamaToggle-Autostart";
        public const int    StartTimeoutSec = 120;   // wait for /health after start
        public const int    StopTimeoutSec  = 30;

        public const string GithubLatest = "https://api.github.com/repos/ggml-org/llama.cpp/releases/latest";
        public const string NssmUrl      = "https://nssm.cc/release/nssm-2.24.zip";
        public const string UserAgent    = "LlamaToggle/2.0";

        public static string LogPath(string serviceName)
        {
            return Path.Combine(BaseDir, serviceName + ".log");
        }

        // Recursively locate llama-server.exe under LlamaDir (after extraction it
        // may sit at the archive root or in a subfolder). Returns null if absent.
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
}
