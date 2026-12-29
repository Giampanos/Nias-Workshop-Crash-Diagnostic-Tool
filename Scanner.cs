using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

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

        // Optional channels read only when the user enables the broad scan.
        static readonly string[] ExtendedChannels = {
            "Setup",
            "Microsoft-Windows-Kernel-Boot/Operational",
            "Microsoft-Windows-Kernel-PnP/Configuration",
            "Microsoft-Windows-Storage-Storport/Operational",
            "Microsoft-Windows-Ntfs/Operational"
        };

        static readonly string[] StorageKeywords = {
            "disk", "nvme", "storport", "storage", "ntfs", "volume"
        };

        static readonly Regex NamedBugCheck = new Regex(
            @"(?:BugcheckCode|BugCheckCode|bugcheck code|bug check code|bugcheck was|bug check was|stop code)" +
            @"\s*[:=]?\s*(0x[0-9A-Fa-f]{1,8}|\d{1,10})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex HexToken = new Regex("0x[0-9A-Fa-f]{1,16}", RegexOptions.Compiled);

        const int BatchSize = 16;
        const int PerQueryCap = 2500;
        const int FallbackDataCap = 32;

        sealed class ScanState
        {
            public readonly EventScanResult Result = new EventScanResult();
            public readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> Problems = new List<string>();
        }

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
            return ReadEventsDetailed(minutes, false, cancelled, out note).Events;
        }

        public static EventScanResult ReadEventsDetailed(int minutes, bool broadScan,
            Func<bool> cancelled, out string note)
        {
            ScanState state = new ScanState();
            ScanCoverage coverage = state.Result.Coverage;
            coverage.Source = broadScan
                ? "Live Windows event logs (broad scan)"
                : "Live Windows event logs";
            coverage.Mode = broadScan
                ? "Broad scan: System + Application critical/error/warning and high-signal IDs, plus optional diagnostic channels (Critical/Error/Warning levels)"
                : "Standard scan: System + Application high-signal event IDs";
            coverage.RequestedMinutes = minutes;
            coverage.BroadScan = broadScan;
            coverage.StartedUtc = DateTime.UtcNow;

            ReadLog("System", SystemEventIds, minutes, "High-signal IDs", false, state, cancelled);
            if (!IsCancelled(cancelled))
                ReadLog("Application", ApplicationEventIds, minutes, "High-signal IDs", false, state, cancelled);

            if (broadScan && !IsCancelled(cancelled))
            {
                string levelXpath = BuildLevelXPath(minutes);
                ReadQuery("System", levelXpath, "Critical/Error/Warning levels", false, state, cancelled);
                if (!IsCancelled(cancelled))
                    ReadQuery("Application", levelXpath, "Critical/Error/Warning levels", false, state, cancelled);
                for (int i = 0; i < ExtendedChannels.Length && !IsCancelled(cancelled); i++)
                    ReadQuery(ExtendedChannels[i], levelXpath, "Critical/Error/Warning levels", true, state, cancelled);
            }

            coverage.CompletedUtc = DateTime.UtcNow;
            note = string.Join(" ", state.Problems.ToArray());
            if (IsCancelled(cancelled))
                coverage.AddNote("Scan was cancelled before completion.");
            state.Result.Note = note;
            state.Result.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                int byTime = b.Time.CompareTo(a.Time);
                if (byTime != 0) return byTime;
                return b.RecordId.CompareTo(a.RecordId);
            });
            state.Result.Filtered.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                int byTime = b.Time.CompareTo(a.Time);
                if (byTime != 0) return byTime;
                return b.RecordId.CompareTo(a.RecordId);
            });
            return state.Result;
        }

        static bool IsCancelled(Func<bool> cancelled)
        {
            return cancelled != null && cancelled();
        }

        static string BuildLevelXPath(int minutes)
        {
            return "*[System[TimeCreated[timediff(@SystemTime) <= " +
                (minutes * 60000L).ToString(CultureInfo.InvariantCulture) +
                "] and (Level=1 or Level=2 or Level=3)]]";
        }

        static void ReadLog(string logName, int[] ids, int minutes, string scope, bool optionalChannel,
            ScanState state, Func<bool> cancelled)
        {
            // Windows caps the number of EventID terms in one XPath query, so read
            // the list in small batches and merge them (deduplicating by record ID).
            for (int offset = 0; offset < ids.Length && !IsCancelled(cancelled); offset += BatchSize)
            {
                int count = Math.Min(BatchSize, ids.Length - offset);
                int[] batch = new int[count];
                Array.Copy(ids, offset, batch, 0, count);
                string idFilter = string.Join(" or ", batch.Select(id =>
                    "EventID=" + id.ToString(CultureInfo.InvariantCulture)).ToArray());
                string xpath = "*[System[TimeCreated[timediff(@SystemTime) <= " +
                    (minutes * 60000L).ToString(CultureInfo.InvariantCulture) +
                    "] and (" + idFilter + ")]]";
                ReadQuery(logName, xpath, scope, optionalChannel, state, cancelled);
            }
        }

        static ChannelCoverage GetChannelCoverage(ScanCoverage coverage, string logName, string scope)
        {
            for (int i = 0; i < coverage.Channels.Count; i++)
            {
                ChannelCoverage existing = coverage.Channels[i];
                if (string.Equals(existing.Channel, logName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(existing.Scope, scope, StringComparison.OrdinalIgnoreCase))
                    return existing;
            }
            ChannelCoverage added = new ChannelCoverage {
                Channel = logName, Scope = scope, Status = "Read"
            };
            coverage.Channels.Add(added);
            return added;
        }

        static void ReadQuery(string logName, string xpath, string scope, bool optionalChannel,
            ScanState state, Func<bool> cancelled)
        {
            ScanCoverage coverage = state.Result.Coverage;
            ChannelCoverage channel = GetChannelCoverage(coverage, logName, scope);
            try
            {
                EventLogQuery query = new EventLogQuery(logName, PathType.LogName, xpath);
                using (EventLogReader reader = new EventLogReader(query))
                {
                    int fetched = 0;
                    EventRecord record;
                    while (!IsCancelled(cancelled) && fetched < PerQueryCap &&
                        (record = reader.ReadEvent()) != null)
                    {
                        fetched++;
                        using (record)
                        {
                            DiagnosticEvent item = CreateFromRecord(record, logName, coverage.Source);
                            string identity = EventIdentity(item);
                            if (!state.Seen.Add(identity)) continue;
                            coverage.RawEventsExamined++;
                            channel.RawEvents++;
                            string reasonCode, reason;
                            if (!FinishLiveEvent(item, out reasonCode, out reason))
                            {
                                state.Result.Filtered.Add(item);
                                coverage.CountFiltered(reasonCode, reason);
                                channel.RoutineFiltered++;
                            }
                            else
                            {
                                state.Result.Events.Add(item);
                                coverage.DiagnosticEventsKept++;
                                channel.Kept++;
                            }
                        }
                    }
                    if (!IsCancelled(cancelled) && fetched >= PerQueryCap)
                    {
                        // Peek once to distinguish "exactly at the cap" from actual truncation.
                        EventRecord extra = reader.ReadEvent();
                        if (extra != null)
                        {
                            using (extra) { }
                            channel.Truncated = true;
                            coverage.Truncated = true;
                            coverage.AddNote(logName + " (" + scope + ") reached the " +
                                PerQueryCap.ToString(CultureInfo.InvariantCulture) +
                                "-event per-query cap; older matching events may be missing.");
                        }
                    }
                }
                if (channel.RawEvents == 0)
                {
                    channel.Status = "Read";
                    channel.Note = "No matching events in the selected window.";
                }
                else
                {
                    channel.Status = "Read";
                }
            }
            catch (UnauthorizedAccessException)
            {
                string text = "Access to the " + logName + " log was denied.";
                channel.Status = "Access denied";
                channel.Note = text;
                AddProblem(state.Problems, text);
                coverage.AddAccessIssue(text);
            }
            catch (EventLogNotFoundException)
            {
                if (optionalChannel)
                {
                    channel.Status = "Not present";
                    channel.Note = "Optional channel was not found; skipped.";
                }
                else
                {
                    string text = "The " + logName + " log was not found.";
                    channel.Status = "Not found";
                    channel.Note = text;
                    AddProblem(state.Problems, text);
                    coverage.AddAccessIssue(text);
                }
            }
            catch (Exception ex)
            {
                string text = "The " + logName + " log could not be read: " + ex.Message;
                channel.Status = optionalChannel ? "Unavailable" : "Error";
                channel.Note = text;
                AddProblem(state.Problems, text);
                coverage.AddAccessIssue(text);
            }
        }

        static string EventIdentity(DiagnosticEvent item)
        {
            if (item.RecordId > 0)
                return (item.Log ?? "") + "|" + item.RecordId.ToString(CultureInfo.InvariantCulture);
            return (item.Log ?? "") + "|" + (item.Provider ?? "") + "|" +
                item.Id.ToString(CultureInfo.InvariantCulture) + "|" +
                item.TimeUtc.Ticks.ToString(CultureInfo.InvariantCulture) + "|" +
                (item.Message ?? "");
        }

        static void AddProblem(List<string> problems, string text)
        {
            if (!problems.Contains(text)) problems.Add(text);
        }

        // Finishes a live event: bug-check parsing, canonical severity, routine
        // rules, category/title and dump-path extraction. Returns false when the
        // event is filtered (the caller records the returned reason).
        public static bool FinishLiveEvent(DiagnosticEvent item, out string reasonCode, out string reason)
        {
            return PrepareEvent(item, out reasonCode, out reason);
        }

        // Builds a DiagnosticEvent from a live record, including labelled fields
        // read from the event XML. Imported .evtx files use the same path.
        public static DiagnosticEvent CreateFromRecord(EventRecord record, string defaultLog)
        {
            return CreateFromRecord(record, defaultLog, "Live Windows event log");
        }

        public static DiagnosticEvent CreateFromRecord(EventRecord record, string defaultLog, string source)
        {
            DiagnosticEvent item = new DiagnosticEvent();
            string fallbackLog = string.IsNullOrEmpty(defaultLog)
                ? (record.LogName ?? "Imported") : defaultLog;
            item.Log = fallbackLog;
            item.Provider = record.ProviderName ?? "Windows";
            item.Id = record.Id;
            item.Level = record.LevelDisplayName ?? "Information";
            item.Severity = EventSeverity.Normalize(item.Level);
            item.Source = string.IsNullOrEmpty(source) ? "Live Windows event log" : source;
            if (record.TimeCreated.HasValue)
            {
                item.Time = record.TimeCreated.Value.ToLocalTime();
                item.TimeUtc = DateTime.SpecifyKind(record.TimeCreated.Value.ToUniversalTime(), DateTimeKind.Utc);
            }
            try { if (record.RecordId.HasValue) item.RecordId = record.RecordId.Value; } catch { }
            try { if (record.ProcessId.HasValue) item.ProcessId = record.ProcessId.Value; } catch { }
            try { if (record.ThreadId.HasValue) item.ThreadId = record.ThreadId.Value; } catch { }
            try { if (record.UserId != null) item.UserSid = record.UserId.Value; } catch { }
            try { if (record.ActivityId.HasValue) item.ActivityId = record.ActivityId.Value.ToString(); } catch { }
            try
            {
                if (record.Keywords.HasValue)
                    item.Keywords = "0x" + ((ulong)record.Keywords.Value).ToString("X", CultureInfo.InvariantCulture);
            }
            catch { }
            try { if (record.Task.HasValue) item.Task = record.Task.Value.ToString(CultureInfo.InvariantCulture); } catch { }
            try { if (record.Opcode.HasValue) item.Opcode = record.Opcode.Value.ToString(); } catch { }
            try { if (record.Version.HasValue) item.Version = record.Version.Value.ToString(CultureInfo.InvariantCulture); } catch { }

            string xml = null;
            try { xml = record.ToXml(); } catch { xml = null; }
            bool filledFromXml = false;
            if (!string.IsNullOrEmpty(xml))
            {
                try
                {
                    XmlDocument document = new XmlDocument();
                    document.XmlResolver = null;
                    document.LoadXml(xml);
                    XmlElement root = document.DocumentElement;
                    if (root != null && root.LocalName == "Event")
                        filledFromXml = EventLogImporter.FillFromElement(item, root, fallbackLog, false);
                }
                catch
                {
                    filledFromXml = false;
                }
            }

            if (!filledFromXml)
            {
                // The reader's typed properties are the fallback when ToXml fails.
                string rawXml = EventLogImporter.BoundRawXml(xml);
                item.RawXml = rawXml;
                item.RawXmlTruncated = !string.IsNullOrEmpty(xml) && rawXml.Length < xml.Length;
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
                            string text = Convert.ToString(value, CultureInfo.InvariantCulture);
                            item.Data.Add(text);
                            item.StructuredFields.Add(new StructuredField("Data[" + (item.Data.Count - 1) + "]", text));
                        }
                        if (item.Data.Count >= FallbackDataCap) break;
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(item.Provider)) item.Provider = record.ProviderName ?? "Windows";
            if (item.Id == 0) item.Id = record.Id;
            if (string.IsNullOrEmpty(item.Level)) item.Level = record.LevelDisplayName ?? "Information";
            if (item.Time == DateTime.MinValue && record.TimeCreated.HasValue)
            {
                item.Time = record.TimeCreated.Value.ToLocalTime();
                item.TimeUtc = DateTime.SpecifyKind(record.TimeCreated.Value.ToUniversalTime(), DateTimeKind.Utc);
            }
            if (item.RecordId == 0)
            {
                try { if (record.RecordId.HasValue) item.RecordId = record.RecordId.Value; } catch { }
            }
            if (string.IsNullOrEmpty(item.Severity) || item.Severity == EventSeverity.Unknown)
                item.Severity = EventSeverity.Normalize(item.Level);

            string description = "";
            try { description = record.FormatDescription() ?? ""; } catch { description = ""; }
            if (!string.IsNullOrEmpty(description))
                item.Message = EventLogImporter.NormalizeMessageText(description);
            else if (string.IsNullOrEmpty(item.Message) || !filledFromXml ||
                item.Message.StartsWith((item.Provider ?? "") + " (event ", StringComparison.Ordinal))
            {
                string providerMessage;
                if (ProviderMessageFormatter.TryFormat(item.Provider, item.Id, item.Data, out providerMessage))
                    item.Message = EventLogImporter.NormalizeMessageText(providerMessage);
            }
            if (string.IsNullOrEmpty(item.Message))
                item.Message = FallbackMessage(item);
            try { item.Details = EventLogImporter.BuildDetails(item, xml); }
            catch { item.Details = ""; }
            return item;
        }

        // Finishes classification for an event read from an exported log file.
        // Returns false for routine/non-diagnostic events; reasonCode/reason explain
        // why when false.
        public static bool FinalizeEvent(DiagnosticEvent item)
        {
            string code, reason;
            return FinalizeEvent(item, out code, out reason);
        }

        public static bool FinalizeEvent(DiagnosticEvent item, out string reasonCode, out string reason)
        {
            reasonCode = "";
            reason = "";
            if (!PrepareEvent(item, out reasonCode, out reason)) return false;
            if (!IsRelevantImported(item))
            {
                reasonCode = "not-diagnostic";
                reason = "The event is not a recognized crash, restart, hardware, storage, application-crash, service/driver, or error/warning event.";
                MarkRoutine(item, reasonCode, reason);
                return false;
            }
            return true;
        }

        static bool PrepareEvent(DiagnosticEvent item, out string reasonCode, out string reason)
        {
            reasonCode = "";
            reason = "";
            if (item == null) return false;
            ApplyBugCheck(item);
            string previousSeverity = item.Severity;
            item.Severity = EventSeverity.Normalize(item.Level);
            if (item.Severity == EventSeverity.Unknown && !string.IsNullOrEmpty(previousSeverity))
                item.Severity = EventSeverity.Normalize(previousSeverity);
            item.Category = Category(item);
            item.Title = Title(item);
            RoutineDecision decision = RoutineFilter.Evaluate(item);
            if (decision.Filtered)
            {
                MarkRoutine(item, decision.Code, decision.Reason);
                reasonCode = decision.Code;
                reason = decision.Reason;
                return false;
            }
            if (string.IsNullOrEmpty(item.DumpPath))
                item.DumpPath = ExtractDumpPath(item);
            return true;
        }

        static void MarkRoutine(DiagnosticEvent item, string code, string reason)
        {
            if (item == null) return;
            item.IsRoutine = true;
            item.RoutineReasonCode = string.IsNullOrEmpty(code) ? "filtered" : code;
            item.RoutineReason = reason ?? "";
        }

        static string ExtractDumpPath(DiagnosticEvent item)
        {
            if (item == null || string.IsNullOrEmpty(item.Details)) return "";
            string path = EventLogImporter.FindField(item.Details, "Crash Dump File");
            if (path.Length == 0) path = EventLogImporter.FindField(item.Details, "Dump File");
            if (path.Length == 0) path = EventLogImporter.FindField(item.Details, "Dump Path");
            if (path.Length == 0) path = EventLogImporter.FindField(item.Details, "Dump file");
            if (path.Length == 0) return "";
            if (path.Length > 500) path = path.Substring(0, 500);
            return path;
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
            if (item == null) return "";
            string text = (item.Provider ?? "Windows") + " (event " + item.Id + ")";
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

            if (item.Id == 41 && provider.Contains("kernel-power"))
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
                string key = EventSignature.GroupKey(item);
                EventGroup group;
                if (!groups.TryGetValue(key, out group))
                {
                    group = new EventGroup { Key = key };
                    groups.Add(key, group);
                }
                group.Events.Add(item);
            }
            foreach (EventGroup group in groups.Values)
            {
                group.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                    int byTime = b.Time.CompareTo(a.Time);
                    if (byTime != 0) return byTime;
                    return b.RecordId.CompareTo(a.RecordId);
                });
                if (group.Latest != null)
                {
                    group.Signature = EventSignature.SignatureLabel(group.Latest);
                    group.PayloadSummary = EventSignature.PayloadSummary(group.Latest, 4);
                }
            }
            return groups.Values.OrderByDescending(g =>
                g.Latest == null ? DateTime.MinValue : g.Latest.Time).ToList();
        }

        // Accounts for dump events added after the log scan by DumpProbe. These
        // are not event-log records, so they get their own coverage channel and
        // a note rather than being folded into RawEventsExamined.
        public static void RecordDumpProbe(ScanCoverage coverage, int dumpCount, string dumpNote)
        {
            if (coverage == null) return;
            ChannelCoverage channel = new ChannelCoverage {
                Channel = "Crash dump folders",
                Scope = "Dump-folder probe (header-only read)",
                RawEvents = Math.Max(0, dumpCount),
                Kept = Math.Max(0, dumpCount),
                Status = "Probed",
                Note = dumpNote ?? ""
            };
            coverage.Channels.Add(channel);
            if (dumpCount > 0)
            {
                coverage.AddNote("Crash-dump probe added " + dumpCount +
                    " crash-dump event(s) from the configured dump folders (header-only read; timestamp is the dump file's modified time converted to UTC).");
            }
            if (!string.IsNullOrEmpty(dumpNote) &&
                dumpNote.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                coverage.AddAccessIssue(dumpNote);
            }
            else if (dumpCount == 0 && !string.IsNullOrEmpty(dumpNote))
            {
                coverage.AddNote("Crash-dump probe: " + dumpNote);
            }
        }

        public static bool IsErrorLevel(string level)
        {
            return EventSeverity.IsErrorLevel(level);
        }

        public static bool IsWarningLevel(string level)
        {
            return EventSeverity.IsWarningLevel(level);
        }
    }
}
