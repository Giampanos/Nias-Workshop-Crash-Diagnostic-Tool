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
