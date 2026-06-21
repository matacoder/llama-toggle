using System;
using System.IO;

namespace LlamaToggle
{
    // A model profile. Public properties so JavaScriptSerializer round-trips it
    // without attributes.
    //
    // The GGUF is downloaded by us (see Provisioner) and passed to llama-server
    // via -m, so the server never touches the network at runtime. Repo/Quant only
    // tell us what to fetch from HuggingFace.
    class Profile
    {
        public string Name        { get; set; }   // display name in the list
        public string ServiceName { get; set; }   // Windows service id (NSSM)
        public string DisplayName { get; set; }   // service DisplayName
        public string Repo        { get; set; }   // HF repo, e.g. unsloth/Qwen3.6-27B-MTP-GGUF
        public string Quant       { get; set; }   // e.g. Q4_K_M (selects the .gguf to download)
        public int    ContextSize { get; set; }   // -c
        public int    Ngl         { get; set; }   // -ngl
        public int    Port        { get; set; }
        public int    VramTotalMB { get; set; }
        public string ExtraArgs   { get; set; }   // remaining llama-server flags
        public bool   IsActive    { get; set; }

        // Full llama-server argument string for an already-downloaded model.
        // modelPath is required; mmprojPath is optional (vision projector).
        public string BuildLlamaArgs(string modelPath, string mmprojPath)
        {
            string extra = (ExtraArgs ?? "").Trim();
            string s = "-m " + modelPath
                     + (string.IsNullOrEmpty(mmprojPath) ? "" : " --mmproj " + mmprojPath)
                     + " -ngl " + Ngl
                     + (extra.Length > 0 ? " " + extra : "")
                     + " -c " + ContextSize
                     + " --host 0.0.0.0 --port " + Port;
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0)
                s = s.Replace("  ", " ");
            return s.Trim();
        }

        // Representative args for the editor preview (real filename resolved at provision time).
        public string PreviewArgs()
        {
            string q = string.IsNullOrEmpty(Quant) ? "model" : Quant;
            return BuildLlamaArgs(@"models\<…" + q + ">.gguf", "");
        }

        public Profile Clone()
        {
            return (Profile)MemberwiseClone();
        }
    }
}
