using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NiasDiagnostic
{
    // Builds the diagnosis text shown in the detail pane and copied to the clipboard.
    public static class DiagnosisText
    {
        public static string FormatEventDetails(DiagnosticEvent item)
        {
            if (item == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("Log: " + (string.IsNullOrEmpty(item.Log) ? "Unknown" : item.Log));
            sb.Append("  \u00B7  Provider: " + (string.IsNullOrEmpty(item.Provider) ? "Unknown" : item.Provider));
            if (item.Log != "Dump") sb.Append("  \u00B7  Event ID: " + item.Id);
            if (!string.IsNullOrEmpty(item.Level))
                sb.Append("  \u00B7  Level: " + item.Level + " (" + EventSeverity.Effective(item) + ")");

            DateTime utc = EventFacts.UtcTime(item);
            DateTime local = item.Time != DateTime.MinValue ? item.Time : EventFacts.LocalTime(item);
            if (local != DateTime.MinValue || utc != DateTime.MinValue)
            {
                sb.Append("\r\nTime: " + (local == DateTime.MinValue ? "local time unavailable" :
                    local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " local") +
                    "  \u00B7  " + (utc == DateTime.MinValue ? "UTC unavailable" :
                    utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC"));
            }
            if (!string.IsNullOrEmpty(item.Source)) sb.Append("\r\nSource: " + item.Source);

            List<string> system = new List<string>();
            if (item.RecordId > 0) system.Add("Record ID " + item.RecordId.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(item.Computer)) system.Add("Computer " + item.Computer);
            if (item.ProcessId > 0) system.Add("Process " + item.ProcessId.ToString(CultureInfo.InvariantCulture));
            if (item.ThreadId > 0) system.Add("Thread " + item.ThreadId.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(item.UserSid)) system.Add("User " + item.UserSid);
            if (!string.IsNullOrEmpty(item.ActivityId)) system.Add("Activity " + item.ActivityId);
            if (!string.IsNullOrEmpty(item.Keywords)) system.Add("Keywords " + item.Keywords);
            if (!string.IsNullOrEmpty(item.Task)) system.Add("Task " + item.Task);
            if (!string.IsNullOrEmpty(item.Opcode)) system.Add("Opcode " + item.Opcode);
            if (!string.IsNullOrEmpty(item.Version)) system.Add("Version " + item.Version);
            if (system.Count > 0) sb.Append("\r\nSystem: " + string.Join("  \u00B7  ", system.ToArray()));

            if (!string.IsNullOrEmpty(item.Details))
                sb.Append("\r\n" + item.Details);
            else if (!string.IsNullOrEmpty(item.Message))
                sb.Append("\r\n" + TrimText(item.Message, 900));

            if (!string.IsNullOrEmpty(item.RawXml))
            {
                sb.Append("\r\n\r\nRAW EVENT XML" + (item.RawXmlTruncated ? " (bounded - truncated)" : "") + "\r\n");
                sb.Append(item.RawXml);
            }
            return sb.ToString();
        }

        // Original clipboard format, kept for callers/tests that only have a group.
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

        // Richer clipboard format used by the diagnosis pane: selected occurrence,
        // incident timeline, confidence/limits and coverage/routine transparency.
        public static string BuildClipboard(EventGroup group, DiagnosticEvent occurrence,
            Incident incident, string coverageSummary)
        {
            DiagnosticEvent item = occurrence ?? group.Latest;
            string cause, fixes;
            Guidance.Explain(item, out cause, out fixes);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Event: " + item.Title);
            sb.AppendLine("Source: " + item.Provider +
                (item.Log == "Dump" ? " (crash dump)" : " (Event " + item.Id + ")") +
                (string.IsNullOrEmpty(item.Log) ? "" : "  |  Log: " + item.Log));
            sb.AppendLine("Selected occurrence: " + Guidance.FormatDate(item.Time, true) +
                (EventFacts.UtcTime(item) == DateTime.MinValue ? "" : "  (" + EventFacts.FormatUtc(EventFacts.UtcTime(item)) + ")") +
                (item.RecordId > 0 ? "  |  Record ID " + item.RecordId.ToString(CultureInfo.InvariantCulture) : "") +
                (string.IsNullOrEmpty(item.Source) ? "" : "  |  Source: " + item.Source));
            sb.AppendLine("Occurrences (" + group.Events.Count.ToString(CultureInfo.InvariantCulture) + "):");
            foreach (DiagnosticEvent eventItem in group.Events)
            {
                DateTime utc = EventFacts.UtcTime(eventItem);
                sb.AppendLine("  " + Guidance.FormatDate(eventItem.Time, true) +
                    (utc == DateTime.MinValue ? "" : "  (" + EventFacts.FormatUtc(utc) + ")") +
                    (eventItem.RecordId > 0 ? "  [record " + eventItem.RecordId.ToString(CultureInfo.InvariantCulture) + "]" : "") +
                    (Object.ReferenceEquals(eventItem, item) ? "  < selected" : ""));
            }
            if (incident != null)
            {
                sb.AppendLine();
                sb.AppendLine("INCIDENT TIMELINE");
                sb.AppendLine(IncidentBuilder.BuildPaneTimeline(incident, item));
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("INCIDENT TIMELINE");
                sb.AppendLine("This event is not part of a reconstructed crash/restart incident timeline.");
            }
            if (!string.IsNullOrEmpty(coverageSummary))
            {
                sb.AppendLine();
                sb.AppendLine("COVERAGE & ROUTINE FILTER");
                sb.AppendLine(coverageSummary);
            }
            sb.AppendLine();
            sb.AppendLine("LIKELY CAUSE");
            sb.AppendLine(cause);
            sb.AppendLine();
            sb.AppendLine("RECOMMENDED FIXES");
            sb.AppendLine(fixes);
            if (!string.IsNullOrEmpty(item.DumpPath))
            {
                sb.AppendLine();
                sb.AppendLine("DUMP FILE");
                sb.AppendLine(item.DumpPath);
            }
            sb.AppendLine();
            sb.AppendLine("WINDOWS EVENT DETAILS");
            sb.AppendLine(item.Message ?? "");
            if (!string.IsNullOrEmpty(item.Details))
            {
                sb.AppendLine();
                sb.AppendLine("STRUCTURED EVENT FIELDS");
                sb.AppendLine(item.Details);
            }
            if (!string.IsNullOrEmpty(item.RawXml))
            {
                sb.AppendLine();
                sb.AppendLine("RAW EVENT XML" + (item.RawXmlTruncated ? " (bounded - truncated)" : ""));
                sb.AppendLine(item.RawXml);
            }
            return sb.ToString().TrimEnd();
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
