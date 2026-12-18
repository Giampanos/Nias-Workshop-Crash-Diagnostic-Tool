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
            if (item != null)
            {
                string serviceDetails = BuildServiceOrDriverDetails(item, fields);
                if (serviceDetails != null) return serviceDetails;
            }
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
                string errorText = FormatErrorText(error);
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
            string dependencyErrorText = FormatErrorText(dependencyError);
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
            if (!string.IsNullOrEmpty(device)) sb.AppendLine("Device: " + CleanValue(device));
            string statusText = FormatStatus(status);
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

        static string FormatStatus(string raw)
        {
            string text = CleanValue(raw);
            if (text.Length == 0) return "";
            uint value;
            if (!TryParseStatusCode(text, out value)) return text;
            if (value == 0) return text;
            string code = "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
            string hint = StatusHint(value);
            return hint.Length == 0 ? code : code + " (" + hint + ")";
        }

        static string StatusHint(uint value)
        {
            switch (value)
            {
                case 0xC0000365u:
                    return "STATUS_FAILED_DRIVER_ENTRY \u2014 The driver was not loaded because it failed its initialization call.";
                case 0xC0000428u:
                    return "STATUS_INVALID_IMAGE_HASH \u2014 Windows cannot verify the digital signature for this file.";
                case 0xC000000Fu:
                    return "STATUS_NO_SUCH_FILE \u2014 A required file could not be found.";
                case 0xC000000Eu:
                    return "STATUS_NO_SUCH_DEVICE \u2014 A device which does not exist was specified.";
                case 0xC0000034u:
                    return "STATUS_OBJECT_NAME_NOT_FOUND \u2014 Object name not found.";
                case 0xC000007Bu:
                    return "STATUS_INVALID_IMAGE_FORMAT \u2014 The file is not a valid Windows image or is corrupt.";
                case 0xC0000135u:
                    return "STATUS_DLL_NOT_FOUND \u2014 A required DLL was not found.";
                case 0xC0000142u:
                    return "STATUS_DLL_INIT_FAILED \u2014 A dynamic link library initialization routine failed.";
                case 0xC000026Cu:
                    return "STATUS_DRIVER_UNABLE_TO_LOAD \u2014 The driver could not be loaded.";
                case 0xC0000185u:
                    return "STATUS_IO_DEVICE_ERROR \u2014 The I/O device reported an I/O error.";
                default:
                    return "";
            }
        }

        static bool TryParseStatusCode(string text, out uint value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text)) return false;
            text = text.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return uint.TryParse(text.Substring(2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out value);
            }
            return uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        static string FormatErrorText(string raw)
        {
            string text = CleanValue(raw);
            if (text.Length == 0) return "";
            if (text.StartsWith("%%"))
            {
                uint messageId;
                if (uint.TryParse(text.Substring(2), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out messageId))
                    return DecodeErrorCode(messageId);
            }
            uint direct;
            if (TryParseStatusCode(text, out direct) && (direct & 0xFFFF0000u) == 0x80070000u)
                return DecodeErrorCode(direct);
            return text;
        }

        static string DecodeErrorCode(uint code)
        {
            string codeText = "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
            if ((code & 0xFFFF0000u) == 0x80070000u)
            {
                int win32 = (int)(code & 0xFFFFu);
                if (win32 > 0)
                {
                    try
                    {
                        return codeText + " (" +
                            new System.ComponentModel.Win32Exception(win32).Message + ")";
                    }
                    catch
                    {
                    }
                }
            }
            return codeText;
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
