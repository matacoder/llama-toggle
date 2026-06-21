using System;
using System.Text;

namespace LlamaToggle
{
    // Minimal JSON pretty-printer. JavaScriptSerializer emits a single line, but
    // profiles.json is meant to be hand-editable. Correctly skips string literals
    // and escapes.
    static class JsonPretty
    {
        public static string Indent(string json)
        {
            if (string.IsNullOrEmpty(json)) return json;
            var sb = new StringBuilder(json.Length * 2);
            int depth = 0;
            bool inStr = false, esc = false;
            const string pad = "  ";

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];

                if (inStr)
                {
                    sb.Append(c);
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                    continue;
                }

                switch (c)
                {
                    case '"':
                        inStr = true; sb.Append(c); break;
                    case '{':
                    case '[':
                        sb.Append(c);
                        sb.Append('\n'); depth++; Pad(sb, depth, pad);
                        break;
                    case '}':
                    case ']':
                        sb.Append('\n'); depth--; Pad(sb, depth, pad);
                        sb.Append(c);
                        break;
                    case ',':
                        sb.Append(c);
                        sb.Append('\n'); Pad(sb, depth, pad);
                        break;
                    case ':':
                        sb.Append(": "); break;
                    default:
                        if (!char.IsWhiteSpace(c)) sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        static void Pad(StringBuilder sb, int depth, string pad)
        {
            for (int i = 0; i < depth; i++) sb.Append(pad);
        }
    }
}
