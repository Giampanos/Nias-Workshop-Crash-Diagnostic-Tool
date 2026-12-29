using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NiasDiagnostic
{
    // Canonical severity values shared by the readers, grouping, UI and reports.
    public static class EventSeverity
    {
        public const string Critical = "Critical";
        public const string Error = "Error";
        public const string Warning = "Warning";
        public const string Information = "Information";
        public const string Verbose = "Verbose";
        public const string Unknown = "Unknown";

        static readonly Regex Whitespace = new Regex("\\s+", RegexOptions.Compiled);

        public static string Normalize(string level)
        {
            if (string.IsNullOrEmpty(level)) return Unknown;
            string value = Whitespace.Replace(level, " ").Trim().ToLowerInvariant();
            if (value.Length == 0) return Unknown;
            if (value == "1" || value == "critical" || value == "fatal" ||
                value.Contains("critical")) return Critical;
            if (value == "2" || value == "error" || value == "err" ||
                value.Contains("error")) return Error;
            if (value == "3" || value == "warning" || value == "warn" ||
                value.Contains("warn")) return Warning;
            if (value == "4" || value == "information" || value == "informational" ||
                value == "info" || value.Contains("information")) return Information;
            if (value == "5" || value == "verbose" || value == "debug" ||
                value == "trace") return Verbose;
            if (value == "0" || value == "logalways") return Information;
            return Unknown;
        }

        public static string FromLevelNumber(int level)
        {
            switch (level)
            {
                case 1: return Critical;
                case 2: return Error;
                case 3: return Warning;
                case 4: return Information;
                case 5: return Verbose;
                case 0: return Information;
                default: return Unknown;
            }
        }

        public static string Effective(DiagnosticEvent item)
        {
            if (item == null) return Unknown;
            string severity = Normalize(item.Severity);
            if (severity != Unknown) return severity;
            return Normalize(item.Level);
        }

        public static bool IsErrorLevel(string level)
        {
            string severity = Normalize(level);
            return severity == Critical || severity == Error;
        }

        public static bool IsWarningLevel(string level)
        {
            return Normalize(level) == Warning;
        }

        public static int Rank(string severity)
        {
            switch (Normalize(severity))
            {
                case Critical: return 5;
                case Error: return 4;
                case Warning: return 3;
                case Information: return 2;
                case Verbose: return 1;
                default: return 0;
            }
        }

        public static string Display(string severity)
        {
            string normalized = Normalize(severity);
            return normalized == Unknown ? "Unknown level" : normalized;
        }
    }

    // Facts used by classification, incident reconstruction and search. These
    // rely on provider/channel + ID facts rather than loose numeric IDs.
    public static class EventFacts
    {
        public static DateTime UtcTime(DiagnosticEvent item)
        {
            if (item == null) return DateTime.MinValue;
            if (item.TimeUtc != DateTime.MinValue)
            {
                if (item.TimeUtc.Kind == DateTimeKind.Utc) return item.TimeUtc;
                if (item.TimeUtc.Kind == DateTimeKind.Unspecified)
                    return DateTime.SpecifyKind(item.TimeUtc, DateTimeKind.Utc);
                return item.TimeUtc.ToUniversalTime();
            }
            if (item.Time == DateTime.MinValue) return DateTime.MinValue;
            DateTime local = item.Time.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(item.Time, DateTimeKind.Local) : item.Time;
            return local.ToUniversalTime();
        }

        public static DateTime LocalTime(DiagnosticEvent item)
        {
            if (item == null) return DateTime.MinValue;
            if (item.Time != DateTime.MinValue) return item.Time;
            if (item.TimeUtc == DateTime.MinValue) return DateTime.MinValue;
            DateTime utc = item.TimeUtc.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(item.TimeUtc, DateTimeKind.Utc) : item.TimeUtc.ToUniversalTime();
            return utc.ToLocalTime();
        }

        public static string FormatUtc(DateTime utc)
        {
            if (utc == DateTime.MinValue) return "time unavailable";
            DateTime value = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
            return value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
        }

        public static string FormatLocal(DateTime local)
        {
            if (local == DateTime.MinValue) return "time unavailable";
            return local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " local";
        }

        public static string LocalOffsetText()
        {
            TimeSpan offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now);
            string sign = offset < TimeSpan.Zero ? "-" : "+";
            TimeSpan value = offset.Duration();
            return "UTC" + sign + value.Hours.ToString("00", CultureInfo.InvariantCulture) +
                ":" + value.Minutes.ToString("00", CultureInfo.InvariantCulture);
        }

        public static bool ProviderContains(DiagnosticEvent item, string fragment)
        {
            return item != null && (item.Provider ?? "").IndexOf(fragment ?? "",
                StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsCrashEvidence(DiagnosticEvent item)
        {
            if (item == null) return false;
            if (item.BugCheck != 0) return true;
            if (string.Equals(item.Log, "Dump", StringComparison.OrdinalIgnoreCase)) return true;
            if (item.Id == 161 && (string.Equals(item.Log, "System", StringComparison.OrdinalIgnoreCase) ||
                (item.Provider ?? "").IndexOf("SystemErrorReporting", StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            return string.Equals(item.Category, "Blue Screens", StringComparison.OrdinalIgnoreCase) &&
                (item.Id == 161 || !string.IsNullOrEmpty(item.DumpPath));
        }

        public static bool IsRestartAnchor(DiagnosticEvent item)
        {
            if (item == null) return false;
            if (item.Id == 41 && ProviderContains(item, "kernel-power")) return true;
            if (item.Id == 6008 &&
                (ProviderContains(item, "eventlog") || string.Equals(item.Log, "System", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        public static bool IsAppCrashAnchor(DiagnosticEvent item)
        {
            if (item == null) return false;
            if (!string.Equals(item.Log, "Application", StringComparison.OrdinalIgnoreCase)) return false;
            return item.Id == 1000 || item.Id == 1001 || item.Id == 1002 || item.Id == 1026;
        }

        public static bool IsAnchor(DiagnosticEvent item)
        {
            return IsCrashEvidence(item) || IsRestartAnchor(item) || IsAppCrashAnchor(item);
        }

        public static bool IsDiagnosticSignal(DiagnosticEvent item)
        {
            if (item == null) return false;
            if (IsAnchor(item)) return true;
            string severity = EventSeverity.Effective(item);
            if (severity == EventSeverity.Critical || severity == EventSeverity.Error ||
                severity == EventSeverity.Warning) return true;
            string category = item.Category ?? "";
            return category == "Hardware" || category == "Storage" ||
                category == "Application Errors" || category == "Blue Screens" || category == "Unexpected Restarts";
        }
    }

    public sealed class RoutineDecision
    {
        public bool Filtered;
        public string Code = "";
        public string Reason = "";

        public static RoutineDecision Keep()
        {
            return new RoutineDecision();
        }

        public static RoutineDecision Hide(string code, string reason)
        {
            return new RoutineDecision { Filtered = true, Code = code, Reason = reason };
        }
    }

    // Reason-coded routine filter. Every rule includes provider/channel and ID
    // plus the message/level qualifier that makes the event non-diagnostic.
    public static class RoutineFilter
    {
        public static RoutineDecision Evaluate(DiagnosticEvent item)
        {
            if (item == null) return RoutineDecision.Keep();
            string provider = (item.Provider ?? "").ToLowerInvariant();
            string message = (item.Message ?? "").ToLowerInvariant();
            string severity = EventSeverity.Effective(item);

            if (item.Id == 98 && provider.Contains("ntfs") &&
                severity != EventSeverity.Critical && severity != EventSeverity.Error &&
                severity != EventSeverity.Warning &&
                !message.Contains("corrupt") && !message.Contains("damage") &&
                !message.Contains("fail") && !message.Contains("error"))
            {
                return RoutineDecision.Hide("ntfs-healthy",
                    "NTFS volume health check at Information level on the NTFS provider; no warning, error, corruption or damage is reported.");
            }

            if ((item.Id == 17 || item.Id == 18 || item.Id == 47) && !provider.Contains("whea"))
            {
                return RoutineDecision.Hide("non-whea-id",
                    "Event ID " + item.Id + " is diagnostic only from WHEA-Logger; provider '" +
                    (string.IsNullOrEmpty(item.Provider) ? "unknown" : item.Provider) +
                    "' uses this ID for unrelated activity.");
            }

            if (item.Id == 55 && !provider.Contains("ntfs") && !message.Contains("corrupt"))
            {
                return RoutineDecision.Hide("non-ntfs-id-55",
                    "Event ID 55 is treated as NTFS corruption only when it comes from the NTFS provider or reports corruption; provider '" +
                    (string.IsNullOrEmpty(item.Provider) ? "unknown" : item.Provider) + "' is not NTFS.");
            }

            if ((item.Id == 7000 || item.Id == 7001 || item.Id == 7026) &&
                !provider.Contains("service control manager") && !provider.Contains("scm"))
            {
                return RoutineDecision.Hide("non-scm-service-id",
                    "Event ID " + item.Id + " is a service/driver failure only from Service Control Manager; provider '" +
                    (string.IsNullOrEmpty(item.Provider) ? "unknown" : item.Provider) + "' is not SCM.");
            }

            return RoutineDecision.Keep();
        }
    }

    // Payload-aware signatures: channel + provider + ID + canonical severity +
    // normalized message + selected non-volatile EventData fields.
    public static class EventSignature
    {
        static readonly Regex Whitespace = new Regex("\\s+", RegexOptions.Compiled);

        public static string CollapseWhitespace(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return Whitespace.Replace(text, " ").Trim();
        }

        public static string NormalizeMessageForSignature(string message)
        {
            string value = CollapseWhitespace(message).ToLowerInvariant();
            if (value.Length > 600) value = value.Substring(0, 600);
            return value;
        }

        public static bool IsVolatileFieldName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            StringBuilder compact = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = char.ToLowerInvariant(name[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) compact.Append(c);
            }
            string value = compact.ToString();
            return value == "recordid" || value == "eventrecordid" || value == "timecreated" ||
                value == "systemtime" || value == "timestamp" || value == "timegenerated" ||
                value == "timewritten" || value == "time" || value == "datetime" ||
                value == "utc" || value == "localtime";
        }

        public static List<StructuredField> SelectedPayloadFields(DiagnosticEvent item)
        {
            List<StructuredField> fields = new List<StructuredField>();
            if (item == null || item.StructuredFields == null) return fields;
            for (int i = 0; i < item.StructuredFields.Count && fields.Count < 16; i++)
            {
                StructuredField field = item.StructuredFields[i];
                if (field == null || string.IsNullOrEmpty(field.Name)) continue;
                if (IsVolatileFieldName(field.Name)) continue;
                string value = CollapseWhitespace(field.Value);
                if (value.Length > 200) value = value.Substring(0, 200);
                fields.Add(new StructuredField(CollapseWhitespace(field.Name), value));
            }
            return fields;
        }

        public static string PayloadFingerprint(DiagnosticEvent item)
        {
            List<StructuredField> fields = SelectedPayloadFields(item);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < fields.Count; i++)
            {
                if (i > 0) sb.Append(';');
                string name = fields[i].Name.ToLowerInvariant();
                string value = fields[i].Value.ToLowerInvariant();
                if (value.Length > 120) value = value.Substring(0, 120);
                sb.Append(name).Append('=').Append(value);
            }
            return sb.ToString();
        }

        public static string GroupKey(DiagnosticEvent item)
        {
            if (item == null) return "";
            StringBuilder key = new StringBuilder();
            key.Append(item.Log ?? "").Append('|');
            key.Append(item.Provider ?? "").Append('|');
            key.Append(item.Id.ToString(CultureInfo.InvariantCulture)).Append('|');
            key.Append(EventSeverity.Effective(item)).Append('|');
            key.Append(NormalizeMessageForSignature(item.Message)).Append('|');
            key.Append(PayloadFingerprint(item));
            return key.ToString();
        }

        public static string PayloadSummary(DiagnosticEvent item, int maxFields)
        {
            List<StructuredField> fields = SelectedPayloadFields(item);
            StringBuilder sb = new StringBuilder();
            int shown = 0;
            for (int i = 0; i < fields.Count && shown < maxFields; i++)
            {
                if (string.IsNullOrEmpty(fields[i].Value)) continue;
                if (shown > 0) sb.Append("; ");
                string value = fields[i].Value;
                if (value.Length > 80) value = value.Substring(0, 77) + "...";
                sb.Append(fields[i].Name).Append('=').Append(value);
                shown++;
            }
            return sb.ToString();
        }

        public static string SignatureLabel(DiagnosticEvent item)
        {
            if (item == null) return "";
            string message = CollapseWhitespace(item.Message);
            if (message.Length > 140) message = message.Substring(0, 137) + "...";
            if (message.Length == 0) message = (item.Provider ?? "Windows") + " event " + item.Id;
            string payload = PayloadSummary(item, 2);
            return payload.Length == 0 ? message : message + " [" + payload + "]";
        }

        public static string ShortMessage(DiagnosticEvent item, int maxLength)
        {
            if (item == null) return "";
            string message = CollapseWhitespace(item.Message);
            if (message.Length > maxLength) message = message.Substring(0, Math.Max(0, maxLength - 3)) + "...";
            return message;
        }
    }
}
