using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Web.Script.Serialization;

// Разворачивает всё с нуля: llama.cpp+cudart, NSSM, сервис, фаервол, старт.
// Все длительные операции выполняются в worker-потоке (см. ProvisionForm).
class Provisioner
{
    public Action<string> OnLog     = delegate { };
    public Action<string> OnPhase   = delegate { };
    public Action<int>    OnProgress = delegate { };   // 0..100 текущей операции
    public volatile bool  Cancel;

    void Log(string s)    { OnLog(s); }
    void Phase(string s)  { OnPhase(s); OnLog("== " + s + " =="); }
    void Progress(int p)  { OnProgress(p); }
    void Throw(string s)  { throw new Exception(s); }
    void CheckCancel()    { if (Cancel) throw new Exception("Отменено пользователем."); }

    // ---------- Детект ----------
    public static bool LlamaPresent() { return Config.LlamaServerExe() != null; }
    public static bool NssmPresent()  { return File.Exists(Config.NssmExe); }

    // ---------- Высокоуровневые сценарии ----------

    // Полный провизионинг (первый запуск / Setup-Repair). Идемпотентно.
    public void Provision(Profile p)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        Phase("Подготовка папок");
        TryMkdir(Config.LlamaDir); TryMkdir(Config.NssmDir);
        TryMkdir(Config.ModelsDir); TryMkdir(Config.AppDir);

        EnsureLlama();
        EnsureNssm();
        ApplyServiceAndStart(p);
        Phase("Готово");
    }

    // Применение профиля (Apply / смена активного). Бинарники докачиваются только при нехватке.
    public void ApplyProfile(Profile p)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        EnsureBinaries();
        ApplyServiceAndStart(p);
        Phase("Готово");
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
        if (server == null) Throw("llama-server.exe не найден после установки.");

        Phase("Настройка сервиса " + p.ServiceName);
        bool hadModel = HasAnyModel();
        NssmManager.Install(p, server);
        EnsureFirewall(p);
        if (!hadModel)
            Log("ВНИМАНИЕ: модель ещё не скачана. Первый старт скачает ~17 ГБ в " + Config.ModelsDir +
                " — это может занять много минут.");

        Phase("Запуск сервиса");
        NssmManager.Start(p.ServiceName);

        bool up = false;
        var deadline = DateTime.UtcNow.AddSeconds(Config.StartTimeoutSec);
        while (DateTime.UtcNow < deadline && !Cancel)
        {
            if (ServiceOps.HealthOk(p.Port)) { up = true; break; }
            System.Threading.Thread.Sleep(1500);
        }
        if (up) Log("Сервер отвечает: http://127.0.0.1:" + p.Port);
        else    Log("Сервер пока не отвечает — модель ещё грузится. Следи за логом " + Config.LogPath(p.ServiceName));
    }

    // ---------- llama.cpp + cudart ----------
    void EnsureLlama()
    {
        if (LlamaPresent()) { Log("llama.cpp уже на месте — пропускаю."); return; }

        Phase("Скачивание llama.cpp (CUDA 12)");
        var assets = FetchAssets();
        GhAsset main = PickMain(assets);
        if (main.Url == null)
        {
            Log("Не найден основной CUDA-12 билд. Доступные win-ассеты:");
            foreach (var a in assets) if (a.Name.ToLowerInvariant().Contains("win")) Log("   " + a.Name);
            Throw("Основной билд llama.cpp (win cuda-12 x64) не найден в последнем релизе.");
        }
        Log("билд: " + main.Name);
        string mainZip = Path.Combine(Config.Root, "llama.zip");
        DownloadFile(main.Url, mainZip);
        ExtractZip(mainZip, Config.LlamaDir);

        GhAsset cud = PickCudart(assets);
        if (cud.Url != null)
        {
            Log("cudart: " + cud.Name);
            string cudZip = Path.Combine(Config.Root, "cudart.zip");
            DownloadFile(cud.Url, cudZip);
            ExtractZip(cudZip, Config.LlamaDir);
        }
        else Log("Отдельный cudart не найден — предполагаю, что DLL уже в основном билде.");

        if (!LlamaPresent()) Throw("llama-server.exe не найден после распаковки.");
        Log("llama-server: " + Config.LlamaServerExe());
    }

    // ---------- NSSM ----------
    void EnsureNssm()
    {
        if (NssmPresent()) { Log("NSSM уже на месте — пропускаю."); return; }
        Phase("Скачивание NSSM");
        string zip = Path.Combine(Config.Root, "nssm.zip");
        DownloadFile(Config.NssmUrl, zip);
        ExtractZip(zip, Config.NssmDir);
        if (!NssmPresent()) Throw("nssm.exe не найден после распаковки: " + Config.NssmExe);
    }

    // ---------- GitHub релизы ----------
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

    // Потоковая загрузка с прогрессом и поддержкой отмены. Size-skip если файл уже целиком.
    void DownloadFile(string url, string dest)
    {
        long remote = HttpContentLength(url);
        if (remote > 0 && File.Exists(dest) && new FileInfo(dest).Length == remote)
        {
            Log("уже скачано: " + Path.GetFileName(dest));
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
            Log("скачано: " + Path.GetFileName(dest) + " (" + ServiceOps.HumanSize(new FileInfo(dest).Length) + ")");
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
        Phase("Распаковка " + Path.GetFileName(zipPath));
        TryMkdir(destDir);
        string destFull = Path.GetFullPath(destDir).TrimEnd('\\') + "\\";
        using (var arc = ZipFile.OpenRead(zipPath))
        {
            int total = arc.Entries.Count, i = 0, last = -1;
            foreach (var entry in arc.Entries)
            {
                CheckCancel();
                i++;
                if (string.IsNullOrEmpty(entry.Name)) continue; // папка
                string target = Path.GetFullPath(Path.Combine(destDir, entry.FullName));
                if (!target.StartsWith(destFull, StringComparison.OrdinalIgnoreCase))
                    continue; // zip-slip guard
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                entry.ExtractToFile(target, true); // overwrite (есть в .NET 4.5)
                if (total > 0)
                {
                    int pct = (int)((long)i * 100 / total);
                    if (pct != last) { last = pct; Progress(pct); }
                }
            }
        }
        Log("распаковано в " + destDir);
    }

    // ---------- Фаервол (netsh, без PowerShell-cmdlet) ----------
    void EnsureFirewall(Profile p)
    {
        Phase("Настройка фаервола (LAN + Tailscale)");
        string rule = p.ServiceName + " llama.cpp (LAN+Tailscale)";
        string _;
        RunProc("netsh", "advfirewall firewall delete rule name=\"" + rule + "\"", out _); // игнор кода
        int rc = RunProc("netsh",
            "advfirewall firewall add rule name=\"" + rule + "\" dir=in action=allow protocol=TCP" +
            " localport=" + p.Port + " remoteip=LocalSubnet,100.64.0.0/10", out _);
        if (rc != 0) Log("netsh add rule вернул код " + rc + " (правило может уже существовать).");
        else Log("правило фаервола создано: порт " + p.Port);
    }

    // ---------- утилиты ----------
    static bool HasAnyModel()
    {
        try
        {
            return Directory.Exists(Config.ModelsDir) &&
                   Directory.GetFiles(Config.ModelsDir, "*.gguf", SearchOption.AllDirectories).Length > 0;
        }
        catch { return false; }
    }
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
