using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NiasDiagnostic
{
    public static class Scanner
    {
        public static readonly string[] Categories = {
            "All Events", "Blue Screens", "Unexpected Restarts", "Hardware", "Storage",
            "Application Errors", "System Activity", "Drivers & Services"
        };

        // High-signal IDs from the System log: bug checks, WHEA, storage, driver,
        // service and boot/shutdown context.
        static readonly int[] SystemEventIds = {
            41, 42, 107, 161, 46, 17, 18, 47, 51, 55, 98, 129, 140, 153, 219,
            1001, 1074, 4101, 6005, 6006, 6008, 6013, 7000, 7001, 7026
        };

        // Application log: crashes, hangs, .NET runtime failures, WER reports.
        static readonly int[] ApplicationEventIds = { 1000, 1001, 1002, 1026 };

        static readonly int[] StorageEventIds = { 7, 11, 15, 51, 55, 98, 129, 140, 153 };

        static readonly string[] StorageKeywords = {
            "disk", "nvme", "storport", "storage", "ntfs", "volume"
        };

        static readonly Regex NamedBugCheck = new Regex(
            @"(?:BugcheckCode|BugCheckCode|bugcheck code|bug check code|bugcheck was|bug check was|stop code)" +
            @"\s*[:=]?\s*(0x[0-9A-Fa-f]{1,8}|\d{1,10})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex HexToken = new Regex("0x[0-9A-Fa-f]{1,16}", RegexOptions.Compiled);

        public static List<DiagnosticEvent> ReadEvents(int minutes)
        {
            string note;
            return ReadEvents(minutes, out note);
        }

        public static List<DiagnosticEvent> ReadEvents(int minutes, out string note)
        {
            return ReadEvents(minutes, null, out note);
        }

        public static List<DiagnosticEvent> ReadEvents(int minutes, Func<bool> cancelled, out string note)
        {
            List<DiagnosticEvent> result = new List<DiagnosticEvent>();
            List<string> problems = new List<string>();
            ReadLog("System", SystemEventIds, minutes, cancelled, result, problems);
            if (!IsCancelled(cancelled))
                ReadLog("Application", ApplicationEventIds, minutes, cancelled, result, problems);
            note = string.Join(" ", problems.ToArray());
            if (IsCancelled(cancelled)) return result;
            return result.OrderByDescending(e => e.Time).ToList();
        }

        static bool IsCancelled(Func<bool> cancelled)
        {
            return cancelled != null && cancelled();
        }

        static void ReadLog(string logName, int[] ids, int minutes, Func<bool> cancelled,
            List<DiagnosticEvent> result, List<string> problems)
        {
            // Windows caps the number of EventID terms in one XPath query, so read
            // the list in small batches and merge them.
            const int batchSize = 16;
            for (int offset = 0; offset < ids.Length && !IsCancelled(cancelled); offset += batchSize)
            {
                int count = Math.Min(batchSize, ids.Length - offset);
                int[] batch = new int[count];
                Array.Copy(ids, offset, batch, 0, count);
                ReadLogBatch(logName, batch, minutes, cancelled, result, problems);
            }
        }

        static void ReadLogBatch(string logName, int[] ids, int minutes, Func<bool> cancelled,
            List<DiagnosticEvent> result, List<string> problems)
        {
            try
            {
                string idFilter = string.Join(" or ", ids.Select(id =>
                    "EventID=" + id.ToString(CultureInfo.InvariantCulture)).ToArray());
                string xpath = "*[System[TimeCreated[timediff(@SystemTime) <= " +
                    (minutes * 60000L).ToString(CultureInfo.InvariantCulture) +
                    "] and (" + idFilter + ")]]";
                EventLogQuery query = new EventLogQuery(logName, PathType.LogName, xpath);
                using (EventLogReader reader = new EventLogReader(query))
                {
                    EventRecord record;
                    int read = 0;
                    while (!IsCancelled(cancelled) && read < 2500 &&
                        (record = reader.ReadEvent()) != null)
                    {
                        read++;
                        using (record)
                        {
                            DiagnosticEvent item = CreateFromRecord(record, logName);
                            ApplyBugCheck(item);
                            if (SkipNoise(item)) continue;
                            item.Category = Category(item);
                            item.Title = Title(item);
                            result.Add(item);
                        }
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                AddProblem(problems, "Access to the " + logName + " log was denied.");
            }
            catch (EventLogNotFoundException)
            {
                AddProblem(problems, "The " + logName + " log was not found.");
            }
            catch (Exception ex)
            {
                AddProblem(problems, "The " + logName + " log could not be read: " + ex.Message);
            }
        }

        static void AddProblem(List<string> problems, string text)
        {
            if (!problems.Contains(text)) problems.Add(text);
        }

        // Builds a DiagnosticEvent from a live record, including labelled fields
        // read from the event XML. Imported .evtx files use the same path.
        public static DiagnosticEvent CreateFromRecord(EventRecord record, string defaultLog)
        {
            DiagnosticEvent item = new DiagnosticEvent();
            item.Log = string.IsNullOrEmpty(defaultLog)
                ? (record.LogName ?? "Imported") : defaultLog;
            item.Id = record.Id;
            item.Provider = record.ProviderName ?? "Windows";
            item.Level = record.LevelDisplayName ?? "Information";
            item.Time = record.TimeCreated.HasValue
                ? record.TimeCreated.Value.ToLocalTime() : DateTime.MinValue;
            try { item.Message = record.FormatDescription() ?? ""; }
            catch { item.Message = ""; }
            string xml = null;
            try { xml = record.ToXml(); }
            catch { }
            try
            {
                foreach (EventProperty property in record.Properties)
                {
                    object value = property.Value;
                    if (value is byte[])
                    {
                        byte[] bytes = (byte[])value;
                        StringBuilder hex = new StringBuilder(bytes.Length * 2);
                        for (int i = 0; i < bytes.Length; i++)
                            hex.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
                        item.Data.Add(hex.ToString());
                    }
                    else if (value != null)
                    {
                        item.Data.Add(Convert.ToString(value, CultureInfo.InvariantCulture));
                    }
                    if (item.Data.Count >= 32) break;
                }
            }
            catch { }
            if (string.IsNullOrEmpty(item.Message))
                item.Message = FallbackMessage(item);
            try { item.Details = EventLogImporter.BuildDetails(item, xml); }
            catch { item.Details = ""; }
            return item;
        }

        // Finishes classification for an event read from an exported log file.
        // Returns false for routine noise or events that are not diagnostic.
        public static bool FinalizeEvent(DiagnosticEvent item)
        {
            if (item == null) return false;
            ApplyBugCheck(item);
            if (SkipNoise(item)) return false;
            item.Category = Category(item);
            item.Title = Title(item);
            return IsRelevantImported(item);
        }

        static bool IsRelevantImported(DiagnosticEvent item)
        {
            if (SystemEventIds.Contains(item.Id) || ApplicationEventIds.Contains(item.Id) ||
                StorageEventIds.Contains(item.Id)) return true;
            if (IsErrorLevel(item.Level) || IsWarningLevel(item.Level))
                return true;
            string provider = (item.Provider ?? "").ToLowerInvariant();
            return provider.Contains("whea") || provider.Contains("disk") ||
                provider.Contains("ntfs") || provider.Contains("kernel-power") ||
                provider.Contains("application error") || provider.Contains("application hang") ||
                provider.Contains("service control manager");
        }

        public static string FallbackMessage(DiagnosticEvent item)
        {
            string text = item.Provider + " (event " + item.Id + ")";
            if (item.Data.Count > 0)
                text += ": " + string.Join(", ", item.Data.Take(4).ToArray());
            return text;
        }

        static void ApplyBugCheck(DiagnosticEvent item)
        {
            uint code;
            if (TryGetBugCheck(item, out code)) item.BugCheck = (int)code;
        }

        // Reads a bug check without relying on localized provider text where possible.
        public static bool TryGetBugCheck(DiagnosticEvent item, out uint code)
        {
            code = 0;
            if (item == null) return false;
            string message = item.Message ?? "";
            string provider = (item.Provider ?? "").ToLowerInvariant();

            bool systemContext = item.Log == "System" || item.Log.Length == 0 ||
                provider.Contains("kernel-power") || provider.Contains("wer-systemerror");
            if (systemContext)
            {
                Match match = NamedBugCheck.Match(message);
                if (match.Success && TryParseNumber(match.Groups[1].Value, out code) && code != 0)
                    return true;
            }

            if (item.Id == 41)
            {
                // Kernel-Power writes the bug check as the first EventData value (decimal).
                for (int i = 0; i < Math.Min(item.Data.Count, 2); i++)
                {
                    if (TryParseNumber(item.Data[i], out code) && code != 0 && code < 0x20000000)
                        return true;
                }
            }

            bool systemErrorReporting = item.Log == "System" &&
                (item.Id == 1001 || provider.Contains("wer-systemerror"));
            if (systemErrorReporting)
            {
                Match hex = HexToken.Match(message);
                if (!hex.Success)
                {
                    foreach (string value in item.Data)
                    {
                        hex = HexToken.Match(value ?? "");
                        if (hex.Success) break;
                    }
                }
                if (hex.Success && TryParseHex(hex.Value, out code) && code != 0)
                    return true;
                for (int i = 0; i < Math.Min(item.Data.Count, 8); i++)
                {
                    if (TryParseNumber(item.Data[i], out code) && code != 0 && code < 0x20000000)
                        return true;
                }
            }
            return false;
        }

        public static bool TryParseHex(string text, out uint value)
        {
            return CrashParser.TryParseHex(text, out value);
        }

        public static bool TryParseNumber(string text, out uint value)
        {
            return CrashParser.TryParseNumber(text, out value);
        }

        public static string FormatCode(int code)
        {
            return "0x" + ((uint)code).ToString("X8", CultureInfo.InvariantCulture);
        }

        // Drops events that share an ID with a useful diagnostic but are routine
        // on this provider (for example "volume is healthy" NTFS 98 or TPM 18).
        static bool SkipNoise(DiagnosticEvent item)
        {
            string provider = (item.Provider ?? "").ToLowerInvariant();
            string message = (item.Message ?? "").ToLowerInvariant();
            if (item.Id == 98 && message.Contains("healthy")) return true;
            if ((item.Id == 17 || item.Id == 18 || item.Id == 47) && !provider.Contains("whea"))
                return true;
            if (item.Id == 55 && !provider.Contains("ntfs") && !message.Contains("corrupt"))
                return true;
            if ((item.Id == 7000 || item.Id == 7001 || item.Id == 7026) &&
                !provider.Contains("service control manager") && !provider.Contains("scm"))
                return true;
            return false;
        }

        public static string Category(DiagnosticEvent item)
        {
            if (item.BugCheck != 0) return "Blue Screens";
            string provider = (item.Provider ?? "").ToLowerInvariant();
            string text = (provider + " " + (item.Message ?? "")).ToLowerInvariant();

            if (item.Id == 161) return "Blue Screens";
            if (item.Id == 1000 || item.Id == 1002 || item.Id == 1026) return "Application Errors";
            if (item.Log == "Application" && item.Id == 1001) return "Application Errors";
            bool whea = text.Contains("whea");
            if (whea || item.Id == 47) return "Hardware";
            bool kernelPower = provider.Contains("kernel-power");
            bool eventLogService = provider.Contains("eventlog");
            bool user32 = provider.Contains("user32");
            if ((item.Id == 41 && kernelPower) || (item.Id == 6008 && eventLogService))
                return "Unexpected Restarts";
            if (((item.Id == 42 || item.Id == 107) && kernelPower) ||
                (eventLogService && (item.Id == 6005 || item.Id == 6006 || item.Id == 6013)) ||
                (user32 && item.Id == 1074))
                return "System Activity";

            bool storageProvider = IsStorageProvider(provider);
            if (storageProvider || HasStorageKeyword(text))
                return "Storage";

            bool scm = provider.Contains("service control manager") || provider.Contains("scm");
            if (item.Id == 4101 || item.Id == 219 ||
                (scm && (item.Id == 7000 || item.Id == 7001 || item.Id == 7026)))
                return "Drivers & Services";
            if (IsErrorLevel(item.Level) || IsWarningLevel(item.Level))
                return "Drivers & Services";
            return "System Activity";
        }

        static bool HasStorageKeyword(string text)
        {
            for (int i = 0; i < StorageKeywords.Length; i++)
                if (text.Contains(StorageKeywords[i])) return true;
            return false;
        }

        static bool IsStorageProvider(string provider)
        {
            return provider.Contains("disk") || provider.Contains("storport") ||
                provider.Contains("nvme") || provider.Contains("ntfs") ||
                provider.Contains("volmgr") || provider.Contains("volume") ||
                provider.Contains("storahci") || provider.Contains("stornvme") ||
                provider.Contains("partmgr");
        }

        public static string Title(DiagnosticEvent item)
        {
            if (item.BugCheck != 0) return "Blue screen " + FormatCode(item.BugCheck);
            string provider = (item.Provider ?? "").ToLowerInvariant();
            string text = (provider + " " + (item.Message ?? "")).ToLowerInvariant();
            bool storage = IsStorageProvider(provider) || HasStorageKeyword(text);
            bool scm = provider.Contains("service control manager") || provider.Contains("scm");
            bool kernelPower = provider.Contains("kernel-power");
            bool eventLogService = provider.Contains("eventlog");
            bool user32 = provider.Contains("user32");

            if ((item.Id == 41 && kernelPower) || (item.Id == 6008 && eventLogService))
                return "Unexpected restart / power loss";
            if (item.Id == 1000) return "Application crash";
            if (item.Id == 1002) return "Application stopped responding";
            if (item.Id == 1026) return ".NET runtime error";
            if (item.Id == 1001)
                return item.Log == "Application" ? "Application crash report" : "Windows crash report (WER)";
            if (item.Id == 4101 || (text.Contains("display") && text.Contains("driver")))
                return "Display driver reset";
            if (item.Id == 47) return "Corrected hardware error (WHEA)";
            if (text.Contains("whea")) return "Hardware error (WHEA)";
            if (item.Id == 161) return "Crash dump could not be created";
            if (item.Id == 219) return "Driver failed to load";
            if (item.Id == 55 && (provider.Contains("ntfs") || text.Contains("corrupt")))
                return "NTFS corruption detected";
            if (item.Id == 98 && provider.Contains("ntfs"))
                return "NTFS volume health check";
            if (storage && item.Id == 51) return "Paging error";
            if (storage && (item.Id == 129 || item.Id == 153 || item.Id == 140))
                return "Storage I/O warning or reset";
            if (item.Id == 42 && kernelPower) return "System entered sleep";
            if (item.Id == 107 && kernelPower) return "System resumed from sleep";
            if (item.Id == 6005 && eventLogService) return "Windows started";
            if (item.Id == 6006 && eventLogService) return "Windows shut down cleanly";
            if (item.Id == 6013 && eventLogService) return "System uptime report";
            if (item.Id == 1074 && user32) return "Restart or shutdown requested";
            if (scm && (item.Id == 7000 || item.Id == 7001 || item.Id == 7026))
                return "Service or driver failed to start";
            if (storage && StorageEventIds.Contains(item.Id))
                return item.Id == 98 ? "NTFS volume health check" :
                    "Storage device/controller warning";
            if (IsErrorLevel(item.Level)) return "Windows system error";
            if (IsWarningLevel(item.Level)) return "Windows warning";
            return "Windows information event";
        }

        public static List<EventGroup> Group(IEnumerable<DiagnosticEvent> events)
        {
            Dictionary<string, EventGroup> groups = new Dictionary<string, EventGroup>(
                StringComparer.OrdinalIgnoreCase);
            foreach (DiagnosticEvent item in events)
            {
                string key = item.Category + "|" + item.Log + "|" + item.Provider + "|" +
                    item.Id + "|" + item.Title;
                EventGroup group;
                if (!groups.TryGetValue(key, out group))
                {
                    group = new EventGroup();
                    groups.Add(key, group);
                }
                group.Events.Add(item);
            }
            foreach (EventGroup group in groups.Values)
                group.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                    return b.Time.CompareTo(a.Time);
                });
            return groups.Values.OrderByDescending(g =>
                g.Latest == null ? DateTime.MinValue : g.Latest.Time).ToList();
        }

        public static bool IsErrorLevel(string level)
        {
            if (level == null) return false;
            return level.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                level.IndexOf("critical", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsWarningLevel(string level)
        {
            if (level == null) return false;
            return level.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
