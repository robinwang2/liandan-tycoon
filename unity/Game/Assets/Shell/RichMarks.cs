using System.Text.RegularExpressions;

namespace Liandan.Shell
{
    // Table rich-text markers: [好:+10] green, [坏:-7] red, [中:...] neutral (English [good:..] [bad:..] [neutral:..]).
    // Mirrors src/ui/rich.js; colours match --good / --bad in src/hud.css.
    internal static class RichMarks
    {
        static readonly Regex Mark = new(@"\[(好|坏|中|good|bad|neutral):([^\[\]]*)\]", RegexOptions.Compiled);
        internal static bool Has(string? text) => !string.IsNullOrEmpty(text) && text!.IndexOf('[') >= 0 && Mark.IsMatch(text);
        internal static string Plain(string text) => Mark.Replace(text, "$2");
        static string Escape(string text) => text.Replace("<", "<noparse><</noparse>");
        internal static string ToUnity(string text)
        {
            var parts = Mark.Split(text);
            var sb = new System.Text.StringBuilder();
            // Split yields: plain, kind, value, plain, kind, value, ...
            for (int i = 0; i < parts.Length; i++)
            {
                if (i % 3 == 0) { sb.Append(Escape(parts[i])); continue; }
                string kind = parts[i], value = parts[++i];
                string color = kind is "好" or "good" ? "#5fd39a" : kind is "坏" or "bad" ? "#ff7a72" : "#e8edf5";
                sb.Append("<color=").Append(color).Append("><b>").Append(Escape(value)).Append("</b></color>");
            }
            return sb.ToString();
        }
        internal static string Wrap(string text, bool? good) =>
            good == null ? text : (good.Value ? "[好:" : "[坏:") + text.Replace("[", "(").Replace("]", ")") + "]";
    }
}
