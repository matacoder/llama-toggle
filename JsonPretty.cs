using System;
using System.Text;

// Минимальный форматтер JSON: расставляет переносы и отступы.
// JavaScriptSerializer печатает в одну строку; profiles.json правится руками,
// поэтому делаем читаемо. Корректно пропускает строковые литералы и эскейпы.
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
                    sb.Append('\n'); depth++; NewlinePad(sb, depth, pad);
                    break;
                case '}':
                case ']':
                    sb.Append('\n'); depth--; NewlinePad(sb, depth, pad);
                    sb.Append(c);
                    break;
                case ',':
                    sb.Append(c);
                    sb.Append('\n'); NewlinePad(sb, depth, pad);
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

    static void NewlinePad(StringBuilder sb, int depth, string pad)
    {
        for (int i = 0; i < depth; i++) sb.Append(pad);
    }
}
