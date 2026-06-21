using System;

// Профиль модели. Публичные свойства — для JavaScriptSerializer (round-trip без атрибутов).
class Profile
{
    public string Name        { get; set; }   // отображаемое имя в списке
    public string ServiceName { get; set; }   // имя Windows-сервиса (NSSM)
    public string DisplayName { get; set; }   // DisplayName сервиса
    public string Repo        { get; set; }   // HF repo, напр. unsloth/Qwen3.6-27B-MTP-GGUF
    public string Quant       { get; set; }   // напр. Q4_K_M (может быть пустым)
    public int    ContextSize { get; set; }   // -c
    public int    Ngl         { get; set; }   // -ngl
    public int    Port        { get; set; }
    public int    VramTotalMB { get; set; }
    public string ExtraArgs   { get; set; }   // прочие флаги llama-server
    public bool   IsActive    { get; set; }

    public string HfArg()
    {
        if (string.IsNullOrEmpty(Repo)) return "";
        return string.IsNullOrEmpty(Quant) ? Repo : (Repo + ":" + Quant);
    }

    // Полная строка аргументов llama-server. -hf/-ngl/-c/--host/--port из полей,
    // остальное (квант KV, MTP, sampling и т.п.) — из ExtraArgs.
    public string BuildLlamaArgs()
    {
        string extra = (ExtraArgs ?? "").Trim();
        string s = "-hf " + HfArg()
                 + " -ngl " + Ngl
                 + (extra.Length > 0 ? " " + extra : "")
                 + " -c " + ContextSize
                 + " --host 0.0.0.0 --port " + Port;
        // схлопнуть двойные пробелы
        while (s.IndexOf("  ", StringComparison.Ordinal) >= 0)
            s = s.Replace("  ", " ");
        return s.Trim();
    }

    public Profile Clone()
    {
        return (Profile)MemberwiseClone();
    }
}
