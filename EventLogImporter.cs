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
        static readonly Regex Whitespace = new Regex("\\s+", RegexOptions.Compiled);

        public static List<DiagnosticEvent> ReadFile(string path, out string note)
        {
            note = "";
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                note = "The selected event log file was not found.";
                return new List<DiagnosticEvent>();
            }
            List<DiagnosticEvent> result = new List<DiagnosticEvent>();
            string name = Path.GetFileName(path);
            try
            {
                if (LooksLikeXml(path)) ReadXml(path, result, ref note);
                else ReadEvtx(path, result, ref note);
            }
            catch (Exception ex)
            {
                note = "Could not read " + name + ": " + ex.Message;
                return result;
            }
            return result.OrderByDescending(e => e.Time).ToList();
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

        static void ReadXml(string path, List<DiagnosticEvent> result, ref string note)
        {
            XmlDocument document = new XmlDocument();
            document.XmlResolver = null;
            document.Load(path);
            string fallbackLog = Path.GetFileNameWithoutExtension(path);
            int seen = 0;
            foreach (XmlNode node in document.GetElementsByTagName("*"))
            {
                XmlElement element = node as XmlElement;
                if (element == null || element.LocalName != "Event") continue;
                seen++;
                if (seen > MaxEvents) break;
                DiagnosticEvent item = new DiagnosticEvent();
                if (!FillFromElement(item, element, fallbackLog)) continue;
                item.Details = BuildDetails(item, element);
                if (!Scanner.FinalizeEvent(item)) continue;
                result.Add(item);
            }
            string name = Path.GetFileName(path);
            if (seen == 0)
            {
                note = "No <Event> entries were found in " + name + ".";
                return;
            }
            note = "Loaded " + result.Count.ToString(CultureInfo.InvariantCulture) +
                " diagnostic event(s) from " + name +
                (seen > MaxEvents ? " (first " + MaxEvents.ToString(CultureInfo.InvariantCulture) +
                    " events checked)" : "") + ".";
        }

        static void ReadEvtx(string path, List<DiagnosticEvent> result, ref string note)
        {
            EventLogQuery query = new EventLogQuery(path, PathType.FilePath);
            int seen = 0;
            using (EventLogReader reader = new EventLogReader(query))
            {
                EventRecord record;
                while ((record = reader.ReadEvent()) != null && seen < MaxEvents)
                {
                    using (record)
                    {
                        seen++;
                        DiagnosticEvent item = Scanner.CreateFromRecord(record, null);
                        if (!Scanner.FinalizeEvent(item)) continue;
                        result.Add(item);
                    }
                }
            }
            note = "Loaded " + result.Count.ToString(CultureInfo.InvariantCulture) +
                " diagnostic event(s) from " + Path.GetFileName(path) + ".";
        }

        static bool FillFromElement(DiagnosticEvent item, XmlElement element, string fallbackLog)
        {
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
            int id = 0;
            DateTime time = DateTime.MinValue;
            foreach (XmlNode child in system.ChildNodes)
            {
                XmlElement el = child as XmlElement;
                if (el == null) continue;
                if (el.LocalName == "Provider")
                {
                    provider = el.GetAttribute("Name");
                }
                else if (el.LocalName == "EventID")
                {
                    int.TryParse(el.InnerText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
                }
                else if (el.LocalName == "Level")
                {
                    level = LevelName(el.InnerText);
                }
                else if (el.LocalName == "TimeCreated")
                {
                    string stamp = el.GetAttribute("SystemTime");
                    DateTime parsed;
                    if (!string.IsNullOrEmpty(stamp) && DateTime.TryParse(stamp,
                        CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                        time = parsed.Kind == DateTimeKind.Utc ? parsed.ToLocalTime() : parsed;
                }
                else if (el.LocalName == "Channel")
                {
                    channel = el.InnerText.Trim();
                }
            }
            if (string.IsNullOrEmpty(provider) && id == 0) return false;
            item.Log = string.IsNullOrEmpty(channel) ? fallbackLog : channel;
            item.Provider = string.IsNullOrEmpty(provider) ? "Windows" : provider;
            item.Id = id;
            item.Level = string.IsNullOrEmpty(level) ? "Information" : level;
            item.Time = time;
            if (eventData != null)
            {
                foreach (XmlNode dataNode in eventData.ChildNodes)
                {
                    XmlElement data = dataNode as XmlElement;
                    if (data == null || data.LocalName != "Data") continue;
                    item.Data.Add(data.InnerText ?? "");
                }
            }
            if (userData != null && item.Data.Count == 0)
            {
                foreach (XmlNode leafNode in userData.SelectNodes(".//*"))
                {
                    XmlElement leaf = leafNode as XmlElement;
                    if (leaf == null || HasElementChild(leaf)) continue;
                    item.Data.Add(leaf.InnerText ?? "");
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
            item.Message = string.IsNullOrEmpty(message)
                ? Scanner.FallbackMessage(item)
                : Whitespace.Replace(message, " ").Trim();
            return true;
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
            List<string> seen = new List<string>();
            StringBuilder sb = new StringBuilder();
            int count = 0;
            for (int i = 0; i < fields.Count && count < 20; i++)
            {
                string name = FriendlyName(fields[i].Key);
                string raw = CleanValue(fields[i].Value);
                if (name.Length == 0 || raw.Length == 0 || IsZeroLike(raw) || seen.Contains(name)) continue;
                seen.Add(name);
                if (name.IndexOf("Exception Code", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string hint = ExceptionHint(raw);
                    if (hint.Length > 0) raw += " (" + hint + ")";
                }
                sb.AppendLine(name + ": " + raw);
                count++;
            }
            if (count == 0 && item != null && item.Data != null)
            {
                for (int i = 0; i < item.Data.Count && count < 16; i++)
                {
                    string raw = CleanValue(item.Data[i]);
                    if (raw.Length == 0 || IsZeroLike(raw)) continue;
                    string name = PositionalLabel(item, i);
                    if (string.IsNullOrEmpty(name))
                        name = "Data " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    if (seen.Contains(name)) continue;
                    seen.Add(name);
                    if (name.IndexOf("Exception Code", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string hint = ExceptionHint(raw);
                        if (hint.Length > 0) raw += " (" + hint + ")";
                    }
                    sb.AppendLine(name + ": " + raw);
                    count++;
                }
            }
            return sb.ToString().TrimEnd();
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

        static string PositionalLabel(DiagnosticEvent item, int index)
        {
            string provider = (item.Provider ?? "").ToLowerInvariant();
            if (item.Id == 41 && provider.Contains("kernel-power"))
            {
                string[] names = {
                    "Bugcheck Code", "Bugcheck Parameter 1", "Bugcheck Parameter 2",
                    "Bugcheck Parameter 3", "Bugcheck Parameter 4", "Sleep In Progress",
                    "Power Button Timestamp", "Boot App Status", "Checkpoint",
                    "Connected Standby In Progress", "System Sleep Transitions To On",
                    "Cs Entry Scenario Instance Id", "Bugcheck Info From EFI", "Checkpoint Status"
                };
                return index < names.Length ? names[index] : null;
            }
            if (item.Id == 1000)
            {
                string[] names = {
                    "Application", "Application Version", "Application Timestamp",
                    "Faulting Module", "Module Version", "Module Timestamp",
                    "Exception Code", "Fault Offset", "Process Id", "Process Start Time",
                    "Application Path", "Module Path", "Report Id", "Package Full Name",
                    "Package Relative App Id"
                };
                return index < names.Length ? names[index] : null;
            }
            return null;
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

        static bool IsZeroLike(string value)
        {
            string text = (value ?? "").Trim().ToLowerInvariant();
            if (text.Length == 0) return true;
            if (text.StartsWith("0x")) text = text.Substring(2);
            bool any = false;
            foreach (char c in text)
            {
                if (c == '-' || c == '{' || c == '}') continue;
                any = true;
                if (c != '0') return false;
            }
            return any;
        }

        static string FriendlyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '_') { sb.Append(' '); continue; }
                if (i > 0)
                {
                    char prev = name[i - 1];
                    if (char.IsUpper(c) && (char.IsLower(prev) || char.IsDigit(prev))) sb.Append(' ');
                    else if (char.IsDigit(c) && char.IsLetter(prev)) sb.Append(' ');
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        static string ExceptionHint(string code)
        {
            string text = (code ?? "").Trim().ToLowerInvariant();
            if (text.StartsWith("0x")) text = text.Substring(2);
            switch (text)
            {
                case "c0000005": return "Access violation";
                case "c0000006": return "In page error";
                case "c0000008": return "Invalid handle";
                case "c000001d": return "Illegal instruction";
                case "c0000094": return "Integer divide by zero";
                case "c0000095": return "Integer overflow";
                case "c0000096": return "Privileged instruction";
                case "c00000fd": return "Stack overflow";
                case "c0000374": return "Heap corruption";
                case "c0000409": return "Stack buffer overrun / fast fail";
                case "80000003": return "Breakpoint";
                case "e0434352": return ".NET exception";
                case "e06d7363": return "C++ exception";
                default: return "";
            }
        }
    }
}
