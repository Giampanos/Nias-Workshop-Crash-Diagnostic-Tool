using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace NiasDiagnostic
{
    // Reads Event Viewer exports (.xml "Save Selected Events" / .evtx) and turns
    // event XML into plain labelled fields so the logs are easier to understand.
    public static class EventLogImporter
    {
        public const int MaxEvents = 8000;
        public const int RawXmlLimit = 16384;
        static readonly Regex Whitespace = new Regex("\\s+", RegexOptions.Compiled);
        static readonly Regex InlineWhitespace = new Regex("[ \\t\\f\\v]+", RegexOptions.Compiled);

        public static List<DiagnosticEvent> ReadFile(string path, out string note)
        {
            return ReadFileDetailed(path, out note).Events;
        }

        // Imports an XML export or EVTX file and returns diagnostic events plus
        // the filtered/routine events and structured coverage accounting.
        public static EventScanResult ReadFileDetailed(string path, out string note)
        {
            EventScanResult result = new EventScanResult();
            ScanCoverage coverage = result.Coverage;
            coverage.StartedUtc = DateTime.UtcNow;
            coverage.Source = "Imported file: " + (string.IsNullOrEmpty(path) ? "unknown" : Path.GetFileName(path));
            coverage.Mode = "Imported event log";
            note = "";
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                note = "The selected event log file was not found.";
                coverage.AddAccessIssue(note);
                coverage.CompletedUtc = DateTime.UtcNow;
                result.Note = note;
                return result;
            }
            string name = Path.GetFileName(path);
            try
            {
                if (LooksLikeXml(path))
                {
                    coverage.Mode = "Imported XML export";
                    ReadXml(path, result, ref note);
                }
                else
                {
                    coverage.Mode = "Imported EVTX log";
                    ReadEvtx(path, result, ref note);
                }
            }
            catch (Exception ex)
            {
                note = "Could not read " + name + ": " + ex.Message;
                coverage.AddAccessIssue(note);
                result.Note = note;
                coverage.CompletedUtc = DateTime.UtcNow;
                return result;
            }
            coverage.CompletedUtc = DateTime.UtcNow;
            result.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                int byTime = b.Time.CompareTo(a.Time);
                if (byTime != 0) return byTime;
                return b.RecordId.CompareTo(a.RecordId);
            });
            result.Filtered.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) {
                return b.Time.CompareTo(a.Time);
            });
            result.Note = note;
            return result;
        }

        static bool LooksLikeXml(string path)
        {
            using (StreamReader reader = new StreamReader(path, true))
            {
                int value;
                while ((value = reader.Read()) >= 0)
                {
                    if (char.IsWhiteSpace((char)value)) continue;
                    return value == '<';
                }
            }
            return false;
        }

        static void ReadXml(string path, EventScanResult result, ref string note)
        {
            ScanCoverage coverage = result.Coverage;
            string name = Path.GetFileName(path);
            ChannelCoverage channel = new ChannelCoverage {
                Channel = name, Scope = "All <Event> entries in the XML export", Status = "Read"
            };
            coverage.Channels.Add(channel);
            XmlDocument document = new XmlDocument();
            document.XmlResolver = null;
            document.Load(path);
            string fallbackLog = Path.GetFileNameWithoutExtension(path);
            int seen = 0;
            foreach (XmlNode node in document.GetElementsByTagName("*"))
            {
                XmlElement element = node as XmlElement;
                if (element == null || element.LocalName != "Event") continue;
                if (seen >= MaxEvents)
                {
                    channel.Truncated = true;
                    coverage.Truncated = true;
                    coverage.AddNote("The XML export reached the " + MaxEvents +
                        "-event import cap; the first " + MaxEvents + " events were checked.");
                    break;
                }
                seen++;
                coverage.RawEventsExamined++;
                channel.RawEvents++;
                DiagnosticEvent item = new DiagnosticEvent { Source = coverage.Source };
                if (!FillFromElement(item, element, fallbackLog, true)) continue;
                try { item.Details = BuildDetails(item, element); }
                catch { item.Details = ""; }
                string reasonCode, reason;
                if (!Scanner.FinalizeEvent(item, out reasonCode, out reason))
                {
                    result.Filtered.Add(item);
                    coverage.CountFiltered(reasonCode, reason);
                    channel.RoutineFiltered++;
                }
                else
                {
                    result.Events.Add(item);
                    coverage.DiagnosticEventsKept++;
                    channel.Kept++;
                }
            }
            if (seen == 0)
            {
                note = "No <Event> entries were found in " + name + ".";
                coverage.AddNote(note);
                return;
            }
            note = "Loaded " + result.Events.Count.ToString(CultureInfo.InvariantCulture) +
                " diagnostic event(s) from " + name +
                (result.Filtered.Count > 0 ? " (" + result.Filtered.Count.ToString(CultureInfo.InvariantCulture) +
                    " routine/non-diagnostic event(s) filtered)" : "") +
                (channel.Truncated ? " (first " + MaxEvents.ToString(CultureInfo.InvariantCulture) +
                    " events checked)" : "") + ".";
            if (channel.RawEvents == 0) channel.Status = "Read";
            else if (channel.Kept == 0 && channel.RoutineFiltered == 0) channel.Status = "No valid events";
        }

        static void ReadEvtx(string path, EventScanResult result, ref string note)
        {
            ScanCoverage coverage = result.Coverage;
            string name = Path.GetFileName(path);
            ChannelCoverage channel = new ChannelCoverage {
                Channel = name, Scope = "All events in the EVTX file", Status = "Read"
            };
            coverage.Channels.Add(channel);
            EventLogQuery query = new EventLogQuery(path, PathType.FilePath);
            int seen = 0;
            using (EventLogReader reader = new EventLogReader(query))
            {
                EventRecord record;
                while ((record = reader.ReadEvent()) != null)
                {
                    using (record)
                    {
                        if (seen >= MaxEvents)
                        {
                            channel.Truncated = true;
                            coverage.Truncated = true;
                            coverage.AddNote("The EVTX file reached the " + MaxEvents +
                                "-event import cap; the first " + MaxEvents + " events were checked.");
                            break;
                        }
                        seen++;
                        coverage.RawEventsExamined++;
                        channel.RawEvents++;
                        DiagnosticEvent item = Scanner.CreateFromRecord(record, null, coverage.Source);
                        string reasonCode, reason;
                        if (!Scanner.FinalizeEvent(item, out reasonCode, out reason))
                        {
                            result.Filtered.Add(item);
                            coverage.CountFiltered(reasonCode, reason);
                            channel.RoutineFiltered++;
                        }
                        else
                        {
                            result.Events.Add(item);
                            coverage.DiagnosticEventsKept++;
                            channel.Kept++;
                        }
                    }
                }
            }
            note = "Loaded " + result.Events.Count.ToString(CultureInfo.InvariantCulture) +
                " diagnostic event(s) from " + name +
                (result.Filtered.Count > 0 ? " (" + result.Filtered.Count.ToString(CultureInfo.InvariantCulture) +
                    " routine/non-diagnostic event(s) filtered)" : "") +
                (channel.Truncated ? " (first " + MaxEvents.ToString(CultureInfo.InvariantCulture) +
                    " events checked)" : "") + ".";
        }

        public static bool FillFromElement(DiagnosticEvent item, XmlElement element, string fallbackLog)
        {
            return FillFromElement(item, element, fallbackLog, true);
        }

        // Parses the complete <System> block plus EventData/UserData, RenderingInfo
        // and bounded raw XML. When RenderingInfo is missing, allowProviderFormat
        // tries local provider metadata before using the labelled fallback.
        public static bool FillFromElement(DiagnosticEvent item, XmlElement element,
            string fallbackLog, bool allowProviderFormat)
        {
            if (item == null || element == null) return false;
            XmlElement system = null, eventData = null, userData = null, rendering = null;
            foreach (XmlNode child in element.ChildNodes)
            {
                XmlElement el = child as XmlElement;
                if (el == null) continue;
                if (el.LocalName == "System") system = el;
                else if (el.LocalName == "EventData") eventData = el;
                else if (el.LocalName == "UserData") userData = el;
                else if (el.LocalName == "RenderingInfo") rendering = el;
            }
            if (system == null) return false;

            string channel = "", provider = "", level = "";
            int rawLevel = -1;
            int id = 0;
            bool idSeen = false;
            foreach (XmlNode child in system.ChildNodes)
            {
                XmlElement el = child as XmlElement;
                if (el == null) continue;
                string local = el.LocalName;
                if (local == "Provider")
                {
                    provider = el.GetAttribute("Name");
                }
                else if (local == "EventID")
                {
                    idSeen = true;
                    int.TryParse(el.InnerText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
                }
                else if (local == "Level")
                {
                    string raw = (el.InnerText ?? "").Trim();
                    if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out rawLevel))
                        level = LevelName(raw);
                    else
                        level = raw;
                }
                else if (local == "TimeCreated")
                {
                    DateTime utc;
                    if (TryParseSystemTime(el.GetAttribute("SystemTime"), out utc))
                    {
                        item.TimeUtc = utc;
                        item.Time = utc.ToLocalTime();
                    }
                }
                else if (local == "EventRecordID")
                {
                    long recordId;
                    if (long.TryParse(el.InnerText.Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out recordId)) item.RecordId = recordId;
                }
                else if (local == "Execution")
                {
                    int pid, tid;
                    if (int.TryParse(el.GetAttribute("ProcessID"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out pid)) item.ProcessId = pid;
                    if (int.TryParse(el.GetAttribute("ThreadID"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out tid)) item.ThreadId = tid;
                }
                else if (local == "Channel")
                {
                    channel = el.InnerText.Trim();
                }
                else if (local == "Computer")
                {
                    item.Computer = el.InnerText.Trim();
                }
                else if (local == "Security")
                {
                    item.UserSid = el.GetAttribute("UserID");
                }
                else if (local == "Keywords")
                {
                    item.Keywords = el.InnerText.Trim();
                }
                else if (local == "Task")
                {
                    item.Task = el.InnerText.Trim();
                }
                else if (local == "Opcode")
                {
                    item.Opcode = el.InnerText.Trim();
                }
                else if (local == "Version")
                {
                    item.Version = el.InnerText.Trim();
                }
                else if (local == "Correlation")
                {
                    item.ActivityId = el.GetAttribute("ActivityID");
                }
            }
            if (string.IsNullOrEmpty(provider) && id == 0 &&
                string.IsNullOrEmpty(item.Provider) && item.Id == 0) return false;

            if (!string.IsNullOrEmpty(channel))
                item.Log = channel;
            else if (string.IsNullOrEmpty(item.Log))
                item.Log = fallbackLog ?? "";
            if (!string.IsNullOrEmpty(provider))
                item.Provider = provider;
            else if (string.IsNullOrEmpty(item.Provider))
                item.Provider = "Windows";
            if (idSeen) item.Id = id;
            if (!string.IsNullOrEmpty(level))
                item.Level = level;
            else if (string.IsNullOrEmpty(item.Level))
                item.Level = "Information";
            if (rawLevel >= 0)
                item.Severity = EventSeverity.FromLevelNumber(rawLevel);
            else
                item.Severity = EventSeverity.Normalize(item.Level);

            string outerXml = "";
            try { outerXml = element.OuterXml ?? ""; } catch { outerXml = ""; }
            string bounded = BoundRawXml(outerXml);
            item.RawXml = bounded;
            item.RawXmlTruncated = outerXml.Length > bounded.Length;

            item.Data.Clear();
            item.StructuredFields.Clear();
            if (eventData != null)
            {
                int index = 0;
                foreach (XmlNode dataNode in eventData.ChildNodes)
                {
                    XmlElement data = dataNode as XmlElement;
                    if (data == null || data.LocalName != "Data") continue;
                    string value = data.InnerText ?? "";
                    string name = data.GetAttribute("Name");
                    item.Data.Add(value);
                    if (string.IsNullOrEmpty(name))
                        name = "Data[" + index.ToString(CultureInfo.InvariantCulture) + "]";
                    item.StructuredFields.Add(new StructuredField(name, value));
                    index++;
                }
            }
            bool hasEventData = item.Data.Count > 0;
            if (userData != null)
            {
                foreach (XmlNode leafNode in userData.SelectNodes(".//*"))
                {
                    XmlElement leaf = leafNode as XmlElement;
                    if (leaf == null || HasElementChild(leaf)) continue;
                    string value = leaf.InnerText ?? "";
                    item.StructuredFields.Add(new StructuredField(leaf.LocalName, value));
                    if (!hasEventData) item.Data.Add(value);
                }
            }

            string message = "";
            if (rendering != null)
            {
                foreach (XmlNode child in rendering.ChildNodes)
                {
                    XmlElement el = child as XmlElement;
                    if (el == null || el.LocalName != "Message") continue;
                    message = el.InnerText ?? "";
                    break;
                }
            }
            if (!string.IsNullOrEmpty(message))
            {
                item.Message = NormalizeMessageText(message);
            }
            else
            {
                string providerMessage = "";
                if (allowProviderFormat &&
                    ProviderMessageFormatter.TryFormat(item.Provider, item.Id, item.Data, out providerMessage))
                    item.Message = NormalizeMessageText(providerMessage);
                else if (item.Message == null)
                    item.Message = "";
            }
            if (string.IsNullOrEmpty(item.Message))
                item.Message = Scanner.FallbackMessage(item);
            return true;
        }

        static bool TryParseSystemTime(string stamp, out DateTime utc)
        {
            utc = DateTime.MinValue;
            if (string.IsNullOrEmpty(stamp)) return false;
            DateTime parsed;
            if (!DateTime.TryParse(stamp, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out parsed)) return false;
            if (parsed.Kind == DateTimeKind.Unspecified)
                utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            else
                utc = parsed.ToUniversalTime();
            utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            return true;
        }

        // Preserves line breaks while normalizing spaces/tabs and surrounding blank lines.
        public static string NormalizeMessageText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                lines[i] = InlineWhitespace.Replace(lines[i], " ").Trim();
            return string.Join("\n", lines).Trim('\n', ' ', '\t');
        }

        public static string BoundRawXml(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            if (xml.Length <= RawXmlLimit) return xml;
            const string marker = "\n<!-- RawXml truncated -->";
            int keep = Math.Max(0, RawXmlLimit - marker.Length);
            return xml.Substring(0, keep) + marker;
        }

        static string LevelName(string text)
        {
            int value;
            string trimmed = (text ?? "").Trim();
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                if (value == 1) return "Critical";
                if (value == 2) return "Error";
                if (value == 3) return "Warning";
                if (value == 4) return "Information";
                if (value == 5) return "Verbose";
                return "Information";
            }
            return trimmed.Length == 0 ? "Information" : trimmed;
        }

        static bool HasElementChild(XmlElement element)
        {
            foreach (XmlNode child in element.ChildNodes)
                if (child is XmlElement) return true;
            return false;
        }

        public static string BuildDetails(DiagnosticEvent item, string xml)
        {
            if (string.IsNullOrEmpty(xml)) return BuildDetails(item, (XmlElement)null);
            try
            {
                XmlDocument document = new XmlDocument();
                document.XmlResolver = null;
                document.LoadXml(xml);
                XmlElement root = document.DocumentElement;
                if (root == null || root.LocalName != "Event") return BuildDetails(item, (XmlElement)null);
                return BuildDetails(item, root);
            }
            catch
            {
                return BuildDetails(item, (XmlElement)null);
            }
        }

        public static string BuildDetails(DiagnosticEvent item, XmlElement eventElement)
        {
            List<KeyValuePair<string, string>> fields = new List<KeyValuePair<string, string>>();
            CollectNamedFields(eventElement, fields);
            if (item != null)
            {
                string serviceDetails = BuildServiceOrDriverDetails(item, fields);
                if (serviceDetails != null) return serviceDetails;
                string specific = EventDetails.Build(item, eventElement, fields);
                if (!string.IsNullOrEmpty(specific)) return specific;
            }
            return EventDetails.BuildGeneric(item, eventElement, fields);
        }

        static string BuildServiceOrDriverDetails(DiagnosticEvent item,
            List<KeyValuePair<string, string>> fields)
        {
            string provider = (item.Provider ?? "").ToLowerInvariant();
            bool scm = provider.Contains("service control manager") || provider.Contains("scm");
            if (scm && (item.Id == 7000 || item.Id == 7001 || item.Id == 7026))
                return BuildScmDetails(item, fields);
            if (item.Id == 219 && provider.Contains("kernel-pnp"))
                return BuildPnpDriverDetails(item, fields);
            return null;
        }

        static string BuildScmDetails(DiagnosticEvent item,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            if (item.Id == 7026)
            {
                string rawNames = FieldValue(fields, item, "param1", 0);
                string[] names = ServiceLookup.SplitNames(rawNames);
                if (names.Length == 0) return null;
                for (int i = 0; i < names.Length; i++)
                {
                    sb.AppendLine("Failed service/driver: " + names[i]);
                    AppendServiceDetails(sb, "Service/driver", names[i]);
                }
                return sb.ToString().TrimEnd();
            }
            if (item.Id == 7000)
            {
                string service = ServiceLookup.CleanName(FieldValue(fields, item, "param1", 0));
                string error = FieldValue(fields, item, "param2", 1);
                if (service.Length == 0 && string.IsNullOrEmpty(error)) return null;
                if (service.Length > 0)
                {
                    sb.AppendLine("Failed service: " + service);
                    AppendServiceDetails(sb, "Service", service);
                }
                string errorText = EventDetails.FormatErrorText(error);
                if (errorText.Length > 0) sb.AppendLine("Error: " + errorText);
                return sb.ToString().TrimEnd();
            }
            string affected = ServiceLookup.CleanName(FieldValue(fields, item, "param1", 0));
            string dependency = ServiceLookup.CleanName(FieldValue(fields, item, "param2", 1));
            string dependencyError = FieldValue(fields, item, "param3", 2);
            if (affected.Length == 0 && dependency.Length == 0 &&
                string.IsNullOrEmpty(dependencyError)) return null;
            if (affected.Length > 0)
            {
                sb.AppendLine("Affected service: " + affected);
                AppendServiceDetails(sb, "Service", affected);
            }
            if (dependency.Length > 0)
            {
                sb.AppendLine("Failed dependency service: " + dependency);
                AppendServiceDetails(sb, "Service", dependency);
            }
            string dependencyErrorText = EventDetails.FormatErrorText(dependencyError);
            if (dependencyErrorText.Length > 0) sb.AppendLine("Error: " + dependencyErrorText);
            return sb.ToString().TrimEnd();
        }

        static string BuildPnpDriverDetails(DiagnosticEvent item,
            List<KeyValuePair<string, string>> fields)
        {
            string rawFailure = FieldValue(fields, item, "FailureName", -1);
            string device = FieldValue(fields, item, "DriverName", -1);
            string status = FieldValue(fields, item, "Status", -1);
            if (rawFailure.Length == 0 && device.Length == 0 && status.Length == 0)
                return null;
            string driver = ServiceLookup.CleanName(rawFailure);
            if (driver.Length == 0 && !string.IsNullOrEmpty(item.Message))
            {
                Match match = Regex.Match(item.Message, @"\\Driver\\([^\s]+)",
                    RegexOptions.IgnoreCase);
                if (match.Success) driver = ServiceLookup.CleanName(match.Groups[1].Value);
            }
            StringBuilder sb = new StringBuilder();
            if (driver.Length > 0)
            {
                sb.AppendLine("Failed driver: " + driver);
                AppendServiceDetails(sb, "Driver", driver);
            }
            if (!string.IsNullOrEmpty(device))
            {
                sb.AppendLine("Device: " + CleanValue(device));
                DeviceLookup.DeviceInfo deviceInfo = DeviceLookup.Find(device);
                if (deviceInfo != null && deviceInfo.Found)
                {
                    if (!string.IsNullOrEmpty(deviceInfo.Name))
                        sb.AppendLine("Device name: " + EventDetails.CleanText(deviceInfo.Name, 300));
                    if (!string.IsNullOrEmpty(deviceInfo.Location))
                        sb.AppendLine("Device location: " + EventDetails.CleanText(deviceInfo.Location, 300));
                    if (!string.IsNullOrEmpty(deviceInfo.Service))
                        sb.AppendLine("Device driver service: " + EventDetails.CleanText(deviceInfo.Service, 120));
                }
            }
            string statusText = EventDetails.FormatStatus(status);
            if (statusText.Length > 0) sb.AppendLine("Status: " + statusText);
            return sb.ToString().TrimEnd();
        }

        static string FieldValue(List<KeyValuePair<string, string>> fields,
            DiagnosticEvent item, string key, int fallbackIndex)
        {
            for (int i = 0; i < fields.Count; i++)
            {
                if (string.Equals(fields[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return fields[i].Value ?? "";
            }
            if (item != null && item.Data != null && fallbackIndex >= 0 &&
                fallbackIndex < item.Data.Count)
                return item.Data[fallbackIndex] ?? "";
            return "";
        }

        static void AppendServiceDetails(StringBuilder sb, string label, string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            ServiceLookup.ServiceInfo info = ServiceLookup.Find(name);
            sb.AppendLine(label + " details: " + ServiceLookup.Describe(info));
            if (info.Found && !string.IsNullOrEmpty(info.Description) &&
                !string.Equals(info.Description, info.DisplayName, StringComparison.OrdinalIgnoreCase))
                sb.AppendLine(label + " description: " + info.Description);
        }

        static void CollectNamedFields(XmlElement eventElement, List<KeyValuePair<string, string>> fields)
        {
            if (eventElement == null) return;
            foreach (XmlNode child in eventElement.ChildNodes)
            {
                XmlElement section = child as XmlElement;
                if (section == null) continue;
                if (section.LocalName == "EventData")
                {
                    foreach (XmlNode dataNode in section.ChildNodes)
                    {
                        XmlElement data = dataNode as XmlElement;
                        if (data == null || data.LocalName != "Data") continue;
                        string name = data.GetAttribute("Name");
                        if (!string.IsNullOrEmpty(name))
                            fields.Add(new KeyValuePair<string, string>(name, data.InnerText ?? ""));
                    }
                }
                else if (section.LocalName == "UserData")
                {
                    foreach (XmlNode leafNode in section.SelectNodes(".//*"))
                    {
                        XmlElement leaf = leafNode as XmlElement;
                        if (leaf == null || HasElementChild(leaf)) continue;
                        fields.Add(new KeyValuePair<string, string>(leaf.LocalName, leaf.InnerText ?? ""));
                    }
                }
            }
        }

        public static string FindField(string details, string label)
        {
            if (string.IsNullOrEmpty(details) || string.IsNullOrEmpty(label)) return "";
            string prefix = label + ":";
            foreach (string line in details.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return trimmed.Substring(prefix.Length).Trim();
            }
            return "";
        }

        static string CleanValue(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string cleaned = Whitespace.Replace(value, " ").Trim();
            if (cleaned.Length > 320) cleaned = cleaned.Substring(0, 317) + "...";
            return cleaned;
        }
    }
}
