using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace LlamaToggle
{
    // Loads/saves profiles to profiles.json next to the exe.
    static class ProfileStore
    {
        static JavaScriptSerializer Ser()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = 16 * 1024 * 1024;
            return s;
        }

        // Default profile (the current working Qwen3.6-27B). The service name
        // matches the existing install for backward compatibility. Context is
        // 96k (98304) — a safe VRAM headroom on a 24 GB card with Q8 KV cache.
        static Profile SeedDefault()
        {
            return new Profile
            {
                Name        = "Qwen3.6-27B (MTP 96k)",
                ServiceName = "Qwen36-27B",
                DisplayName = "Qwen3.6-27B llama.cpp server",
                Repo        = "unsloth/Qwen3.6-27B-MTP-GGUF",
                Quant       = "Q4_K_M",
                ContextSize = 98304,
                Ngl         = 99,
                Port        = 8080,
                VramTotalMB = 24576,
                ExtraArgs   = "--no-mmap -fa on -ub 512 -ctk q8_0 -ctv q8_0 --kv-unified " +
                              "--spec-type draft-mtp --spec-draft-n-max 2 --jinja " +
                              "--temp 0.6 --top-p 0.95 --top-k 20 --metrics",
                IsActive    = true
            };
        }

        public static List<Profile> Load()
        {
            try
            {
                if (File.Exists(Config.ProfilesJson))
                {
                    string json = File.ReadAllText(Config.ProfilesJson);
                    var list = Ser().Deserialize<List<Profile>>(json);
                    if (list != null && list.Count > 0)
                    {
                        EnsureOneActive(list);
                        return list;
                    }
                }
            }
            catch { /* corrupt file: fall back to a fresh seed */ }

            var seeded = new List<Profile> { SeedDefault() };
            Save(seeded);
            return seeded;
        }

        public static void Save(List<Profile> list)
        {
            EnsureOneActive(list);
            string json = JsonPretty.Indent(Ser().Serialize(list));
            try { Directory.CreateDirectory(Config.BaseDir); } catch { }
            // Atomic write: temp -> overwrite -> cleanup.
            string tmp = Config.ProfilesJson + ".tmp";
            File.WriteAllText(tmp, json);
            File.Copy(tmp, Config.ProfilesJson, true);
            try { File.Delete(tmp); } catch { }
        }

        public static Profile Active(List<Profile> list)
        {
            if (list == null || list.Count == 0) return SeedDefault();
            foreach (var p in list) if (p.IsActive) return p;
            return list[0];
        }

        public static void SetActive(List<Profile> list, string name)
        {
            foreach (var p in list) p.IsActive = string.Equals(p.Name, name, StringComparison.Ordinal);
            EnsureOneActive(list);
        }

        public static Profile Get(List<Profile> list, string name)
        {
            foreach (var p in list) if (string.Equals(p.Name, name, StringComparison.Ordinal)) return p;
            return null;
        }

        // Insert/replace by name. If incoming.IsActive, clears the flag on the rest.
        public static void Upsert(List<Profile> list, Profile incoming, string originalName)
        {
            int idx = -1;
            string key = originalName ?? incoming.Name;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Name, key, StringComparison.Ordinal)) { idx = i; break; }
            if (idx >= 0) list[idx] = incoming; else list.Add(incoming);
            if (incoming.IsActive) SetActive(list, incoming.Name);
            EnsureOneActive(list);
        }

        public static void Delete(List<Profile> list, string name)
        {
            if (list.Count <= 1) return; // never delete the last profile
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Name, name, StringComparison.Ordinal)) { list.RemoveAt(i); break; }
            EnsureOneActive(list);
        }

        static void EnsureOneActive(List<Profile> list)
        {
            if (list == null || list.Count == 0) return;
            int active = 0;
            foreach (var p in list) if (p.IsActive) active++;
            if (active == 1) return;
            if (active == 0) { list[0].IsActive = true; return; }
            bool first = true;
            foreach (var p in list)
            {
                if (p.IsActive && first) { first = false; continue; }
                if (p.IsActive) p.IsActive = false;
            }
        }
    }
}
