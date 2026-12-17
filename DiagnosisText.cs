using System;
using System.Linq;
using System.Text;

namespace NiasDiagnostic
{
    // Builds the diagnosis text shown in the detail pane and copied to the clipboard.
    public static class DiagnosisText
    {
        public static string FormatEventDetails(DiagnosticEvent item)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Log: " + (string.IsNullOrEmpty(item.Log) ? "Unknown" : item.Log));
            sb.Append("  \u00B7  Provider: " + (string.IsNullOrEmpty(item.Provider) ? "Unknown" : item.Provider));
            if (item.Log != "Dump") sb.Append("  \u00B7  Event ID: " + item.Id);
            if (!string.IsNullOrEmpty(item.Level)) sb.Append("  \u00B7  Level: " + item.Level);
            if (!string.IsNullOrEmpty(item.Details))
                sb.Append("\r\n" + item.Details);
            else if (!string.IsNullOrEmpty(item.Message))
                sb.Append("\r\n" + TrimText(item.Message, 900));
            return sb.ToString();
        }

        public static string BuildClipboard(EventGroup group)
        {
            DiagnosticEvent item = group.Latest;
            string cause, fixes;
            Guidance.Explain(item, out cause, out fixes);
            return "Event: " + item.Title + "\r\nSource: " + item.Provider +
                (item.Log == "Dump" ? " (crash dump)" : " (Event " + item.Id + ")") +
                "\r\nOccurrences:\r\n" +
                string.Join("\r\n", group.Events.Select(occurrence =>
                    "  " + Guidance.FormatDate(occurrence.Time, true)).ToArray()) +
                "\r\n\r\nLIKELY CAUSE\r\n" + cause + "\r\n\r\nRECOMMENDED FIXES\r\n" + fixes +
                (string.IsNullOrEmpty(item.DumpPath) ? "" : "\r\n\r\nDUMP FILE\r\n" + item.DumpPath) +
                "\r\n\r\nWINDOWS EVENT DETAILS\r\n" + item.Message +
                (string.IsNullOrEmpty(item.Details) ? "" : "\r\n\r\nSTRUCTURED EVENT FIELDS\r\n" + item.Details);
        }

        static string TrimText(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string cleaned = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (cleaned.Length > max) cleaned = cleaned.Substring(0, max - 3) + "...";
            return cleaned;
        }
    }
}
