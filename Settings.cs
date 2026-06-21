using System;
using System.IO;
using System.Web.Script.Serialization;

namespace LlamaToggle
{
    // Small app settings persisted to settings.json next to the exe.
    class AppSettings
    {
        public string Language { get; set; }
    }

    static class SettingsStore
    {
        static string Path { get { return System.IO.Path.Combine(Config.BaseDir, "settings.json"); } }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(Path))
                {
                    var s = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(Path));
                    if (s != null) return s;
                }
            }
            catch { }
            return new AppSettings { Language = "en" };
        }

        public static void Save(AppSettings s)
        {
            try
            {
                string json = JsonPretty.Indent(new JavaScriptSerializer().Serialize(s));
                File.WriteAllText(Path, json);
            }
            catch { }
        }
    }
}
