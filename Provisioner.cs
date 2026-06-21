using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Web.Script.Serialization;

namespace LlamaToggle
{
    // Deploys everything from scratch: llama.cpp + cudart, NSSM, service,
    // firewall, start. All long-running work runs on a worker thread (see
    // ProvisionForm); UI updates go through events marshalled with BeginInvoke.
    class Provisioner
    {
        public Action<string> OnLog      = delegate { };
        public Action<string> OnPhase    = delegate { };
        public Action<int>    OnProgress = delegate { };   // 0..100 of current op
        public volatile bool  Cancel;

        void Log(string s)   { OnLog(s); }
        void Phase(string s) { OnPhase(s); OnLog("== " + s + " =="); }
        void Progress(int p) { OnProgress(p); }
        void Throw(string s) { throw new Exception(s); }
        void CheckCancel()   { if (Cancel) throw new Exception("Cancelled by user."); }

        // ---------- Detection ----------
        public static bool LlamaPresent() { return Config.LlamaServerExe() != null; }
        public static bool NssmPresent()  { return File.Exists(Config.NssmExe); }

        // ---------- High-level flows ----------

        // Full provision (first run / Setup-Repair). Idempotent.
        public void Provision(Profile p)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Phase("Preparing folders");
            TryMkdir(Config.LlamaDir); TryMkdir(Config.NssmDir);
            TryMkdir(Config.ModelsDir); TryMkdir(Config.BaseDir);

            EnsureLlama();
            EnsureNssm();
            ApplyServiceAndStart(p);
            Phase("Done");
        }

        // Apply a profile (Apply / switch active). Binaries are fetched only if missing.
        public void ApplyProfile(Profile p)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            EnsureBinaries();
            ApplyServiceAndStart(p);
            Phase("Done");
        }

        void EnsureBinaries()
        {
            TryMkdir(Config.LlamaDir); TryMkdir(Config.NssmDir); TryMkdir(Config.ModelsDir);
            EnsureLlama();
            EnsureNssm();
        }

        void ApplyServiceAndStart(Profile p)
        {
            string server = Config.LlamaServerExe();
            if (server == null) Throw("llama-server.exe not found after install.");

            ModelFiles mf = EnsureModel(p);

            Phase("Configuring service " + p.ServiceName);
            NssmManager.Install(p, server, mf.ModelPath, mf.MmprojPath);
            EnsureFirewall(p);

            Phase("Starting service");
            NssmManager.Start(p.ServiceName);

            bool up = false;
            var deadline = DateTime.UtcNow.AddSeconds(Config.StartTimeoutSec);
            while (DateTime.UtcNow < deadline && !Cancel)
            {
                if (ServiceOps.HealthOk(p.Port)) { up = true; break; }
                System.Threading.Thread.Sleep(1500);
            }
            if (up) Log("Server is responding: http://127.0.0.1:" + p.Port);
            else    Log("Not responding yet — model is still loading. Watch the log: " + Config.LogPath(p.ServiceName));
        }

        // ---------- llama.cpp + cudart ----------
        void EnsureLlama()
        {
            if (LlamaPresent()) { Log("llama.cpp already present — skipping."); return; }

            Phase("Downloading llama.cpp (CUDA 12)");
            var assets = FetchAssets();
            GhAsset main = PickMain(assets);
            if (main.Url == null)
            {
                Log("Main CUDA-12 build not found. Available win assets:");
                foreach (var a in assets) if (a.Name.ToLowerInvariant().Contains("win")) Log("   " + a.Name);
                Throw("Main llama.cpp build (win cuda-12 x64) not found in the latest release.");
            }
            Log("build: " + main.Name);
            string mainZip = Path.Combine(Config.BaseDir, "llama.zip");
            DownloadFile(main.Url, mainZip);
            ExtractZip(mainZip, Config.LlamaDir);

            GhAsset cud = PickCudart(assets);
            if (cud.Url != null)
            {
                Log("cudart: " + cud.Name);
                string cudZip = Path.Combine(Config.BaseDir, "cudart.zip");
                DownloadFile(cud.Url, cudZip);
                ExtractZip(cudZip, Config.LlamaDir);
            }
            else Log("No separate cudart asset — assuming DLLs are in the main build.");

            if (!LlamaPresent()) Throw("llama-server.exe not found after extraction.");
            Log("llama-server: " + Config.LlamaServerExe());
        }

        // ---------- NSSM ----------
        void EnsureNssm()
        {
            if (NssmPresent()) { Log("NSSM already present — skipping."); return; }
            Phase("Downloading NSSM");
            string zip = Path.Combine(Config.BaseDir, "nssm.zip");
            DownloadFile(Config.NssmUrl, zip);
            ExtractZip(zip, Config.NssmDir);
            if (!NssmPresent()) Throw("nssm.exe not found after extraction: " + Config.NssmExe);
        }

        // ---------- Model (downloaded by us, run via -m) ----------
        struct ModelFiles { public string ModelPath; public string MmprojPath; }

        ModelFiles EnsureModel(Profile p)
        {
            ModelFiles mf;
            TryMkdir(Config.ModelsDir);
            mf.ModelPath = FindLocalGguf(p.Quant);
            mf.MmprojPath = FindLocalMmproj();
            if (mf.ModelPath != null)
            {
                Log("model present: " + Path.GetFileName(mf.ModelPath));
                return mf;
            }

            Phase("Resolving model on HuggingFace (" + p.Repo + ")");
            var files = HfFiles(p.Repo);
            string gguf = PickGguf(files, p.Quant);
            if (gguf == null)
                Throw("No .gguf matching quant '" + p.Quant + "' in " + p.Repo);
            string mm = PickMmproj(files);

            Phase("Downloading model: " + FileLeaf(gguf));
            string dest = Path.Combine(Config.ModelsDir, FileLeaf(gguf));
            DownloadFile(ResolveUrl(p.Repo, gguf), dest);
            mf.ModelPath = dest;

            if (mm != null)
            {
                Phase("Downloading vision projector: " + FileLeaf(mm));
                string md = Path.Combine(Config.ModelsDir, FileLeaf(mm));
                DownloadFile(ResolveUrl(p.Repo, mm), md);
                mf.MmprojPath = md;
            }
            return mf;
        }

        static string FileLeaf(string rfilename)
        {
            int i = rfilename.LastIndexOf('/');
            return i >= 0 ? rfilename.Substring(i + 1) : rfilename;
        }
        static string ResolveUrl(string repo, string rfilename)
        {
            return "https://huggingface.co/" + repo + "/resolve/main/" + rfilename;
        }
        static string FindLocalGguf(string quant)
        {
            try
            {
                foreach (var f in Directory.GetFiles(Config.ModelsDir, "*.gguf"))
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (n.Contains("mmproj")) continue;
                    if (string.IsNullOrEmpty(quant) || n.Contains(quant.ToLowerInvariant())) return f;
                }
            }
            catch { }
            return null;
        }
        static string FindLocalMmproj()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Config.ModelsDir, "*.gguf"))
                    if (Path.GetFileName(f).ToLowerInvariant().Contains("mmproj")) return f;
            }
            catch { }
            return null;
        }

        List<string> HfFiles(string repo)
        {
            string json = HttpGetString("https://huggingface.co/api/models/" + repo);
            var ser = new JavaScriptSerializer(); ser.MaxJsonLength = 64 * 1024 * 1024;
            var root = (Dictionary<string, object>)ser.DeserializeObject(json);
            var list = new List<string>();
            if (root.ContainsKey("siblings"))
            {
                foreach (var o in (object[])root["siblings"])
                {
                    var d = (Dictionary<string, object>)o;
                    if (d.ContainsKey("rfilename")) list.Add((string)d["rfilename"]);
                }
            }
            return list;
        }
        static string PickGguf(List<string> files, string quant)
        {
            string q = (quant ?? "").ToLowerInvariant();
            string first = null;
            foreach (var f in files)
            {
                string n = f.ToLowerInvariant();
                if (!n.EndsWith(".gguf") || n.Contains("mmproj")) continue;
                if (q.Length > 0 && !n.Contains(q)) continue;
                if (n.Contains("00001-of-")) return f;   // first shard of a split model
                if (first == null) first = f;
            }
            return first;
        }
        static string PickMmproj(List<string> files)
        {
            string any = null;
            foreach (var f in files)
            {
                string n = f.ToLowerInvariant();
                if (!n.EndsWith(".gguf") || !n.Contains("mmproj")) continue;
                if (n.Contains("bf16") || n.Contains("f16")) return f;
                if (any == null) any = f;
            }
            return any;
        }

        // ---------- GitHub releases ----------
        struct GhAsset { public string Name; public string Url; }

        List<GhAsset> FetchAssets()
        {
            string json = HttpGetString(Config.GithubLatest);
            var ser = new JavaScriptSerializer(); ser.MaxJsonLength = 64 * 1024 * 1024;
            var root = (Dictionary<string, object>)ser.DeserializeObject(json);
            var arr = (object[])root["assets"];
            var list = new List<GhAsset>();
            foreach (var o in arr)
            {
                var d = (Dictionary<string, object>)o;
                GhAsset g; g.Name = (string)d["name"]; g.Url = (string)d["browser_download_url"];
                list.Add(g);
            }
            return list;
        }

        static GhAsset PickMain(List<GhAsset> a)
        {
            foreach (var g in a)
            {
                string n = g.Name.ToLowerInvariant();
                if (n.Contains("win") && n.Contains("cuda-12") && n.Contains("x64")
                    && n.EndsWith(".zip") && !n.Contains("cudart")) return g;
            }
            GhAsset e; e.Name = null; e.Url = null; return e;
        }
        static GhAsset PickCudart(List<GhAsset> a)
        {
            foreach (var g in a)
            {
                string n = g.Name.ToLowerInvariant();
                if (n.Contains("cudart") && n.Contains("cuda-12") && n.EndsWith(".zip")) return g;
            }
            GhAsset e; e.Name = null; e.Url = null; return e;
        }

        // ---------- HTTP ----------
        string HttpGetString(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = Config.UserAgent; req.Timeout = 30000;
            req.Accept = "application/vnd.github+json";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream()))
                return sr.ReadToEnd();
        }

        long HttpContentLength(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "HEAD"; req.UserAgent = Config.UserAgent; req.Timeout = 20000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                    return resp.ContentLength;
            }
            catch { return -1; }
        }

        // Streamed download with progress and cancellation. Size-skips a complete file.
        void DownloadFile(string url, string dest)
        {
            long remote = HttpContentLength(url);
            if (remote > 0 && File.Exists(dest) && new FileInfo(dest).Length == remote)
            {
                Log("already downloaded: " + Path.GetFileName(dest));
                Progress(100); return;
            }

            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = Config.UserAgent; req.Timeout = 30000; req.ReadWriteTimeout = 60000;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    long total = resp.ContentLength;
                    using (var input = resp.GetResponseStream())
                    using (var output = new FileStream(dest, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buf = new byte[131072];
                        long done = 0; int n; int last = -1;
                        while ((n = input.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (Cancel) { output.Close(); SafeDelete(dest); CheckCancel(); }
                            output.Write(buf, 0, n);
                            done += n;
                            if (total > 0)
                            {
                                int pct = (int)(done * 100 / total);
                                if (pct != last) { last = pct; Progress(pct); }
                            }
                        }
                    }
                }
                Log("downloaded: " + Path.GetFileName(dest) + " (" + ServiceOps.HumanSize(new FileInfo(dest).Length) + ")");
            }
            catch
            {
                SafeDelete(dest);
                throw;
            }
        }

        // ---------- ZIP ----------
        void ExtractZip(string zipPath, string destDir)
        {
            Phase("Extracting " + Path.GetFileName(zipPath));
            TryMkdir(destDir);
            string destFull = Path.GetFullPath(destDir).TrimEnd('\\') + "\\";
            using (var arc = ZipFile.OpenRead(zipPath))
            {
                int total = arc.Entries.Count, i = 0, last = -1;
                foreach (var entry in arc.Entries)
                {
                    CheckCancel();
                    i++;
                    if (string.IsNullOrEmpty(entry.Name)) continue; // directory entry
                    string target = Path.GetFullPath(Path.Combine(destDir, entry.FullName));
                    if (!target.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
                        continue; // zip-slip guard
                    string dir = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    entry.ExtractToFile(target, true); // overwrite (available in .NET 4.5)
                    if (total > 0)
                    {
                        int pct = (int)((long)i * 100 / total);
                        if (pct != last) { last = pct; Progress(pct); }
                    }
                }
            }
            Log("extracted to " + destDir);
        }

        // ---------- Firewall (netsh, no PowerShell cmdlet) ----------
        void EnsureFirewall(Profile p)
        {
            Phase("Configuring firewall (LAN + Tailscale)");
            string rule = p.ServiceName + " llama.cpp (LAN+Tailscale)";
            string _;
            RunProc("netsh", "advfirewall firewall delete rule name=\"" + rule + "\"", out _); // ignore code
            int rc = RunProc("netsh",
                "advfirewall firewall add rule name=\"" + rule + "\" dir=in action=allow protocol=TCP" +
                " localport=" + p.Port + " remoteip=LocalSubnet,100.64.0.0/10", out _);
            if (rc != 0) Log("netsh add rule returned " + rc + " (rule may already exist).");
            else Log("firewall rule created: port " + p.Port);
        }

        // ---------- helpers ----------
        static void TryMkdir(string d) { try { Directory.CreateDirectory(d); } catch { } }
        static void SafeDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }

        static int RunProc(string file, string args, out string output)
        {
            output = "";
            try
            {
                var psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                using (var p = Process.Start(psi))
                {
                    output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(20000);
                    return p.ExitCode;
                }
            }
            catch (Exception ex) { output = ex.Message; return -1; }
        }
    }
}
