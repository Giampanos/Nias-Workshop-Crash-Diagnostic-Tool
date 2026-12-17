using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NiasDiagnostic
{
    public static class ReportBuilder
    {
        public static string Build(IList<DiagnosticEvent> events, IDictionary<string, string> systemInfo,
            string rangeName, bool elevated, string scanNote)
        {
            StringBuilder sb = new StringBuilder();
            string separator = new string('=', 74);
            sb.AppendLine("Nias Workshop Diagnostic Tool - Windows crash and restart diagnostics");
            sb.AppendLine(separator);
            sb.AppendLine("Generated      : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Computer       : " + Environment.MachineName);
            sb.AppendLine("Scan window    : " + rangeName);
            sb.AppendLine("Mode           : " + (elevated
                ? "Administrator (crash dumps are readable)"
                : "Standard user (minidumps and MEMORY.DMP may be unreadable)"));
            sb.AppendLine("Events found   : " + events.Count);
            if (!string.IsNullOrEmpty(scanNote)) sb.AppendLine("Scan notes     : " + scanNote);
            sb.AppendLine();
            sb.AppendLine("SUMMARY");
            sb.AppendLine(separator);
            foreach (string category in Scanner.Categories.Skip(1))
                sb.AppendLine(category.PadRight(24) + ": " + events.Count(e => e.Category == category));
            sb.AppendLine();
            sb.AppendLine("FINDINGS");
            sb.AppendLine(separator);
            List<EventGroup> groups = Scanner.Group(events);
            if (groups.Count == 0)
                sb.AppendLine("No matching events were found in the selected time window.");
            foreach (EventGroup group in groups)
            {
                DiagnosticEvent item = group.Latest;
                string cause, fixes;
                Guidance.Explain(item, out cause, out fixes);
                sb.AppendLine("[" + item.Level + "] " + item.Title);
                sb.AppendLine("  Type: " + item.Category + " | Source: " + item.Provider +
                    " | Event ID: " + item.Id + " | Log: " + item.Log +
                    " | Occurrences: " + group.Events.Count);
                if (item.BugCheck != 0) sb.AppendLine("  Stop code: " + Scanner.FormatCode(item.BugCheck));
                sb.AppendLine("  Dates (local time):");
                foreach (DiagnosticEvent occurrence in group.Events)
                    sb.AppendLine("    - " + Guidance.FormatDate(occurrence.Time, true));
                sb.AppendLine("  Likely cause: " + cause);
                sb.AppendLine("  Recommended fixes: " + fixes);
                if (!string.IsNullOrEmpty(item.DumpPath)) sb.AppendLine("  Dump file: " + item.DumpPath);
                if (!string.IsNullOrEmpty(item.Message)) sb.AppendLine("  Latest event details: " + item.Message);
                if (!string.IsNullOrEmpty(item.Details))
                {
                    sb.AppendLine("  Structured event fields:");
                    foreach (string line in item.Details.Replace("\r\n", "\n").Split('\n'))
                        if (line.Trim().Length > 0) sb.AppendLine("    " + line.Trim());
                }
                sb.AppendLine();
            }
            sb.AppendLine("PC SPECIFICATIONS");
            sb.AppendLine(separator);
            if (systemInfo == null)
                sb.AppendLine("Not loaded. Open PC Specifications to collect this information.");
            else
                foreach (KeyValuePair<string, string> pair in systemInfo)
                {
                    string[] lines = (pair.Value ?? "").Replace("\r\n", "\n").Split('\n');
                    if (lines.Length <= 1)
                    {
                        sb.AppendLine(pair.Key + ": " + (lines.Length == 0 ? "" : lines[0]));
                        continue;
                    }
                    sb.AppendLine(pair.Key + ":");
                    foreach (string line in lines) sb.AppendLine("  " + line);
                }
            sb.AppendLine();
            sb.AppendLine("NOTES");
            sb.AppendLine(separator);
            sb.AppendLine("This report contains local event-log information and optional PC specifications.");
            sb.AppendLine("The app does not send this report anywhere. Review it before sharing.");
            return sb.ToString();
        }

        public static string BuildJson(IList<DiagnosticEvent> events, IDictionary<string, string> systemInfo,
            string rangeName, bool elevated, string scanNote)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"generated\": " + Quote(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + ",");
            sb.AppendLine("  \"computer\": " + Quote(Environment.MachineName) + ",");
            sb.AppendLine("  \"scanWindow\": " + Quote(rangeName) + ",");
            sb.AppendLine("  \"administrator\": " + (elevated ? "true" : "false") + ",");
            sb.AppendLine("  \"scanNote\": " + Quote(scanNote) + ",");
            sb.AppendLine("  \"counts\": {");
            string[] categories = Scanner.Categories.Skip(1).ToArray();
            for (int i = 0; i < categories.Length; i++)
                sb.AppendLine("    " + Quote(categories[i]) + ": " +
                    events.Count(e => e.Category == categories[i]).ToString(CultureInfo.InvariantCulture) +
                    (i == categories.Length - 1 ? "" : ","));
            sb.AppendLine("  },");
            sb.AppendLine("  \"specifications\": {");
            if (systemInfo != null)
            {
                int index = 0;
                foreach (KeyValuePair<string, string> pair in systemInfo)
                {
                    sb.AppendLine("    " + Quote(pair.Key) + ": " + Quote(pair.Value) +
                        (++index == systemInfo.Count ? "" : ","));
                }
            }
            sb.AppendLine("  },");
            sb.AppendLine("  \"findings\": [");
            List<EventGroup> groups = Scanner.Group(events);
            for (int i = 0; i < groups.Count; i++)
            {
                DiagnosticEvent item = groups[i].Latest;
                string cause, fixes;
                Guidance.Explain(item, out cause, out fixes);
                sb.AppendLine("    {");
                sb.AppendLine("      \"title\": " + Quote(item.Title) + ",");
                sb.AppendLine("      \"category\": " + Quote(item.Category) + ",");
                sb.AppendLine("      \"provider\": " + Quote(item.Provider) + ",");
                sb.AppendLine("      \"log\": " + Quote(item.Log) + ",");
                sb.AppendLine("      \"eventId\": " + item.Id.ToString(CultureInfo.InvariantCulture) + ",");
                sb.AppendLine("      \"level\": " + Quote(item.Level) + ",");
                sb.AppendLine("      \"occurrences\": " + groups[i].Events.Count.ToString(CultureInfo.InvariantCulture) + ",");
                sb.AppendLine("      \"stopCode\": " + Quote(item.BugCheck == 0 ? "" : Scanner.FormatCode(item.BugCheck)) + ",");
                sb.AppendLine("      \"dumpFile\": " + Quote(item.DumpPath) + ",");
                sb.AppendLine("      \"firstSeen\": " + Quote(Guidance.FormatDate(groups[i].Events[groups[i].Events.Count - 1].Time, true)) + ",");
                sb.AppendLine("      \"lastSeen\": " + Quote(Guidance.FormatDate(item.Time, true)) + ",");
                sb.AppendLine("      \"likelyCause\": " + Quote(cause) + ",");
                sb.AppendLine("      \"recommendedFixes\": " + Quote(fixes) + ",");
                sb.AppendLine("      \"details\": " + Quote(item.Details) + ",");
                sb.AppendLine("      \"latestDetails\": " + Quote(item.Message));
                sb.AppendLine("    }" + (i == groups.Count - 1 ? "" : ","));
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        static string Quote(string text)
        {
            if (text == null) return "\"\"";
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in text)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append("\"");
            return sb.ToString();
        }
    }
}
