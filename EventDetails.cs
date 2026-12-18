using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace NiasDiagnostic
{
    // Turns EventData into human-readable, decoded fields for the event types
    // this tool surfaces. Build() returns null when no tailored builder applies
    // so the caller can fall back to the generic formatter.
    public static class EventDetails
    {
        static readonly Regex Whitespace = new Regex("\\s+", RegexOptions.Compiled);
        static readonly Regex GuidPattern = new Regex(
            @"^\{?[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}?$",
            RegexOptions.Compiled);
        static readonly Regex HexBlobPattern = new Regex(
            @"^(?:[0-9A-Fa-f]{2}[\s,:-]*){16,}$", RegexOptions.Compiled);
        static readonly Regex HexTokenPattern = new Regex(
            @"0x[0-9A-Fa-f]{1,16}", RegexOptions.Compiled);

        public const int StatusFailedDriverEntry = unchecked((int)0xC0000365u);

        // ------------------------------------------------------------------
        // Entry points
        // ------------------------------------------------------------------

        public static string Build(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            if (item == null) return null;
            string provider = (item.Provider ?? "").Trim().ToLowerInvariant();
            int id = item.Id;

            if (provider.Contains("whea")) return BuildWhea(item, eventElement, fields);
            if (provider.Contains("kernel-power"))
            {
                if (id == 41) return BuildKernelPower41(item, eventElement, fields);
                if (id == 42 || id == 107) return BuildKernelPowerSleep(item, eventElement, fields);
            }
            if (id == 1074 && provider.Contains("user32")) return BuildUser32_1074(item, eventElement, fields);
            if ((provider == "eventlog" || provider.Contains("eventlog")) &&
                (id == 6005 || id == 6006 || id == 6008 || id == 6013))
                return BuildEventLogService(item, eventElement, fields);
            if (id == 1000 && (provider.Contains("application error") ||
                (string.Equals(item.Log, "Application", StringComparison.OrdinalIgnoreCase) && provider.Contains("error"))))
                return BuildApplicationError1000(item, eventElement, fields);
            if (id == 1002 && provider.Contains("application hang"))
                return BuildApplicationHang1002(item, eventElement, fields);
            if (id == 1026 && provider.Contains("runtime"))
                return BuildDotNetRuntime1026(item, eventElement, fields);
            if (id == 1001 && string.Equals(item.Log, "Application", StringComparison.OrdinalIgnoreCase) &&
                provider.Contains("error reporting"))
                return BuildWerApplication1001(item, eventElement, fields);
            if (id == 1001 && (provider.Contains("wer-systemerror") || provider.Contains("systemerrorreporting")))
                return BuildWerSystem1001(item, eventElement, fields);
            if (id == 7001 && provider.Contains("winlogon") &&
                !string.Equals(item.Log, "Application", StringComparison.OrdinalIgnoreCase))
                return BuildWinlogon7001(item, eventElement, fields);
            if (id == 1002 && provider.Contains("winlogon"))
                return BuildWinlogon1002(item, eventElement, fields);
            if (provider.Contains("kernel-boot"))
            {
                if (id == 153 || id == 156) return BuildKernelBootVbs(item, eventElement, fields);
                if (id == 18) return BuildKernelBoot18(item, eventElement, fields);
            }
            if (id == 55 && provider.Contains("processor-power"))
                return BuildProcessorPower55(item, eventElement, fields);
            if (provider.Contains("kernel-general") && (id == 11 || id == 15))
                return BuildKernelGeneral(item, eventElement, fields);
            if (provider.Contains("ntfs")) return BuildNtfs(item, eventElement, fields);
            if (id == 18 && provider == "tpm") return BuildTpm18(item, eventElement, fields);
            if (id == 18 && provider.Contains("bth")) return BuildBthUsb18(item, eventElement, fields);
            if (id == 153 && provider.Contains("nvlddmkm")) return BuildNvidia153(item, eventElement, fields);
            if (id == 4101 && (provider == "display" || provider.Contains("display")))
                return BuildDisplay4101(item, eventElement, fields);
            if (IsStorageProvider(provider)) return BuildStorage(item, eventElement, fields);
            return null;
        }

        // Generic formatter used when no tailored builder applies. Keeps line
        // breaks in multi-line values, hides binary/hex blobs, keeps duplicate
        // named fields and appends System context (record id, PID, user, ...).
        public static string BuildGeneric(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            List<string> seen = new List<string>();
            int count = 0;
            if (fields != null)
            {
                for (int i = 0; i < fields.Count && count < 80; i++)
                {
                    string key = fields[i].Key ?? "";
                    string label = FriendlyName(key);
                    if (label.Length == 0) label = "Field";
                    string unique = UniqueLabel(label, seen);
                    string value = fields[i].Value ?? "";
                    string rendered = RenderGenericValue(unique, value);
                    if (rendered.Length == 0) continue;
                    seen.Add(unique);
                    if (rendered.IndexOf('\n') >= 0)
                    {
                        string[] lines = rendered.Split('\n');
                        sb.AppendLine(unique + ": " + lines[0]);
                        for (int j = 1; j < lines.Length; j++)
                            if (lines[j].Length > 0) sb.AppendLine("  " + lines[j]);
                    }
                    else
                    {
                        sb.AppendLine(unique + ": " + rendered);
                    }
                    count++;
                }
            }
            if (count == 0 && item != null && item.Data != null)
            {
                for (int i = 0; i < item.Data.Count && count < 48; i++)
                {
                    string value = item.Data[i] ?? "";
                    if (value.Trim().Length == 0) continue;
                    string name = PositionalLabel(item, i);
                    if (string.IsNullOrEmpty(name)) name = "Data " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    string label = UniqueLabel(name, seen);
                    string rendered = RenderGenericValue(label, value);
                    if (rendered.Length == 0) continue;
                    seen.Add(label);
                    if (rendered.IndexOf('\n') >= 0)
                    {
                        string[] lines = rendered.Split('\n');
                        sb.AppendLine(label + ": " + lines[0]);
                        for (int j = 1; j < lines.Length; j++)
                            if (lines[j].Length > 0) sb.AppendLine("  " + lines[j]);
                    }
                    else
                    {
                        sb.AppendLine(label + ": " + rendered);
                    }
                    count++;
                }
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string RenderGenericValue(string label, string value)
        {
            if (value == null) return "";
            string raw = value;
            if (raw.IndexOf('\n') >= 0 || raw.IndexOf('\r') >= 0)
            {
                string[] lines = NormalizeLines(raw);
                // Drop leading/trailing blank lines.
                int first = 0, last = lines.Length - 1;
                while (first <= last && lines[first].Trim().Length == 0) first++;
                while (last >= first && lines[last].Trim().Length == 0) last--;
                if (first > last) return "";
                StringBuilder joined = new StringBuilder();
                int lineCount = 0;
                for (int i = first; i <= last; i++)
                {
                    string line = lines[i].TrimEnd();
                    if (line.Length > 800) line = line.Substring(0, 797) + "...";
                    if (joined.Length > 0) joined.Append('\n');
                    joined.Append(line);
                    lineCount++;
                    if (lineCount >= 80 || joined.Length > 8000)
                    {
                        joined.Append("\n... (truncated)");
                        break;
                    }
                }
                return joined.ToString().Trim();
            }
            string single = CleanText(raw, 400);
            if (single.Length == 0) return "";
            if (IsZeroLike(single)) return "";
            if (IsBinaryBlob(single) && !LooksLikeHashLabel(label)) return "";
            string lower = label.ToLowerInvariant();
            if (lower.Contains("exception code") || lower.Contains("exceptioncode"))
            {
                string hint = ExceptionHint(single);
                if (hint.Length > 0) single += " (" + hint + ")";
            }
            else if (lower.Contains("bugcheck") || lower.Contains("bug check"))
            {
                uint code;
                if (TryParseUInt(single, true, out code) && code != 0)
                    single += " (" + FormatBugCheck(code, false) + ")";
            }
            else if (lower.Contains("status") || lower.Contains("error code") ||
                lower.Contains("failure status") || lower.Contains("hresult") ||
                lower.Contains("exit code") || lower.Contains("ntstatus"))
            {
                string decoded = FormatStatus(single);
                if (decoded != single && decoded.Length > 0) single = decoded;
            }
            return single;
        }

        static string UniqueLabel(string label, List<string> seen)
        {
            if (!seen.Contains(label)) return label;
            for (int n = 2; n < 100; n++)
            {
                string candidate = label + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                if (!seen.Contains(candidate)) return candidate;
            }
            return label;
        }

        static bool IsBinaryBlob(string value)
        {
            string text = (value ?? "").Trim();
            if (text.Length == 0) return false;
            if (GuidPattern.IsMatch(text)) return false;
            if (HexBlobPattern.IsMatch(text)) return true;
            if (text.Length >= 64 && text.IndexOf(' ') < 0 && text.IndexOf('-') < 0 &&
                text.IndexOf('{') < 0 && IsAllHex(text)) return true;
            return false;
        }

        static bool IsAllHex(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
                if (!Uri.IsHexDigit(text[i])) return false;
            return true;
        }

        static bool LooksLikeHashLabel(string label)
        {
            string lower = (label ?? "").ToLowerInvariant();
            return lower.Contains("hash") || lower.Contains("bucket") ||
                lower.Contains("thumbprint") || lower.Contains("fingerprint") ||
                lower.Contains("checksum") || lower.Contains("digest") ||
                lower.Contains("sha") || lower.Contains("md5");
        }

        static int IndexOfIgnoreCase(string text, string value)
        {
            if (text == null || value == null) return -1;
            return text.IndexOf(value, StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------
        // System context (record id, process/thread, user, computer, metadata)
        // ------------------------------------------------------------------

        public static void AppendSystemContext(StringBuilder sb, XmlElement eventElement)
        {
            if (sb == null || eventElement == null) return;
            XmlElement system = null;
            foreach (XmlNode node in eventElement.ChildNodes)
            {
                XmlElement el = node as XmlElement;
                if (el != null && el.LocalName == "System") { system = el; break; }
            }
            if (system == null) return;
            string recordId = "", processId = "", threadId = "", userId = "", computer = "";
            string version = "", task = "", opcode = "", keywords = "";
            foreach (XmlNode node in system.ChildNodes)
            {
                XmlElement el = node as XmlElement;
                if (el == null) continue;
                switch (el.LocalName)
                {
                    case "EventRecordID": recordId = el.InnerText.Trim(); break;
                    case "Execution":
                        processId = (el.GetAttribute("ProcessID") ?? "").Trim();
                        threadId = (el.GetAttribute("ThreadID") ?? "").Trim();
                        break;
                    case "Security": userId = (el.GetAttribute("UserID") ?? "").Trim(); break;
                    case "Computer": computer = el.InnerText.Trim(); break;
                    case "Version": version = el.InnerText.Trim(); break;
                    case "Task": task = el.InnerText.Trim(); break;
                    case "Opcode": opcode = el.InnerText.Trim(); break;
                    case "Keywords": keywords = el.InnerText.Trim(); break;
                }
            }
            if (recordId.Length > 0) sb.AppendLine("Event Record ID: " + recordId);
            if (processId.Length > 0 || threadId.Length > 0)
            {
                if (threadId.Length > 0)
                    sb.AppendLine("Process ID: " + processId + ", Thread ID: " + threadId);
                else
                    sb.AppendLine("Process ID: " + processId);
            }
            if (userId.Length > 0) sb.AppendLine("User: " + ResolveSid(userId));
            if (computer.Length > 0) sb.AppendLine("Computer: " + computer);
            StringBuilder meta = new StringBuilder();
            if (version.Length > 0) meta.Append("Version " + version);
            if (task.Length > 0) { if (meta.Length > 0) meta.Append(", "); meta.Append("Task " + task); }
            if (opcode.Length > 0) { if (meta.Length > 0) meta.Append(", "); meta.Append("Opcode " + opcode); }
            if (keywords.Length > 0) { if (meta.Length > 0) meta.Append(", "); meta.Append("Keywords " + keywords); }
            if (meta.Length > 0) sb.AppendLine("Event Metadata: " + meta.ToString());
        }

        public static string ResolveSid(string sid)
        {
            string text = (sid ?? "").Trim();
            if (text.Length == 0) return "";
            try
            {
                SecurityIdentifier identifier = new SecurityIdentifier(text);
                IdentityReference account = identifier.Translate(typeof(NTAccount));
                string name = account == null ? "" : account.Value;
                if (!string.IsNullOrEmpty(name))
                    return name + " (" + text + ")";
            }
            catch
            {
            }
            return text;
        }

        // ------------------------------------------------------------------
        // Shared formatting helpers
        // ------------------------------------------------------------------

        static string FieldValue(List<KeyValuePair<string, string>> fields, DiagnosticEvent item,
            string key, int fallbackIndex)
        {
            if (fields != null)
            {
                for (int i = 0; i < fields.Count; i++)
                {
                    if (string.Equals(fields[i].Key, key, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(fields[i].Value))
                        return fields[i].Value ?? "";
                }
            }
            if (item != null && item.Data != null && fallbackIndex >= 0 &&
                fallbackIndex < item.Data.Count)
                return item.Data[fallbackIndex] ?? "";
            return "";
        }

        static bool HasNamedFields(List<KeyValuePair<string, string>> fields)
        {
            return fields != null && fields.Count > 0;
        }

        static bool HasField(List<KeyValuePair<string, string>> fields, string key)
        {
            if (fields == null) return false;
            for (int i = 0; i < fields.Count; i++)
                if (string.Equals(fields[i].Key, key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string[] NormalizeLines(string text)
        {
            if (text == null) return new string[0];
            return text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        public static string CleanText(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return "";
            string stripped = value.Replace("\u200E", "").Replace("\u200F", "")
                .Replace("\u202A", "").Replace("\u202B", "").Replace("\u202C", "")
                .Replace("\u202D", "").Replace("\u202E", "");
            string cleaned = Whitespace.Replace(stripped, " ").Trim();
            if (max > 0 && cleaned.Length > max)
                cleaned = cleaned.Substring(0, max - 3) + "...";
            return cleaned;
        }

        public static bool IsZeroLike(string value)
        {
            string text = (value ?? "").Trim().ToLowerInvariant();
            if (text.Length == 0) return true;
            if (text == "false") return false;
            if (text.StartsWith("0x")) text = text.Substring(2);
            bool any = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '-' || c == '{' || c == '}' || c == ' ' || c == ':') continue;
                any = true;
                if (c != '0') return false;
            }
            return any;
        }

        public static string FriendlyName(string name)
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

        static bool TryParseUInt(string raw, bool preferHex, out uint value)
        {
            value = 0;
            if (string.IsNullOrEmpty(raw)) return false;
            string text = raw.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return uint.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            bool digits = text.Length > 0 && text.Length <= 10;
            for (int i = 0; i < text.Length && digits; i++)
                if (text[i] < '0' || text[i] > '9') digits = false;
            if (digits && !preferHex)
                return uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            if (IsAllHex(text) && text.Length <= 8)
                return uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (digits)
                return uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            return false;
        }

        static bool TryParseULong(string raw, out ulong value)
        {
            value = 0;
            if (string.IsNullOrEmpty(raw)) return false;
            string text = raw.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return ulong.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            bool digits = text.Length > 0 && text.Length <= 20;
            for (int i = 0; i < text.Length && digits; i++)
                if (text[i] < '0' || text[i] > '9') digits = false;
            if (digits) return ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
            return ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        static string HexUInt(uint value, int digits)
        {
            return "0x" + value.ToString("X" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        static string FormatHexList(string raw, params string[] names)
        {
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            uint value;
            if (!TryParseUInt(text, true, out value)) return text;
            string hex = HexUInt(value, 8);
            List<string> parts = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == null) continue;
                if ((value & (1u << i)) != 0) parts.Add(names[i]);
            }
            if (parts.Count == 0) return hex + " (none)";
            return hex + " (" + string.Join(", ", parts.ToArray()) + ")";
        }

        // ------------------------------------------------------------------
        // WHEA hardware errors
        // ------------------------------------------------------------------

        static string BuildWhea(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            if (!HasNamedFields(fields)) return null;
            StringBuilder sb = new StringBuilder();
            string severity = WheaSeverity(item.Id);
            if (severity.Length > 0) sb.AppendLine("Severity: " + severity);
            string component = WheaComponentName(item, fields);
            if (component.Length > 0) sb.AppendLine("Component: " + component);
            List<string> seen = new List<string>();
            for (int i = 0; i < fields.Count; i++)
            {
                string name = fields[i].Key ?? "";
                string raw = fields[i].Value ?? "";
                if (name.Length == 0) continue;
                string block = FormatWheaField(name, raw);
                if (block.Length == 0) continue;
                string label = block;
                int colon = block.IndexOf(':');
                if (colon > 0) label = block.Substring(0, colon);
                if (seen.Contains(label)) label = UniqueLabel(label, seen);
                seen.Add(label);
                if (colon > 0 && label != block.Substring(0, colon))
                    block = label + block.Substring(colon);
                sb.AppendLine(block);
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string WheaSeverity(int id)
        {
            switch (id)
            {
                case 1:
                case 16:
                case 18:
                case 20:
                case 22:
                case 24:
                case 26:
                case 29:
                case 40:
                case 42:
                case 44:
                case 46:
                case 48:
                    return "Fatal hardware error";
                case 2:
                case 17:
                case 19:
                case 21:
                case 23:
                case 25:
                case 27:
                case 28:
                case 41:
                case 43:
                case 45:
                case 47:
                case 49:
                    return "Corrected hardware error";
                case 3:
                    return "Informational hardware event";
                default:
                    return "";
            }
        }

        static string WheaComponentName(DiagnosticEvent item, List<KeyValuePair<string, string>> fields)
        {
            int id = item.Id;
            string portRaw = FieldValue(fields, item, "PortType", -1);
            uint port;
            if (portRaw.Length > 0 && TryParseUInt(portRaw, false, out port) &&
                (id == 16 || id == 17 || port != 0))
            {
                string portName = PortTypeName(port);
                if (portName.Length > 0) return "PCI Express " + portName;
            }
            switch (id)
            {
                case 18:
                case 19:
                case 28:
                case 29: return "Processor Core";
                case 20:
                case 21: return "AMD Northbridge";
                case 22:
                case 23:
                case 46:
                case 47: return "Memory";
                case 48:
                case 49: return "Memory (machine check record)";
                case 24:
                case 25:
                case 42:
                case 43: return "PCI/PCI-X Bus";
                case 26:
                case 27:
                case 44:
                case 45: return "PCI/PCI-X Device";
            }
            string sourceRaw = FieldValue(fields, item, "ErrorSource", -1);
            uint source;
            if (sourceRaw.Length > 0 && TryParseUInt(sourceRaw, false, out source))
            {
                switch (source)
                {
                    case 0: return "Processor (Machine Check Exception)";
                    case 1: return "Processor (Corrected Machine Check)";
                    case 2: return "Platform / firmware (Corrected Platform Error)";
                    case 3: return "NMI";
                    case 4: return "PCI Express device";
                    case 12:
                    case 13: return "Generic hardware error source";
                }
            }
            return "";
        }

        static string FormatWheaField(string name, string raw)
        {
            string key = name.ToLowerInvariant();
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            uint number;
            switch (key)
            {
                case "errorsource":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "Error Source: " + ErrorSourceName(number) + " [value " +
                        number.ToString(CultureInfo.InvariantCulture) + "]";
                case "fruid":
                    if (IsZeroLike(text)) return "";
                    return "FRU ID: " + CleanText(text, 80);
                case "frutext":
                    return "FRU Text: " + CleanText(text, 300);
                case "validbits":
                    return "Valid Bits: " + FormatHexList(text, "Port Type", "Version",
                        "Command/Status", "Device ID", "Device Serial Number",
                        "Bridge Control/Status", "PCI Express Capability", "AER Information");
                case "porttype":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "Port Type: " + PortTypeName(number) + " (" +
                        number.ToString(CultureInfo.InvariantCulture) + ")";
                case "version":
                case "deviceserialnumber":
                    if (!TryParseUInt(text, false, out number)) return "";
                    if (key == "deviceserialnumber" && number == 0) return "";
                    return (key == "version" ? "Version: " : "Device Serial Number: ") + HexUInt(number, 8);
                case "command":
                    return "Command: " + FormatHexList(text, "I/O Space", "Memory Space",
                        "Bus Master", "Special Cycle", "Memory Write and Invalidate",
                        "VGA Palette Snoop", "Parity Error Response", "Wait Cycle / DEVSEL",
                        "SERR# Enable", "Fast Back-to-Back", "Interrupt Disable");
                case "status":
                    return "Status: " + FormatHexList(text, null, null, null, "Interrupt Status",
                        "Capabilities List", null, null, null, "Master Data Parity Error",
                        null, null, "Signaled System Error", "Received Master Abort",
                        "Received Target Abort", "Signaled Target Abort", "Detected Parity Error");
                case "bus":
                    if (!TryParseUInt(text, false, out number)) return "";
                    if (number == 0) return "Bus: 0x00";
                    return "Bus: " + HexUInt(number, 2);
                case "device":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "Device: " + HexUInt(number, 2);
                case "function":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "Function: " + HexUInt(number, 2);
                case "segment":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "PCI Segment: " + HexUInt(number, 4);
                case "secondarybus":
                case "secondarydevice":
                case "secondaryfunction":
                    if (!TryParseUInt(text, false, out number) || number == 0) return "";
                    return (key == "secondarybus" ? "Secondary Bus: " :
                        key == "secondarydevice" ? "Secondary Device: " : "Secondary Function: ") +
                        HexUInt(number, 2);
                case "vendorid":
                    if (!TryParseUInt(text, false, out number)) return "";
                    string vendor = VendorName(number);
                    return "Vendor ID: " + HexUInt(number, 4) +
                        (vendor.Length > 0 ? " (" + vendor + ")" : "");
                case "deviceid":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "Device ID: " + HexUInt(number, 4);
                case "classcode":
                    if (!TryParseUInt(text, false, out number)) return "";
                    return "Class Code: " + HexUInt(number, 6) + " (" + PciClassDescription(number) + ")";
                case "bridgecontrol":
                case "bridgestatus":
                    if (!TryParseUInt(text, false, out number) || number == 0) return "";
                    return (key == "bridgecontrol" ? "Bridge Control: " : "Bridge Status: ") +
                        HexUInt(number, 4);
                case "uncorrectableerrorstatus":
                case "correctableerrorstatus":
                    if (!TryParseUInt(text, false, out number)) return "";
                    string aerBits = key == "uncorrectableerrorstatus" ?
                        AerUncorrectableBits(number) : AerCorrectableBits(number);
                    return (key == "uncorrectableerrorstatus" ?
                        "Uncorrectable Error Status: " : "Correctable Error Status: ") +
                        HexUInt(number, 8) + " (" + aerBits + ")";
                case "headerlog":
                    string header = CleanText(text, 80).Replace(" ", "");
                    if (IsZeroLike(header) || !IsAllHex(header)) return "";
                    if (header.Length == 32)
                    {
                        StringBuilder grouped = new StringBuilder();
                        for (int i = 0; i < 32; i += 8)
                        {
                            if (grouped.Length > 0) grouped.Append(' ');
                            grouped.Append(header.Substring(i, 8).ToUpperInvariant());
                        }
                        header = grouped.ToString();
                    }
                    return "Header Log: " + header;
                case "primarydevicename":
                case "secondarydevicename":
                    string label = key == "primarydevicename" ? "Primary Device" : "Secondary Device";
                    return FormatDeviceBlock(label, text);
                case "errortype":
                    return "Error Type: " + CleanText(text, 120);
                case "errorbank":
                    return "Error Bank: " + CleanText(text, 120);
                case "mci_status":
                    return "MCA Status: " + FormatMcaStatus(text);
                case "physicaladdress":
                    return "Physical Address: " + CleanText(text, 80);
                case "mci_misc":
                    return "MCA Misc: " + CleanText(text, 80);
                case "processor":
                case "processornumber":
                    return "Processor: " + CleanText(text, 80);
                case "apicid":
                case "processorapicid":
                    return "Processor APIC ID: " + CleanText(text, 80);
            }
            // Unknown fields are still shown with a readable label.
            string friendly = FriendlyName(name);
            string rendered = RenderGenericValue(friendly, raw);
            if (rendered.Length == 0) return "";
            return friendly + ": " + rendered;
        }

        static string FormatDeviceBlock(string label, string deviceId)
        {
            string id = CleanText(deviceId, 300);
            if (id.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(label + ": " + id);
            DeviceLookup.DeviceInfo info = DeviceLookup.Find(id);
            if (info != null && info.Found)
            {
                if (!string.IsNullOrEmpty(info.Name))
                    sb.AppendLine(label + " Name: " + CleanText(info.Name, 300));
                if (!string.IsNullOrEmpty(info.Location))
                    sb.AppendLine(label + " Location: " + CleanText(info.Location, 300));
                if (!string.IsNullOrEmpty(info.Manufacturer) &&
                    !string.Equals(info.Manufacturer, info.Name, StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine(label + " Manufacturer: " + CleanText(info.Manufacturer, 200));
                if (!string.IsNullOrEmpty(info.Service))
                    sb.AppendLine(label + " Driver Service: " + CleanText(info.Service, 120));
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }

        static string FormatMcaStatus(string raw)
        {
            ulong value;
            if (!TryParseULong(raw, out value)) return CleanText(raw, 80);
            List<string> flags = new List<string>();
            if ((value & (1UL << 63)) != 0) flags.Add("Valid");
            if ((value & (1UL << 62)) != 0) flags.Add("Overflow");
            if ((value & (1UL << 61)) != 0) flags.Add("Uncorrected");
            if ((value & (1UL << 60)) != 0) flags.Add("Enabled");
            if ((value & (1UL << 59)) != 0) flags.Add("Misc Valid");
            if ((value & (1UL << 58)) != 0) flags.Add("Address Valid");
            if ((value & (1UL << 57)) != 0) flags.Add("Processor Context Corrupt");
            uint errorCode = (uint)(value & 0xFFFFUL);
            string hex = "0x" + value.ToString("X16", CultureInfo.InvariantCulture);
            string result = hex;
            if (flags.Count > 0) result += " (" + string.Join(", ", flags.ToArray()) + ")";
            if (errorCode != 0)
                result += " MCA error code 0x" + errorCode.ToString("X4", CultureInfo.InvariantCulture);
            return result;
        }

        static string ErrorSourceName(uint value)
        {
            switch (value)
            {
                case 0: return "Machine Check Exception (MCE)";
                case 1: return "Corrected Machine Check (CMC)";
                case 2: return "Corrected Platform Error (CPE)";
                case 3: return "NMI";
                case 4: return "Advanced Error Reporting (PCI Express)";
                case 5: return "Generic";
                case 6: return "INIT";
                case 7: return "BOOT";
                case 8: return "SCIGeneric";
                case 9: return "IPFMCA";
                case 10: return "IPFCMC";
                case 11: return "IPFCPE";
                case 12: return "Generic V2";
                case 13: return "SCIGeneric V2";
                case 14: return "BMC";
                case 15: return "PMEM";
                case 16: return "Device Driver";
                case 17: return "Sea";
                case 18: return "Sei";
                default: return "Unknown (value " + value.ToString(CultureInfo.InvariantCulture) + ")";
            }
        }

        static string PortTypeName(uint value)
        {
            switch (value)
            {
                case 0: return "Endpoint";
                case 1: return "Legacy Endpoint";
                case 4: return "Root Port";
                case 5: return "Upstream Switch Port";
                case 6: return "Downstream Switch Port";
                case 7: return "PCIe-to-PCI-X Bridge";
                case 8: return "PCI-X-to-PCIe Bridge";
                case 9: return "Root Complex Integrated Endpoint";
                case 10: return "Root Complex Event Collector";
                default: return "";
            }
        }

        static string VendorName(uint vendorId)
        {
            switch (vendorId)
            {
                case 0x8086: return "Intel Corporation";
                case 0x8087: return "Intel Corporation";
                case 0x10DE: return "NVIDIA Corporation";
                case 0x1002: return "AMD / ATI";
                case 0x1022: return "AMD";
                case 0x1B21: return "ASMedia Technology";
                case 0x10EC: return "Realtek Semiconductor";
                case 0x14E4: return "Broadcom";
                case 0x1B4B: return "Marvell Technology";
                case 0x15B7: return "SanDisk";
                case 0x144D: return "Samsung Electronics";
                case 0x1CC1: return "ADATA Technology";
                case 0x1987: return "Phison Electronics";
                case 0x1C5C: return "SK hynix";
                case 0x2646: return "Kingston Technology";
                case 0x1414: return "Microsoft Corporation";
                case 0x1234: return "QEMU / Bochs";
                case 0x80EE: return "VirtualBox";
                case 0x15AD: return "VMware";
                case 0x1AF4: return "Red Hat / VirtIO";
                case 0x1D6A: return "Aquantia";
                default: return "";
            }
        }

        static string PciClassDescription(uint classCode)
        {
            uint baseClass = (classCode >> 16) & 0xFF;
            uint subClass = (classCode >> 8) & 0xFF;
            uint progIf = classCode & 0xFF;
            string baseName;
            switch (baseClass)
            {
                case 0x00: baseName = "Unclassified device"; break;
                case 0x01: baseName = "Mass storage controller"; break;
                case 0x02: baseName = "Network controller"; break;
                case 0x03: baseName = "Display controller"; break;
                case 0x04: baseName = "Multimedia controller"; break;
                case 0x05: baseName = "Memory controller"; break;
                case 0x06: baseName = "Bridge"; break;
                case 0x07: baseName = "Simple communication controller"; break;
                case 0x08: baseName = "Base system peripheral"; break;
                case 0x09: baseName = "Input device controller"; break;
                case 0x0A: baseName = "Docking station"; break;
                case 0x0B: baseName = "Processor"; break;
                case 0x0C: baseName = "Serial bus controller"; break;
                case 0x0D: baseName = "Wireless controller"; break;
                case 0x0E: baseName = "Intelligent I/O controller"; break;
                case 0x0F: baseName = "Satellite communication controller"; break;
                case 0x10: baseName = "Encryption controller"; break;
                case 0x11: baseName = "Signal processing controller"; break;
                case 0x12: baseName = "Processing accelerator"; break;
                case 0x13: baseName = "Non-essential instrumentation"; break;
                case 0x40: baseName = "Coprocessor"; break;
                case 0xFF: baseName = "Unassigned class"; break;
                default: baseName = "Class 0x" + baseClass.ToString("X2", CultureInfo.InvariantCulture); break;
            }
            string subName = "";
            if (baseClass == 0x06 && subClass == 0x04) subName = "PCI-to-PCI bridge";
            else if (baseClass == 0x06 && subClass == 0x00) subName = "Host bridge";
            else if (baseClass == 0x01 && subClass == 0x08) subName = "NVMe controller";
            else if (baseClass == 0x01 && subClass == 0x06) subName = "SATA controller";
            else if (baseClass == 0x02 && subClass == 0x00) subName = "Ethernet controller";
            else if (baseClass == 0x02 && subClass == 0x80) subName = "Other network controller";
            else if (baseClass == 0x03 && subClass == 0x00) subName = "VGA compatible controller";
            else if (baseClass == 0x03 && subClass == 0x02) subName = "3D controller";
            else if (baseClass == 0x03 && subClass == 0x80) subName = "Other display controller";
            else if (baseClass == 0x0C && subClass == 0x03) subName = "USB controller";
            else if (baseClass == 0x0D && subClass == 0x11) subName = "Bluetooth controller";
            else if (baseClass == 0x04 && subClass == 0x03) subName = "Audio device";
            if (subName.Length > 0)
            {
                string result = baseName + " / " + subName;
                if (progIf != 0) result += " (programming interface 0x" +
                    progIf.ToString("X2", CultureInfo.InvariantCulture) + ")";
                return result;
            }
            string generic = baseName + " / subclass 0x" + subClass.ToString("X2", CultureInfo.InvariantCulture);
            if (progIf != 0) generic += " (programming interface 0x" +
                progIf.ToString("X2", CultureInfo.InvariantCulture) + ")";
            return generic;
        }

        static string AerCorrectableBits(uint value)
        {
            string[] names = {
                "Receiver Error", null, null, null, null, null, "Bad TLP", "Bad DLLP",
                "REPLAY_NUM Rollover", null, null, null, "Replay Timer Timeout",
                "Advisory Non-Fatal Error", "Corrected Internal Error", "Header Log Overflow"
            };
            return DecodeBitMask(value, names);
        }

        static string AerUncorrectableBits(uint value)
        {
            string[] names = {
                "Data Link Protocol Error", "Surprise Down Error", null, "Poisoned TLP",
                "Flow Control Protocol Error", "Completion Timeout", "Completer Abort",
                "Unexpected Completion", "Receiver Overflow", "Malformed TLP", "ECRC Error",
                "Unsupported Request", null, "ACS Violation", "Uncorrectable Internal Error",
                "MC Blocked TLP", "AtomicOp Egress Blocked", "TLP Prefix Blocked",
                "Poisoned TLP Egress Blocked"
            };
            return DecodeBitMask(value, names);
        }

        static string DecodeBitMask(uint value, string[] names)
        {
            List<string> parts = new List<string>();
            uint known = 0;
            for (int i = 0; i < names.Length && i < 32; i++)
            {
                if (names[i] == null) continue;
                known |= (1u << i);
                if ((value & (1u << i)) != 0) parts.Add(names[i]);
            }
            uint remaining = value & ~known;
            if (remaining != 0)
                parts.Add("other bits " + HexUInt(remaining, 8));
            if (parts.Count == 0) return "none";
            return string.Join(", ", parts.ToArray());
        }

        // ------------------------------------------------------------------
        // Kernel-Power 41 / 42 / 107
        // ------------------------------------------------------------------

        static string BuildKernelPower41(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            string bugRaw = FieldValue(fields, item, "BugcheckCode", 0);
            uint bug = 0;
            if (bugRaw.Length > 0 && TryParseUInt(bugRaw, false, out bug) && bug != 0)
                sb.AppendLine("Bugcheck Code: " + HexUInt(bug, 8) + " (" + BugCheckName(bug) + ")");
            else
                sb.AppendLine("Bugcheck Code: 0 (no bug check recorded; power loss or hard reset)");
            string[] paramNames = {
                "BugcheckParameter1", "BugcheckParameter2", "BugcheckParameter3", "BugcheckParameter4"
            };
            for (int i = 0; i < paramNames.Length; i++)
            {
                if (bug == 0) break;
                string raw = FieldValue(fields, item, paramNames[i], i + 1);
                if (raw.Length == 0) continue;
                string formatted = FormatParameterHex(raw);
                if (formatted.Length > 0)
                    sb.AppendLine("Bugcheck Parameter " + (i + 1).ToString(CultureInfo.InvariantCulture) +
                        ": " + formatted);
            }
            AppendKpBool(sb, "Sleep In Progress", FieldValue(fields, item, "SleepInProgress", 5));
            string powerButton = FieldValue(fields, item, "PowerButtonTimestamp", 6);
            if (powerButton.Length > 0)
                sb.AppendLine("Power Button Timestamp: " + FormatFileTimeValue(powerButton, false));
            string bootAppStatus = FieldValue(fields, item, "BootAppStatus", 7);
            if (bootAppStatus.Length > 0)
                sb.AppendLine("Boot App Status: " + CleanText(bootAppStatus, 80));
            string checkpoint = FieldValue(fields, item, "Checkpoint", 8);
            if (checkpoint.Length > 0)
                sb.AppendLine("Checkpoint: " + CleanText(checkpoint, 80));
            AppendKpBool(sb, "Connected Standby In Progress",
                FieldValue(fields, item, "ConnectedStandbyInProgress", 9));
            AppendKpRaw(sb, "System Sleep Transitions To On",
                FieldValue(fields, item, "SystemSleepTransitionsToOn", 10));
            AppendKpRaw(sb, "Cs Entry Scenario Instance Id",
                FieldValue(fields, item, "CsEntryScenarioInstanceId", 11));
            AppendKpBool(sb, "Bugcheck Info From EFI",
                FieldValue(fields, item, "BugcheckInfoFromEFI", 12));
            AppendKpRaw(sb, "Checkpoint Status", FieldValue(fields, item, "CheckpointStatus", 13));
            AppendKpRaw(sb, "Cs Entry Scenario Instance Id V2",
                FieldValue(fields, item, "CsEntryScenarioInstanceIdV2", 14));
            AppendKpBool(sb, "Long Power Button Press Detected",
                FieldValue(fields, item, "LongPowerButtonPressDetected", 15));
            AppendKpBool(sb, "Lid Reliability", FieldValue(fields, item, "LidReliability", 16));
            AppendKpRaw(sb, "Input Suppression State",
                FieldValue(fields, item, "InputSuppressionState", 17));
            AppendKpRaw(sb, "Power Button Suppression State",
                FieldValue(fields, item, "PowerButtonSuppressionState", 18));
            string lid = FieldValue(fields, item, "LidState", 19);
            if (lid.Length > 0)
                sb.AppendLine("Lid State: " + FormatLidState(lid));
            string wheaErrors = FieldValue(fields, item, "WHEABootErrorCount", 20);
            if (wheaErrors.Length > 0)
            {
                uint count;
                if (TryParseUInt(wheaErrors, false, out count))
                    sb.AppendLine("WHEA Boot Error Count: " + count.ToString(CultureInfo.InvariantCulture) +
                        (count == 0 ? " (none)" : ""));
                else
                    sb.AppendLine("WHEA Boot Error Count: " + CleanText(wheaErrors, 80));
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static void AppendKpBool(StringBuilder sb, string label, string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            sb.AppendLine(label + ": " + FormatBoolean(raw));
        }

        static void AppendKpRaw(StringBuilder sb, string label, string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw.Trim().Length == 0) return;
            sb.AppendLine(label + ": " + CleanText(raw, 120));
        }

        static string FormatBoolean(string raw)
        {
            string text = (raw ?? "").Trim();
            if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase)) return "true";
            if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase)) return "false";
            uint value;
            if (TryParseUInt(text, false, out value)) return value == 0 ? "false" : "true";
            return CleanText(text, 80);
        }

        static string FormatLidState(string raw)
        {
            uint value;
            if (!TryParseUInt(raw, false, out value)) return CleanText(raw, 80);
            if (value == 0) return "0 (open)";
            if (value == 1) return "1 (closed)";
            return value.ToString(CultureInfo.InvariantCulture) + " (not present / unknown)";
        }

        static string BuildKernelPowerSleep(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            bool named = HasNamedFields(fields);
            if (named)
            {
                for (int i = 0; i < fields.Count; i++)
                {
                    string key = fields[i].Key ?? "";
                    string raw = fields[i].Value ?? "";
                    if (raw.Trim().Length == 0) continue;
                    string lower = key.ToLowerInvariant();
                    string label = FriendlyName(key);
                    if (lower == "targetstate" || lower == "effectivestate")
                    {
                        uint value;
                        if (TryParseUInt(raw, false, out value))
                        {
                            sb.AppendLine(label + ": " + PowerStateName(value) + " (" +
                                value.ToString(CultureInfo.InvariantCulture) + ")");
                            continue;
                        }
                    }
                    string rendered = RenderGenericValue(label, raw);
                    if (rendered.Length > 0) sb.AppendLine(label + ": " + rendered);
                }
            }
            else if (item.Data != null)
            {
                for (int i = 0; i < item.Data.Count && i < 24; i++)
                {
                    string raw = item.Data[i] ?? "";
                    if (raw.Trim().Length == 0) continue;
                    string label = i == 0 ? "Target State" : i == 1 ? "Effective State" :
                        i == 2 ? "Reason" : i == 3 ? "Flags" :
                        i == 4 ? "Transitions To On" : i == 5 ? "Cs Entry Scenario Instance Id" :
                        "Data " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    uint value;
                    if ((i == 0 || i == 1) && TryParseUInt(raw, false, out value))
                        sb.AppendLine(label + ": " + PowerStateName(value) + " (" +
                            value.ToString(CultureInfo.InvariantCulture) + ")");
                    else
                    {
                        string rendered = RenderGenericValue(label, raw);
                        if (rendered.Length > 0) sb.AppendLine(label + ": " + rendered);
                    }
                }
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string PowerStateName(uint value)
        {
            switch (value)
            {
                case 1: return "S0 working";
                case 2: return "S1 sleep";
                case 3: return "S2 sleep";
                case 4: return "S3 sleep";
                case 5: return "S4 hibernate";
                case 6: return "S5 shut down";
                case 0: return "unspecified";
                default: return "state " + value.ToString(CultureInfo.InvariantCulture);
            }
        }

        // ------------------------------------------------------------------
        // Event log service 6005 / 6006 / 6008 / 6013
        // ------------------------------------------------------------------

        static string BuildEventLogService(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            if (item.Id == 6005) sb.AppendLine("Event Log Service: Started");
            else if (item.Id == 6006) sb.AppendLine("Event Log Service: Stopped cleanly");
            else if (item.Id == 6008)
            {
                string time = item.Data != null && item.Data.Count > 0 ? CleanText(item.Data[0], 80) : "";
                string date = item.Data != null && item.Data.Count > 1 ? CleanText(item.Data[1], 80) : "";
                if (time.Length > 0) sb.AppendLine("Reported Shutdown Time: " + time);
                if (date.Length > 0) sb.AppendLine("Reported Shutdown Date: " + date);
                if (item.Data != null && item.Data.Count > 4)
                {
                    string code = CleanText(item.Data[4], 40);
                    if (code.Length > 0) sb.AppendLine("Additional Shutdown Data (Data 5): " + code);
                }
                byte[] binary = ReadEventBinary(eventElement);
                if (binary != null && binary.Length >= 16)
                {
                    string local = DecodeSystemTime(binary, 0);
                    if (local.Length > 0)
                        sb.AppendLine("Last Shutdown Time (local, from event binary): " + local);
                    if (binary.Length >= 32)
                    {
                        string utc = DecodeSystemTime(binary, 16);
                        if (utc.Length > 0)
                            sb.AppendLine("Last Shutdown Time (UTC, from event binary): " + utc);
                    }
                }
            }
            else if (item.Id == 6013)
            {
                string uptimeRaw = item.Data != null && item.Data.Count > 4 ? (item.Data[4] ?? "").Trim() : "";
                ulong uptime;
                if (uptimeRaw.Length > 0 && ulong.TryParse(uptimeRaw, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out uptime))
                {
                    sb.AppendLine("System Uptime: " + uptimeRaw + " seconds (" +
                        FormatDuration(uptime) + ")");
                }
                string dst = item.Data != null && item.Data.Count > 5 ? (item.Data[5] ?? "").Trim() : "";
                if (dst.Length > 0) sb.AppendLine("Daylight Saving Bias (minutes): " + dst);
                string zone = item.Data != null && item.Data.Count > 6 ? (item.Data[6] ?? "").Trim() : "";
                if (zone.Length > 0) sb.AppendLine("Time Zone: " + zone);
                byte[] binary = ReadEventBinary(eventElement);
                if (binary != null && binary.Length > 0)
                {
                    List<string> strings = DecodeUtf16Strings(binary);
                    if (strings.Count > 0)
                    {
                        int take = Math.Min(strings.Count, 12);
                        string joined = string.Join(" | ", strings.GetRange(0, take).ToArray());
                        sb.AppendLine("Embedded System Strings: " + joined);
                    }
                }
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string FormatDuration(ulong seconds)
        {
            ulong days = seconds / 86400UL;
            seconds %= 86400UL;
            ulong hours = seconds / 3600UL;
            seconds %= 3600UL;
            ulong minutes = seconds / 60UL;
            ulong secs = seconds % 60UL;
            List<string> parts = new List<string>();
            if (days > 0) parts.Add(days.ToString(CultureInfo.InvariantCulture) + (days == 1 ? " day" : " days"));
            if (hours > 0) parts.Add(hours.ToString(CultureInfo.InvariantCulture) + (hours == 1 ? " hour" : " hours"));
            if (minutes > 0) parts.Add(minutes.ToString(CultureInfo.InvariantCulture) + (minutes == 1 ? " minute" : " minutes"));
            parts.Add(secs.ToString(CultureInfo.InvariantCulture) + (secs == 1 ? " second" : " seconds"));
            return string.Join(", ", parts.ToArray());
        }

        static byte[] ReadEventBinary(XmlElement eventElement)
        {
            if (eventElement == null) return null;
            foreach (XmlNode child in eventElement.ChildNodes)
            {
                XmlElement eventData = child as XmlElement;
                if (eventData == null || eventData.LocalName != "EventData") continue;
                foreach (XmlNode dataNode in eventData.ChildNodes)
                {
                    XmlElement binary = dataNode as XmlElement;
                    if (binary == null || binary.LocalName != "Binary") continue;
                    string hex = (binary.InnerText ?? "").Trim();
                    if (hex.Length == 0 || (hex.Length & 1) != 0) return null;
                    try
                    {
                        byte[] bytes = new byte[hex.Length / 2];
                        for (int i = 0; i < bytes.Length; i++)
                            bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber,
                                CultureInfo.InvariantCulture);
                        return bytes;
                    }
                    catch
                    {
                        return null;
                    }
                }
            }
            return null;
        }

        static string DecodeSystemTime(byte[] data, int offset)
        {
            if (data == null || offset + 16 > data.Length) return "";
            int year = BitConverter.ToUInt16(data, offset);
            int month = BitConverter.ToUInt16(data, offset + 2);
            int dayOfWeek = BitConverter.ToUInt16(data, offset + 4);
            int day = BitConverter.ToUInt16(data, offset + 6);
            int hour = BitConverter.ToUInt16(data, offset + 8);
            int minute = BitConverter.ToUInt16(data, offset + 10);
            int second = BitConverter.ToUInt16(data, offset + 12);
            int millis = BitConverter.ToUInt16(data, offset + 14);
            if (year < 2000 || year > 2200 || month < 1 || month > 12 || day < 1 || day > 31 ||
                hour > 23 || minute > 59 || second > 59) return "";
            try
            {
                DateTime time = new DateTime(year, month, day, hour, minute, second, millis);
                return time.ToString("yyyy-MM-dd HH:mm:ss.fff",
                    CultureInfo.InvariantCulture);
            }
            catch
            {
                return "";
            }
        }

        static List<string> DecodeUtf16Strings(byte[] data)
        {
            List<string> result = new List<string>();
            if (data == null || data.Length < 6) return result;
            StringBuilder current = new StringBuilder();
            for (int i = 0; i + 1 < data.Length; i += 2)
            {
                char c = (char)(data[i] | (data[i + 1] << 8));
                if (c == '\0')
                {
                    if (current.Length >= 4)
                    {
                        string text = current.ToString().Trim();
                        if (text.Length >= 4 && IsPrintableString(text)) result.Add(text);
                    }
                    current.Length = 0;
                }
                else if (c == '\uFEFF' || c == '\r' || c == '\n' || c == '\t')
                {
                    // ignore formatting marks
                }
                else
                {
                    current.Append(c);
                }
            }
            if (current.Length >= 4)
            {
                string text = current.ToString().Trim();
                if (text.Length >= 4 && IsPrintableString(text)) result.Add(text);
            }
            return result;
        }

        static bool IsPrintableString(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < 0x20 || c > 0x7E) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------
        // User32 1074 shutdown request
        // ------------------------------------------------------------------

        static string BuildUser32_1074(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string p1 = FieldValue(fields, item, "param1", 0);
            string p2 = FieldValue(fields, item, "param2", 1);
            string p3 = FieldValue(fields, item, "param3", 2);
            string p4 = FieldValue(fields, item, "param4", 3);
            string p5 = FieldValue(fields, item, "param5", 4);
            string p6 = FieldValue(fields, item, "param6", 5);
            string p7 = FieldValue(fields, item, "param7", 6);
            StringBuilder sb = new StringBuilder();
            if (p1.Trim().Length > 0)
            {
                sb.AppendLine("Initiating Process: " + CleanText(p1, 500));
                string name = ExtractProcessName(p1);
                if (name.Length > 0) sb.AppendLine("Initiating Process Name: " + name);
            }
            if (p2.Trim().Length > 0) sb.AppendLine("Computer Name: " + CleanText(p2, 120));
            if (p3.Trim().Length > 0) sb.AppendLine("Shutdown Reason: " + CleanText(p3, 200));
            if (p4.Trim().Length > 0) sb.AppendLine("Reason Code: " + DecodeShutdownReason(p4));
            if (p5.Trim().Length > 0) sb.AppendLine("Shutdown Type: " + CleanText(p5, 120));
            sb.AppendLine("Comment: " + (p6.Trim().Length == 0 ? "(none)" : CleanText(p6, 300)));
            if (p7.Trim().Length > 0) sb.AppendLine("Requested By User: " + CleanText(p7, 200));
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string ExtractProcessName(string value)
        {
            string text = (value ?? "").Trim();
            int paren = text.LastIndexOf(" (", StringComparison.Ordinal);
            if (paren > 0) text = text.Substring(0, paren).Trim();
            int slash = text.LastIndexOfAny(new[] { '\\', '/' });
            if (slash >= 0 && slash < text.Length - 1) text = text.Substring(slash + 1);
            text = text.Trim();
            if (text.Length > 0 && (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                text.EndsWith(".com", StringComparison.OrdinalIgnoreCase))) return text;
            return text.Length > 0 && slash >= 0 ? text : "";
        }

        // ------------------------------------------------------------------
        // Application Error 1000
        // ------------------------------------------------------------------

        static string BuildApplicationError1000(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            bool named = HasNamedFields(fields);
            string[,] map = {
                { "AppName", "App Name", "Application" },
                { "AppVersion", "App Version", "Application Version" },
                { "AppTimeStamp", "App Timestamp", "Application Timestamp" },
                { "ModuleName", "Module Name", "Faulting Module" },
                { "ModuleVersion", "Module Version", "Module Version" },
                { "ModuleTimeStamp", "Module Timestamp", "Module Timestamp" },
                { "ExceptionCode", "Exception Code", "Exception Code" },
                { "FaultingOffset", "Faulting Offset", "Fault Offset" },
                { "ProcessId", "Process ID", "Process Id" },
                { "ProcessCreationTime", "Process Creation Time", "Process Start Time" },
                { "AppPath", "Application Path", "Application Path" },
                { "ModulePath", "Module Path", "Module Path" },
                { "IntegratorReportId", "Report ID", "Report Id" },
                { "PackageFullName", "Package Full Name", "Package Full Name" },
                { "PackageRelativeAppId", "Package Relative App ID", "Package Relative App ID" }
            };
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < map.GetLength(0); i++)
            {
                string key = map[i, 0];
                string label = named ? map[i, 1] : map[i, 2];
                string raw = named ? NamedValue(fields, key) :
                    (item.Data != null && i < item.Data.Count ? item.Data[i] : "");
                if (raw == null) raw = "";
                raw = raw.Trim();
                if (raw.Length == 0) continue;
                string rendered;
                switch (key)
                {
                    case "ExceptionCode":
                        rendered = raw;
                        string hint = ExceptionHint(raw);
                        if (hint.Length > 0) rendered += " (" + hint + ")";
                        break;
                    case "AppTimeStamp":
                    case "ModuleTimeStamp":
                        if (IsZeroLike(raw)) continue;
                        rendered = FormatUnixTimestampValue(raw);
                        break;
                    case "ProcessId":
                        rendered = FormatProcessIdValue(raw);
                        break;
                    case "ProcessCreationTime":
                        rendered = FormatFileTimeValue(raw, false);
                        break;
                    case "AppPath":
                    case "ModulePath":
                        rendered = CleanText(raw, 700);
                        break;
                    default:
                        rendered = CleanText(raw, 300);
                        break;
                }
                if (rendered.Length == 0) continue;
                sb.AppendLine(label + ": " + rendered);
            }
            if (named)
            {
                AppendExtraNamedFields(sb, fields, map);
            }
            else if (item != null && item.Data != null)
            {
                AppendExtraPositionalFields(sb, item, map.GetLength(0));
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static void AppendExtraNamedFields(StringBuilder sb, List<KeyValuePair<string, string>> fields,
            string[,] known)
        {
            if (fields == null) return;
            List<string> used = new List<string>();
            for (int i = 0; i < fields.Count; i++)
            {
                string key = fields[i].Key ?? "";
                string raw = fields[i].Value ?? "";
                if (key.Length == 0 || raw.Trim().Length == 0) continue;
                bool mapped = false;
                for (int k = 0; k < known.GetLength(0); k++)
                {
                    if (string.Equals(key, known[k, 0], StringComparison.OrdinalIgnoreCase))
                    {
                        mapped = true;
                        break;
                    }
                }
                if (mapped) continue;
                string label = UniqueLabel(FriendlyName(key), used);
                string rendered = RenderGenericValue(label, raw);
                if (rendered.Length == 0) continue;
                used.Add(label);
                sb.AppendLine(label + ": " + rendered);
            }
        }

        static void AppendExtraNamedFields(StringBuilder sb, List<KeyValuePair<string, string>> fields,
            string[] known)
        {
            if (fields == null) return;
            List<string> used = new List<string>();
            for (int i = 0; i < fields.Count; i++)
            {
                string key = fields[i].Key ?? "";
                string raw = fields[i].Value ?? "";
                if (key.Length == 0 || raw.Trim().Length == 0) continue;
                bool mapped = false;
                for (int k = 0; k < known.Length; k++)
                {
                    if (string.Equals(key, known[k], StringComparison.OrdinalIgnoreCase))
                    {
                        mapped = true;
                        break;
                    }
                }
                if (mapped) continue;
                string label = UniqueLabel(FriendlyName(key), used);
                string rendered = RenderGenericValue(label, raw);
                if (rendered.Length == 0) continue;
                used.Add(label);
                sb.AppendLine(label + ": " + rendered);
            }
        }

        static void AppendExtraPositionalFields(StringBuilder sb, DiagnosticEvent item, int startIndex)
        {
            if (item == null || item.Data == null) return;
            int labelIndex = startIndex;
            for (int i = startIndex; i < item.Data.Count && i < startIndex + 32; i++)
            {
                string raw = item.Data[i] ?? "";
                labelIndex = i + 1;
                if (raw.Trim().Length == 0) continue;
                string label = "Data " + labelIndex.ToString(CultureInfo.InvariantCulture);
                string rendered = RenderGenericValue(label, raw);
                if (rendered.Length == 0) continue;
                sb.AppendLine(label + ": " + rendered);
            }
        }

        static string NamedValue(List<KeyValuePair<string, string>> fields, string key)
        {
            if (fields == null) return "";
            for (int i = 0; i < fields.Count; i++)
                if (string.Equals(fields[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return fields[i].Value ?? "";
            return "";
        }

        // ------------------------------------------------------------------
        // Application Hang 1002
        // ------------------------------------------------------------------

        static string BuildApplicationHang1002(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            bool named = HasNamedFields(fields);
            string[,] map = {
                { "AppName", "Application", "Application" },
                { "AppVersion", "Application Version", "Application Version" },
                { "ProcessId", "Process ID", "Process Id" },
                { "StartTime", "Start Time", "Process Start Time" },
                { "TerminationTime", "Termination Time", "Termination Time" },
                { "ExeFileName", "Executable File", "Executable Path" },
                { "ReportId", "Report ID", "Report Id" },
                { "PackageFullName", "Package Full Name", "Package Full Name" },
                { "PackageRelativeAppId", "Package Relative App ID", "Package Relative App ID" },
                { "HangType", "Hang Type", "Hang Type" }
            };
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < map.GetLength(0); i++)
            {
                string key = map[i, 0];
                string label = named ? map[i, 1] : map[i, 2];
                string raw = named ? NamedValue(fields, key) :
                    (item.Data != null && i < item.Data.Count ? item.Data[i] : "");
                if (raw == null) raw = "";
                raw = raw.Trim();
                if (raw.Length == 0) continue;
                string rendered;
                switch (key)
                {
                    case "ProcessId":
                        rendered = FormatProcessIdValue(raw);
                        break;
                    case "StartTime":
                        rendered = FormatFileTimeValue(raw, false);
                        break;
                    case "TerminationTime":
                        rendered = FormatFileTimeValue(raw, true);
                        break;
                    case "ExeFileName":
                        rendered = CleanText(raw, 700);
                        break;
                    default:
                        rendered = CleanText(raw, 300);
                        break;
                }
                if (rendered.Length == 0) continue;
                sb.AppendLine(label + ": " + rendered);
            }
            if (named)
            {
                AppendExtraNamedFields(sb, fields, map);
            }
            else if (item != null && item.Data != null)
            {
                AppendExtraPositionalFields(sb, item, map.GetLength(0));
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // .NET Runtime 1026
        // ------------------------------------------------------------------

        static string BuildDotNetRuntime1026(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string raw = "";
            if (item != null && item.Data != null)
            {
                StringBuilder all = new StringBuilder();
                for (int i = 0; i < item.Data.Count; i++)
                {
                    string value = item.Data[i] ?? "";
                    if (value.Trim().Length == 0) continue;
                    if (all.Length > 0) all.Append('\n');
                    all.Append(value);
                }
                raw = all.ToString();
            }
            if (raw.Trim().Length == 0) return null;
            string[] lines = NormalizeLines(raw);
            StringBuilder sb = new StringBuilder();
            bool inStack = false;
            int stackLines = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd();
                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.StartsWith("at ", StringComparison.OrdinalIgnoreCase) &&
                    (line.Length > 0 && char.IsWhiteSpace(line[0])))
                {
                    if (!inStack)
                    {
                        sb.AppendLine("Stack Trace:");
                        inStack = true;
                    }
                    if (stackLines < 80)
                    {
                        sb.AppendLine("  " + trimmed);
                        stackLines++;
                    }
                    else if (stackLines == 80)
                    {
                        sb.AppendLine("  ... (more stack frames)");
                        stackLines++;
                    }
                    continue;
                }
                inStack = false;
                int colon = trimmed.IndexOf(':');
                if (colon > 0)
                {
                    string key = trimmed.Substring(0, colon).Trim();
                    string value = trimmed.Substring(colon + 1).Trim();
                    if (string.Equals(key, "Exception Info", StringComparison.OrdinalIgnoreCase))
                        key = "Exception Type";
                    if (key.Length > 0 && value.Length > 0)
                        sb.AppendLine(key + ": " + CleanText(value, 600));
                    else if (key.Length > 0)
                        sb.AppendLine(key + ": (none)");
                }
                else
                {
                    sb.AppendLine(CleanText(trimmed, 600));
                }
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // Winlogon 7001 / 1002
        // ------------------------------------------------------------------

        static string BuildWinlogon7001(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string tsid = FieldValue(fields, item, "TSId", 0);
            string sid = FieldValue(fields, item, "UserSid", 1);
            StringBuilder sb = new StringBuilder();
            if (tsid.Trim().Length > 0)
                sb.AppendLine("Notification Session ID (TSId): " + CleanText(tsid, 40) +
                    (tsid.Trim() == "1" ? " (console session)" : tsid.Trim() == "0" ? " (services session)" : ""));
            if (sid.Trim().Length > 0) sb.AppendLine("Notification User: " + ResolveSid(sid));
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string BuildWinlogon1002(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string shell = FieldValue(fields, item, "param1", 0);
            StringBuilder sb = new StringBuilder();
            if (shell.Trim().Length > 0)
            {
                sb.AppendLine("Shell Executable Restarted: " + CleanText(shell, 500));
                string name = ExtractProcessName(shell);
                if (name.Length > 0) sb.AppendLine("Shell Process: " + name);
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // Windows Error Reporting 1001 (Application and System)
        // ------------------------------------------------------------------

        static string BuildWerApplication1001(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string[] names = {
                "Bucket", "BucketType", "EventName", "Response", "CabId",
                "P1", "P2", "P3", "P4", "P5", "P6", "P7", "P8", "P9", "P10",
                "AttachedFiles", "StorePath", "AnalysisSymbol", "Rechecking",
                "ReportId", "ReportStatus", "HashedBucket", "CabGuid"
            };
            bool named = HasNamedFields(fields);
            Dictionary<string, string> values = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Length; i++)
            {
                string value = named ? NamedValue(fields, names[i]) :
                    (item.Data != null && i < item.Data.Count ? item.Data[i] : "");
                values[names[i]] = value ?? "";
            }
            string eventName = values["EventName"].Trim();
            StringBuilder sb = new StringBuilder();
            AppendWerText(sb, "Bucket", values["Bucket"]);
            AppendWerText(sb, "Bucket Type", values["BucketType"]);
            AppendWerText(sb, "Event Name", eventName);
            AppendWerText(sb, "Response", values["Response"]);
            if (!IsZeroLike(values["CabId"])) AppendWerText(sb, "Cab ID", values["CabId"]);
            for (int p = 1; p <= 10; p++)
            {
                string key = "P" + p.ToString(CultureInfo.InvariantCulture);
                string value = values[key].Trim();
                if (value.Length == 0) continue;
                string label = WerParameterLabel(eventName, p, value);
                string rendered = WerParameterValue(eventName, p, value);
                if (rendered.Length == 0) continue;
                sb.AppendLine(label + ": " + rendered);
            }
            string attached = values["AttachedFiles"];
            if (attached.Trim().Length > 0)
            {
                string[] attachedLines = NormalizeLines(attached);
                int first = -1, last = -1;
                for (int i = 0; i < attachedLines.Length; i++)
                {
                    if (attachedLines[i].Trim().Length == 0) continue;
                    if (first < 0) first = i;
                    last = i;
                }
                if (first >= 0)
                {
                    sb.AppendLine("Attached Files:");
                    for (int i = first; i <= last && i < first + 40; i++)
                    {
                        string line = attachedLines[i].Trim();
                        if (line.Length > 0) sb.AppendLine("  " + line);
                    }
                }
            }
            AppendWerText(sb, "Report Archive Path", values["StorePath"]);
            AppendWerText(sb, "Analysis Symbol", values["AnalysisSymbol"]);
            if (values["Rechecking"].Trim().Length > 0)
                sb.AppendLine("Rechecking for Solution: " + FormatBoolean(values["Rechecking"]));
            AppendWerText(sb, "Report ID", values["ReportId"]);
            if (!IsZeroLike(values["ReportStatus"]))
            {
                uint status;
                string statusText = values["ReportStatus"].Trim();
                if (TryParseUInt(statusText, false, out status) && status != 0)
                    statusText += " (" + HexUInt(status, 8) + ")";
                sb.AppendLine("Report Status: " + statusText);
            }
            AppendWerText(sb, "Hashed Bucket", values["HashedBucket"]);
            if (!IsZeroLike(values["CabGuid"])) AppendWerText(sb, "Cab GUID", values["CabGuid"]);
            if (named) AppendExtraNamedFields(sb, fields, names);
            else if (item != null && item.Data != null)
                AppendExtraPositionalFields(sb, item, names.Length);
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static void AppendWerText(StringBuilder sb, string label, string value)
        {
            string text = (value ?? "").Trim();
            if (text.Length == 0) return;
            sb.AppendLine(label + ": " + CleanText(text, 400));
        }

        static string WerParameterLabel(string eventName, int index, string value)
        {
            string name = (eventName ?? "").ToLowerInvariant();
            if (name == "appcrash")
            {
                switch (index)
                {
                    case 1: return "Application Name (P1)";
                    case 2: return "Application Version (P2)";
                    case 3: return "Application Timestamp (P3)";
                    case 4: return "Module Name (P4)";
                    case 5: return "Module Version (P5)";
                    case 6: return "Module Timestamp (P6)";
                    case 7: return "Exception Code (P7)";
                    case 8: return "Fault Offset (P8)";
                }
            }
            else if (name == "bluescreen" || name == "livekernelevent")
            {
                if (index == 1) return "Bug Check Code (P1)";
                if (index >= 2 && index <= 6)
                    return "Bug Check Parameter " + (index - 1).ToString(CultureInfo.InvariantCulture) +
                        " (P" + index.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else if (name == "storeagentinstallfailure1")
            {
                switch (index)
                {
                    case 1: return "Operation (P1)";
                    case 2: return "Error Code (P2)";
                    case 3: return "Build (P3)";
                    case 4: return "Revision (P4)";
                    case 5: return "Platform (P5)";
                    case 6: return "Stage (P6)";
                }
            }
            return "P" + index.ToString(CultureInfo.InvariantCulture);
        }

        static string WerParameterValue(string eventName, int index, string value)
        {
            string name = (eventName ?? "").ToLowerInvariant();
            string raw = (value ?? "").Trim();
            if (raw.Length == 0) return "";
            if ((name == "bluescreen" || name == "livekernelevent") && index == 1)
            {
                uint bug;
                if (TryParseUInt(raw, true, out bug) && bug != 0)
                    return raw + " -> " + HexUInt(bug, 8) + " (" + BugCheckName(bug) + ")";
                return raw;
            }
            if (name == "appcrash")
            {
                if ((index == 3 || index == 6) && !IsZeroLike(raw))
                    return FormatUnixTimestampValue(raw);
                if (index == 7)
                {
                    string hint = ExceptionHint(raw);
                    return hint.Length > 0 ? raw + " (" + hint + ")" : raw;
                }
                if (index == 8) return CleanText(raw, 120);
            }
            if (name == "storeagentinstallfailure1" && index == 2)
            {
                uint code;
                if (TryParseUInt(raw, true, out code) && code != 0)
                    return raw + " -> " + DecodeCode(code);
            }
            return CleanText(raw, 400);
        }

        static string BuildWerSystem1001(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string p1 = FieldValue(fields, item, "param1", 0);
            string p2 = FieldValue(fields, item, "param2", 1);
            string p3 = FieldValue(fields, item, "param3", 2);
            StringBuilder sb = new StringBuilder();
            string bugText = p1;
            Match bugMatch = HexTokenPattern.Match(p1 ?? "");
            if (!bugMatch.Success)
                bugMatch = HexTokenPattern.Match(item.Message ?? "");
            uint bug = 0;
            if (bugMatch.Success && TryParseUInt(bugMatch.Value, false, out bug) && bug != 0)
            {
                sb.AppendLine("Bug Check Code: " + HexUInt(bug, 8) + " (" + BugCheckName(bug) + ")");
                List<string> parameters = new List<string>();
                if (!string.IsNullOrEmpty(p1))
                {
                    int open = p1.IndexOf('(');
                    int close = p1.LastIndexOf(')');
                    if (open >= 0 && close > open + 1)
                    {
                        string inside = p1.Substring(open + 1, close - open - 1);
                        string[] parts = inside.Split(',');
                        for (int i = 0; i < parts.Length && i < 6; i++)
                        {
                            string token = parts[i].Trim();
                            if (token.Length > 0) parameters.Add(token);
                        }
                    }
                }
                if (parameters.Count > 0)
                    sb.AppendLine("Bug Check Parameters: " + string.Join(", ", parameters.ToArray()));
            }
            else if (!string.IsNullOrEmpty(bugText) && bugText.Trim().Length > 0)
            {
                sb.AppendLine("Bug Check: " + CleanText(bugText, 300));
            }
            if (!string.IsNullOrEmpty(p2) && p2.Trim().Length > 0)
                sb.AppendLine("Crash Dump File: " + CleanText(p2, 500));
            if (!string.IsNullOrEmpty(p3) && p3.Trim().Length > 0)
                sb.AppendLine("Report ID: " + CleanText(p3, 200));
            if (sb.Length == 0) return null;
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // Windows Error Reporting 1026 and General decode helpers
        // ------------------------------------------------------------------

        static string FormatUnixTimestampValue(string raw)
        {
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            uint seconds;
            if (!TryParseUInt(text, true, out seconds)) return CleanText(text, 80);
            if (seconds == 0 || seconds == 0xFFFFFFFFu) return text + " (not set)";
            try
            {
                DateTime time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                    .AddSeconds((double)seconds);
                return text + " (" + time.ToString("yyyy-MM-dd HH:mm:ss 'UTC'",
                    CultureInfo.InvariantCulture) + ")";
            }
            catch
            {
                return text;
            }
        }

        static string FormatFileTimeValue(string raw, bool allowSentinel)
        {
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            ulong value;
            if (!TryParseULong(text, out value)) return CleanText(text, 80);
            if (value == 0)
                return text + " (not set)";
            if (allowSentinel && value == 0xFFFFFFFFUL)
                return text + " (not set / no termination time recorded)";
            try
            {
                DateTime time = DateTime.FromFileTimeUtc(unchecked((long)value));
                if (time.Year < 1980 || time.Year > 2200) return CleanText(text, 80);
                return text + " (" + time.ToString("yyyy-MM-dd HH:mm:ss.fff 'UTC'",
                    CultureInfo.InvariantCulture) + ")";
            }
            catch
            {
                return CleanText(text, 80);
            }
        }

        static string FormatProcessIdValue(string raw)
        {
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            uint value;
            bool preferHex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            if (!TryParseUInt(text, preferHex, out value)) return CleanText(text, 80);
            string decimalText = value.ToString(CultureInfo.InvariantCulture);
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                text.IndexOfAny(new[] { 'a', 'b', 'c', 'd', 'e', 'f', 'A', 'B', 'C', 'D', 'E', 'F' }) >= 0)
                return "0x" + value.ToString("X", CultureInfo.InvariantCulture) + " (" + decimalText + ")";
            return text;
        }

        // ------------------------------------------------------------------
        // Kernel-Boot 153 / 156 (VBS) and 18, TPM 18, BTHUSB 18
        // ------------------------------------------------------------------

        static string BuildKernelBootVbs(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string statusRaw = FieldValue(fields, item, "Status", 0);
            string reasonRaw = FieldValue(fields, item, "EnableDisableReason", 1);
            string policyRaw = FieldValue(fields, item, "VsmPolicy", 2);
            StringBuilder sb = new StringBuilder();
            if (statusRaw.Trim().Length > 0)
            {
                uint status;
                if (TryParseUInt(statusRaw, false, out status) && status == 0)
                    sb.AppendLine("Status: 0 (no error)");
                else
                    sb.AppendLine("Status: " + FormatStatus(statusRaw));
            }
            if (reasonRaw.Trim().Length > 0)
            {
                uint reason;
                string reasonText = CleanText(reasonRaw, 80);
                if (TryParseUInt(reasonRaw, false, out reason))
                    reasonText = VbsEnableDisableReason(reason);
                sb.AppendLine("Enable/Disable Reason: " + reasonText);
            }
            if (policyRaw.Trim().Length > 0)
            {
                uint policy;
                if (TryParseUInt(policyRaw, false, out policy))
                    sb.AppendLine("VBS Policy: " + HexUInt(policy, 8) + " (" + VbsPolicyBits(policy) + ")");
                else
                    sb.AppendLine("VBS Policy: " + CleanText(policyRaw, 120));
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string VbsEnableDisableReason(uint reason)
        {
            string text = reason.ToString(CultureInfo.InvariantCulture);
            switch (reason)
            {
                case 0: return "0 (not specified)";
                case 5: return "5 (VBS is disabled because the hypervisor is unavailable)";
                default: return text;
            }
        }

        static string VbsPolicyBits(uint policy)
        {
            List<string> parts = new List<string>();
            if ((policy & 0x1u) != 0) parts.Add("VBS Enabled");
            if ((policy & 0x2u) != 0) parts.Add("VSM Required");
            if ((policy & 0x200u) != 0) parts.Add("Boot Chain Signer Soft Enforced");
            uint known = 0x1u | 0x2u | 0x200u;
            uint remaining = policy & ~known;
            if (remaining != 0) parts.Add("other bits " + HexUInt(remaining, 8));
            if (parts.Count == 0) return "none";
            return string.Join(", ", parts.ToArray());
        }

        static string BuildKernelBoot18(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            string count = FieldValue(fields, item, "EntryCount", 0);
            StringBuilder sb = new StringBuilder();
            if (count.Trim().Length > 0)
                sb.AppendLine("Boot Options Count: " + CleanText(count, 80));
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string BuildTpm18(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            string driver = FieldValue(fields, item, "driverFile", 0);
            string line = FieldValue(fields, item, "lineNumber", 1);
            string data = FieldValue(fields, item, "Data", 2);
            if (driver.Trim().Length > 0)
            {
                uint value;
                string text = CleanText(driver, 80);
                if (TryParseUInt(driver, false, out value))
                    text += " (" + value.ToString(CultureInfo.InvariantCulture) + ")";
                sb.AppendLine("TPM Driver File: " + text);
            }
            if (line.Trim().Length > 0) sb.AppendLine("TPM Driver Line Number: " + CleanText(line, 80));
            if (data.Trim().Length > 0) sb.AppendLine("TPM Data: " + CleanText(data, 120));
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string BuildBthUsb18(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            byte[] binary = ReadEventBinary(eventElement);
            StringBuilder sb = new StringBuilder();
            if (binary != null && binary.Length > 0)
                sb.AppendLine("Bluetooth Event Data: " + binary.Length.ToString(CultureInfo.InvariantCulture) +
                    " bytes of binary data (not shown)");
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // Kernel-Processor-Power 55
        // ------------------------------------------------------------------

        static string BuildProcessorPower55(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            bool named = HasNamedFields(fields);
            string group = named ? NamedValue(fields, "Group") : GetData(item, 0);
            string number = named ? NamedValue(fields, "Number") : GetData(item, 1);
            string idleCount = named ? NamedValue(fields, "IdleStateCount") : GetData(item, 2);
            string idleImpl = named ? NamedValue(fields, "IdleImplementation") : GetData(item, 3);
            string freq = named ? NamedValue(fields, "NominalFrequency") : GetData(item, 4);
            string maxPerf = named ? NamedValue(fields, "MaximumPerformancePercent") : GetData(item, 5);
            string minPerf = named ? NamedValue(fields, "MinimumPerformancePercent") : GetData(item, 6);
            string minThrottle = named ? NamedValue(fields, "MinimumThrottlePercent") : GetData(item, 7);
            string perfImpl = named ? NamedValue(fields, "PerformanceImplementation") : GetData(item, 8);
            StringBuilder sb = new StringBuilder();
            if (number.Trim().Length > 0)
                sb.AppendLine("Processor: " + number.Trim() +
                    (group.Trim().Length > 0 ? " (group " + group.Trim() + ")" : ""));
            if (idleCount.Trim().Length > 0)
                sb.AppendLine("Idle State Count: " + idleCount.Trim());
            if (idleImpl.Trim().Length > 0)
                sb.AppendLine("Idle State Type: " + IdleImplementationName(idleImpl));
            if (freq.Trim().Length > 0)
                sb.AppendLine("Nominal Frequency: " + freq.Trim() + " MHz");
            if (maxPerf.Trim().Length > 0)
                sb.AppendLine("Maximum Performance: " + PercentValue(maxPerf));
            if (minPerf.Trim().Length > 0)
                sb.AppendLine("Minimum Performance: " + PercentValue(minPerf));
            if (minThrottle.Trim().Length > 0)
                sb.AppendLine("Minimum Throttle: " + minThrottle.Trim() + "%");
            if (perfImpl.Trim().Length > 0)
                sb.AppendLine("Performance State Type: " + PerformanceImplementationName(perfImpl));
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string GetData(DiagnosticEvent item, int index)
        {
            if (item == null || item.Data == null || index < 0 || index >= item.Data.Count) return "";
            return item.Data[index] ?? "";
        }

        static string PercentValue(string raw)
        {
            string text = raw.Trim();
            uint value;
            if (TryParseUInt(text, false, out value))
                return text + "% (" + (value / 100.0).ToString("0.00", CultureInfo.InvariantCulture) +
                    "x nominal)";
            return text + "%";
        }

        static string IdleImplementationName(string raw)
        {
            string text = raw.Trim();
            uint value;
            if (!TryParseUInt(text, false, out value)) return text;
            if (value == 1) return "ACPI Idle (C) States (1)";
            return text;
        }

        static string PerformanceImplementationName(string raw)
        {
            string text = raw.Trim();
            uint value;
            if (!TryParseUInt(text, false, out value)) return text;
            if (value == 3) return "ACPI Collaborative Processor Performance Control (3)";
            return text;
        }

        // ------------------------------------------------------------------
        // Kernel-General 11 / 15
        // ------------------------------------------------------------------

        static string BuildKernelGeneral(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            bool named = HasNamedFields(fields);
            StringBuilder sb = new StringBuilder();
            if (item.Id == 11)
            {
                string path = FieldValue(fields, item, "ExtraString", 1);
                string tm = FieldValue(fields, item, "TmId", 2);
                string rm = FieldValue(fields, item, "RmId", 3);
                string status = FieldValue(fields, item, "Status", 4);
                string internalCode = FieldValue(fields, item, "InternalCode", 5);
                if (path.Trim().Length > 0) sb.AppendLine("Hive Path: " + CleanText(path, 500));
                if (tm.Trim().Length > 0) sb.AppendLine("Transaction Manager ID: " + CleanText(tm, 80));
                if (rm.Trim().Length > 0) sb.AppendLine("Resource Manager ID: " + CleanText(rm, 80));
                if (status.Trim().Length > 0) sb.AppendLine("Status: " + FormatStatus(status));
                if (internalCode.Trim().Length > 0)
                    sb.AppendLine("Internal Code: " + CleanText(internalCode, 80));
            }
            else
            {
                string hive = FieldValue(fields, item, "HiveName", 1);
                string original = FieldValue(fields, item, "OriginalSize", 2);
                string newSize = FieldValue(fields, item, "NewSize", 3);
                if (hive.Trim().Length > 0) sb.AppendLine("Hive Path: " + CleanText(hive, 500));
                if (original.Trim().Length > 0) sb.AppendLine("Original Size: " + FormatByteSize(original));
                if (newSize.Trim().Length > 0) sb.AppendLine("New Size: " + FormatByteSize(newSize));
            }
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string FormatByteSize(string raw)
        {
            string text = (raw ?? "").Trim();
            ulong value;
            if (!ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                return text;
            double mb = value / (1024.0 * 1024.0);
            return value.ToString("N0", CultureInfo.InvariantCulture) + " bytes (" +
                mb.ToString("0.00", CultureInfo.InvariantCulture) + " MB)";
        }

        // ------------------------------------------------------------------
        // NTFS, storage, NVIDIA, display
        // ------------------------------------------------------------------

        static bool IsStorageProvider(string provider)
        {
            return provider.Contains("disk") || provider.Contains("storport") ||
                provider.Contains("nvme") || provider.Contains("ntfs") ||
                provider.Contains("volmgr") || provider.Contains("volume") ||
                provider.Contains("storahci") || provider.Contains("stornvme") ||
                provider.Contains("partmgr");
        }

        static string BuildNtfs(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            if (item.Id == 98)
            {
                string drive = FieldValue(fields, item, "DriveName", 0);
                string device = FieldValue(fields, item, "DeviceName", 1);
                string state = FieldValue(fields, item, "CorruptionActionState", 2);
                StringBuilder sb = new StringBuilder();
                if (device.Trim().Length > 0)
                {
                    string line = "Volume: ";
                    if (drive.Trim().Length > 0) line += drive.Trim() + " ";
                    line += "(" + CleanText(device, 400) + ")";
                    sb.AppendLine(line);
                }
                else if (drive.Trim().Length > 0)
                {
                    sb.AppendLine("Volume: " + CleanText(drive, 200));
                }
                if (state.Trim().Length > 0)
                {
                    uint stateValue;
                    string stateText = CleanText(state, 80);
                    if (TryParseUInt(state, false, out stateValue) && stateValue == 0)
                        stateText += " (healthy / no action currently needed)";
                    sb.AppendLine("Corruption Action State: " + stateText);
                }
                if (sb.Length == 0) return null;
                AppendSystemContext(sb, eventElement);
                return sb.ToString().TrimEnd();
            }
            if (item.Id == 55 && !HasNamedFields(fields))
            {
                StringBuilder sb = new StringBuilder();
                if (item.Data != null)
                {
                    for (int i = 0; i < item.Data.Count && i < 12; i++)
                    {
                        string value = CleanText(item.Data[i] ?? "", 500);
                        if (value.Length == 0 || IsZeroLike(value) || IsBinaryBlob(value)) continue;
                        string label = LooksLikeDevicePath(value) ? "Volume / Device" :
                            "Detail " + (i + 1).ToString(CultureInfo.InvariantCulture);
                        sb.AppendLine(label + ": " + value);
                    }
                }
                if (sb.Length == 0) return null;
                AppendSystemContext(sb, eventElement);
                return sb.ToString().TrimEnd();
            }
            StringBuilder namedSb = new StringBuilder();
            if (HasNamedFields(fields))
            {
                for (int i = 0; i < fields.Count; i++)
                {
                    string key = fields[i].Key ?? "";
                    string raw = fields[i].Value ?? "";
                    string line = FormatNtfsField(key, raw);
                    if (line.Length > 0) namedSb.AppendLine(line);
                }
            }
            else if (item.Data != null && item.Data.Count > 0)
            {
                for (int i = 0; i < item.Data.Count && i < 24; i++)
                {
                    string value = (item.Data[i] ?? "").Trim();
                    if (value.Length == 0 || IsZeroLike(value) || IsBinaryBlob(value)) continue;
                    string label = LooksLikeDevicePath(value) ? "Volume / Device" :
                        GuidPattern.IsMatch(value) ? "GUID" : "Data " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    namedSb.AppendLine(label + ": " + CleanText(value, 400));
                }
            }
            if (namedSb.Length == 0) return null;
            AppendSystemContext(namedSb, eventElement);
            return namedSb.ToString().TrimEnd();
        }

        static string FormatNtfsField(string key, string raw)
        {
            string text = (raw ?? "").Trim();
            string lowerKey = (key ?? "").ToLowerInvariant();
            if (text.Length == 0) return "";
            if (lowerKey.EndsWith("length", StringComparison.Ordinal)) return "";
            if (lowerKey == "volumecorrelationid" || lowerKey == "volumecorrelationid")
                return "Volume Correlation ID: " + CleanText(text, 100);
            if (lowerKey == "volumeid" || lowerKey == "volumeguid" || lowerKey == "volumename")
            {
                if (IsZeroLike(text)) return "";
                string label = lowerKey == "volumeid" ? "Volume ID" :
                    lowerKey == "volumeguid" ? "Volume GUID" : "Volume Name";
                return label + ": " + CleanText(text, 300);
            }
            if (lowerKey == "volumelabel") return "Volume Label: " + CleanText(text, 200);
            if (lowerKey == "devicename" || lowerKey == "device")
                return "Device: " + CleanText(text, 400);
            if (lowerKey.Contains("failurestatus") || lowerKey == "status")
            {
                if (IsZeroLike(text)) return "";
                return "Failure Status: " + FormatStatus(text);
            }
            if (lowerKey.Contains("deviceguid"))
            {
                if (IsZeroLike(text)) return "";
                return "Device GUID: " + CleanText(text, 100);
            }
            if (lowerKey.Contains("manufacturer"))
                return "Device Manufacturer: " + CleanText(text, 200);
            if (lowerKey.Contains("model"))
                return "Device Model: " + CleanText(text, 200);
            if (lowerKey.Contains("revision"))
                return "Device Revision: " + CleanText(text, 100);
            if (lowerKey.Contains("bustype"))
            {
                uint bus;
                string busText = CleanText(text, 80);
                if (TryParseUInt(text, false, out bus)) busText = StorageBusTypeName(bus);
                return "Bus Type: " + busText;
            }
            if (lowerKey.Contains("adapterserial"))
            {
                if (IsZeroLike(text)) return "";
                return "Adapter Serial Number: " + CleanText(text, 200);
            }
            if (lowerKey.Contains("serial"))
            {
                if (IsZeroLike(text)) return "";
                return "Device Serial Number: " + CleanText(text, 200);
            }
            if (IsZeroLike(text)) return "";
            string friendly = FriendlyName(key);
            string rendered = RenderGenericValue(friendly, raw);
            if (rendered.Length == 0) return "";
            return friendly + ": " + rendered;
        }

        static string StorageBusTypeName(uint value)
        {
            string name;
            switch (value)
            {
                case 0: name = "Unknown"; break;
                case 1: name = "SCSI"; break;
                case 2: name = "ATAPI"; break;
                case 3: name = "ATA"; break;
                case 4: name = "IEEE 1394"; break;
                case 5: name = "SSA"; break;
                case 6: name = "Fibre Channel"; break;
                case 7: name = "USB"; break;
                case 8: name = "RAID"; break;
                case 9: name = "iSCSI"; break;
                case 10: name = "SAS"; break;
                case 11: name = "SATA"; break;
                case 12: name = "SD"; break;
                case 13: name = "MMC"; break;
                case 14: name = "Virtual"; break;
                case 15: name = "File-Backed Virtual"; break;
                case 16: name = "Storage Spaces"; break;
                case 17: name = "NVMe"; break;
                case 18: name = "SCM"; break;
                case 19: name = "UFS"; break;
                default: return value.ToString(CultureInfo.InvariantCulture);
            }
            return name + " (" + value.ToString(CultureInfo.InvariantCulture) + ")";
        }

        static bool LooksLikeDevicePath(string value)
        {
            string text = (value ?? "").Trim();
            if (text.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith(@"\??\", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase)) return true;
            if (text.Length >= 3 && char.IsLetter(text[0]) && text[1] == ':' &&
                (text[2] == '\\' || text[2] == '/')) return true;
            return false;
        }

        static string BuildStorage(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            if (HasNamedFields(fields))
            {
                for (int i = 0; i < fields.Count; i++)
                {
                    string key = fields[i].Key ?? "";
                    string raw = fields[i].Value ?? "";
                    if (key.Length == 0) continue;
                    string lowerKey = key.ToLowerInvariant();
                    if (lowerKey.Contains("length")) continue;
                    string text = raw.Trim();
                    if (text.Length == 0 || IsZeroLike(text)) continue;
                    if (IsBinaryBlob(text)) continue;
                    if (lowerKey.Contains("devicename") || lowerKey == "device")
                    {
                        sb.AppendLine("Device: " + CleanText(text, 400));
                        continue;
                    }
                    if (lowerKey.Contains("drivename"))
                    {
                        sb.AppendLine("Drive: " + CleanText(text, 200));
                        continue;
                    }
                    if (lowerKey.Contains("volumename") || lowerKey == "volume")
                    {
                        sb.AppendLine("Volume: " + CleanText(text, 400));
                        continue;
                    }
                    if (lowerKey.Contains("status") || lowerKey.Contains("errorcode") ||
                        lowerKey.Contains("failurestatus") || lowerKey.Contains("ntstatus") ||
                        lowerKey == "error")
                    {
                        sb.AppendLine(FriendlyName(key) + ": " + FormatStatus(text));
                        continue;
                    }
                    if (lowerKey.Contains("bustype"))
                    {
                        uint bus;
                        string busText = CleanText(text, 80);
                        if (TryParseUInt(text, false, out bus)) busText = StorageBusTypeName(bus);
                        sb.AppendLine("Bus Type: " + busText);
                        continue;
                    }
                    string friendly = FriendlyName(key);
                    string rendered = RenderGenericValue(friendly, raw);
                    if (rendered.Length > 0) sb.AppendLine(friendly + ": " + rendered);
                }
            }
            else if (item.Data != null)
            {
                for (int i = 0; i < item.Data.Count && i < 32; i++)
                {
                    string value = (item.Data[i] ?? "").Trim();
                    if (value.Length == 0 || IsZeroLike(value) || IsBinaryBlob(value)) continue;
                    if (LooksLikeDevicePath(value))
                    {
                        bool volumePath = value.IndexOf("HarddiskVolume", StringComparison.OrdinalIgnoreCase) >= 0;
                        sb.AppendLine((volumePath ? "Volume: " : "Device: ") + CleanText(value, 400));
                        continue;
                    }
                    uint code;
                    if (TryParseUInt(value, false, out code) && !IsDecimalOnly(value) &&
                        (code >= 0xC0000000u || (code & 0xFFFF0000u) == 0x80070000u))
                    {
                        sb.AppendLine("Status: " + FormatStatus(value));
                        continue;
                    }
                    if (IsDecimalOnly(value))
                    {
                        if (value.Length >= 5)
                            sb.AppendLine("Status / Error Code: " + FormatStatus(value));
                        continue;
                    }
                    string cleaned = CleanText(value, 500);
                    if (cleaned.Length > 0) sb.AppendLine("Detail: " + cleaned);
                }
            }
            if (sb.Length == 0) return null;
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static bool IsDecimalOnly(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
                if (text[i] < '0' || text[i] > '9') return false;
            return true;
        }

        static string BuildNvidia153(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            string device = FieldValue(fields, item, "param1", 0);
            string detail = FieldValue(fields, item, "param2", 1);
            if (device.Trim().Length > 0)
                sb.AppendLine("Graphics Device: " + CleanText(device, 200));
            if (detail.Trim().Length > 0)
            {
                sb.AppendLine("Driver Error: " + CleanText(detail, 300));
                Match match = Regex.Match(detail, @"GPUID:\s*(\d+)", RegexOptions.IgnoreCase);
                uint gpu;
                if (match.Success && uint.TryParse(match.Groups[1].Value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out gpu))
                    sb.AppendLine("GPU ID: " + gpu.ToString(CultureInfo.InvariantCulture) +
                        " (0x" + gpu.ToString("X", CultureInfo.InvariantCulture) + ")");
            }
            if (sb.Length == 0) return null;
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        static string BuildDisplay4101(DiagnosticEvent item, XmlElement eventElement,
            List<KeyValuePair<string, string>> fields)
        {
            StringBuilder sb = new StringBuilder();
            string message = item.Message ?? "";
            Match driverMatch = Regex.Match(message,
                @"Display driver\s+(.+?)\s+stopped responding", RegexOptions.IgnoreCase);
            if (driverMatch.Success)
                sb.AppendLine("Display Driver: " + CleanText(driverMatch.Groups[1].Value, 120));
            if (item.Data != null)
            {
                for (int i = 0; i < item.Data.Count && i < 12; i++)
                {
                    string value = CleanText(item.Data[i] ?? "", 300);
                    if (value.Length == 0 || IsZeroLike(value) || IsBinaryBlob(value)) continue;
                    string label = LooksLikeDevicePath(value) ? "Display Device" : "Detail";
                    sb.AppendLine(label + ": " + value);
                }
            }
            if (sb.Length == 0) return null;
            AppendSystemContext(sb, eventElement);
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------
        // Positional labels kept for the generic fallback
        // ------------------------------------------------------------------

        public static string PositionalLabel(DiagnosticEvent item, int index)
        {
            if (item == null) return null;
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
                    "Package Relative App ID"
                };
                return index < names.Length ? names[index] : null;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Status, error, exception, bug check and shutdown reason decoders
        // ------------------------------------------------------------------

        public static string FormatStatus(string raw)
        {
            string text = CleanText(raw, 200);
            if (text.Length == 0) return "";
            uint value;
            if (!TryParseUInt(text, false, out value)) return text;
            if (value == 0) return text;
            string code = HexUInt(value, 8);
            string hint = StatusHint(value);
            if (hint.Length == 0 && (value & 0xFFFF0000u) == 0x80070000u)
            {
                string message = Win32Message((int)(value & 0xFFFFu));
                if (message.Length > 0) hint = message;
            }
            if (hint.Length == 0 && value >= 0x80000000u && value < 0xC0000000u)
                hint = HResultMessage(value);
            return hint.Length == 0 ? code : code + " (" + hint + ")";
        }

        public static string StatusHint(uint value)
        {
            switch (value)
            {
                case 0xC0000001u: return "STATUS_UNSUCCESSFUL \u2014 The requested operation was unsuccessful.";
                case 0xC0000002u: return "STATUS_NOT_IMPLEMENTED \u2014 The requested operation is not implemented.";
                case 0xC0000005u: return "STATUS_ACCESS_VIOLATION \u2014 The thread tried to read or write a virtual address it does not have access to.";
                case 0xC0000006u: return "STATUS_IN_PAGE_ERROR \u2014 The requested page could not be read from the backing store.";
                case 0xC0000008u: return "STATUS_INVALID_HANDLE \u2014 An invalid handle was specified.";
                case 0xC000000Du: return "STATUS_INVALID_PARAMETER \u2014 An invalid parameter was passed to a service or function.";
                case 0xC000000Eu: return "STATUS_NO_SUCH_DEVICE \u2014 A device which does not exist was specified.";
                case 0xC000000Fu: return "STATUS_NO_SUCH_FILE \u2014 A required file could not be found.";
                case 0xC0000010u: return "STATUS_INVALID_DEVICE_REQUEST \u2014 The specified request is not a valid operation for the target device.";
                case 0xC0000011u: return "STATUS_END_OF_FILE \u2014 The end-of-file marker was reached.";
                case 0xC0000013u: return "STATUS_NO_MEDIA_IN_DEVICE \u2014 There is no media in the specified device.";
                case 0xC0000017u: return "STATUS_NO_MEMORY \u2014 Not enough memory resources are available.";
                case 0xC000001Du: return "STATUS_ILLEGAL_INSTRUCTION \u2014 An attempt was made to execute an illegal instruction.";
                case 0xC0000022u: return "STATUS_ACCESS_DENIED \u2014 Access is denied to the requested resource.";
                case 0xC0000032u: return "STATUS_DISK_CORRUPT_ERROR \u2014 The disk structure is corrupt and unusable.";
                case 0xC0000034u: return "STATUS_OBJECT_NAME_NOT_FOUND \u2014 Object name not found.";
                case 0xC000003Au: return "STATUS_OBJECT_PATH_NOT_FOUND \u2014 Object path not found.";
                case 0xC000003Eu: return "STATUS_DATA_ERROR \u2014 A data error (cyclic redundancy check) was detected.";
                case 0xC000003Fu: return "STATUS_CRC_ERROR \u2014 The cyclic redundancy check did not match the data received.";
                case 0xC0000043u: return "STATUS_SHARING_VIOLATION \u2014 The file or device is in use and cannot be accessed.";
                case 0xC000007Bu: return "STATUS_INVALID_IMAGE_FORMAT \u2014 The file is not a valid Windows image or is corrupt.";
                case 0xC000007Fu: return "STATUS_DISK_FULL \u2014 The disk is full.";
                case 0xC0000094u: return "STATUS_INTEGER_DIVIDE_BY_ZERO \u2014 An integer division by zero occurred.";
                case 0xC0000095u: return "STATUS_INTEGER_OVERFLOW \u2014 An integer overflow occurred.";
                case 0xC0000096u: return "STATUS_PRIVILEGED_INSTRUCTION \u2014 A privileged instruction was executed.";
                case 0xC0000098u: return "STATUS_FILE_INVALID \u2014 The file is corrupt or invalid.";
                case 0xC000009Au: return "STATUS_INSUFFICIENT_RESOURCES \u2014 There are not enough resources to complete the operation.";
                case 0xC000009Cu: return "STATUS_DEVICE_DATA_ERROR \u2014 The device has a bad block or bad data.";
                case 0xC000009Du: return "STATUS_DEVICE_NOT_CONNECTED \u2014 The device is not connected.";
                case 0xC00000A2u: return "STATUS_MEDIA_WRITE_PROTECTED \u2014 The media is write protected.";
                case 0xC00000A3u: return "STATUS_DEVICE_NOT_READY \u2014 The device is not ready.";
                case 0xC00000B5u: return "STATUS_IO_TIMEOUT \u2014 The I/O operation timed out.";
                case 0xC00000BBu: return "STATUS_NOT_SUPPORTED \u2014 The request is not supported.";
                case 0xC00000FDu: return "STATUS_STACK_OVERFLOW \u2014 A stack overflow occurred.";
                case 0xC0000102u: return "STATUS_FILE_CORRUPT_ERROR \u2014 The file or directory is corrupt and unreadable.";
                case 0xC0000120u: return "STATUS_CANCELLED \u2014 The operation was cancelled.";
                case 0xC0000135u: return "STATUS_DLL_NOT_FOUND \u2014 A required DLL was not found.";
                case 0xC0000139u: return "STATUS_ENTRYPOINT_NOT_FOUND \u2014 The procedure entry point could not be located.";
                case 0xC0000142u: return "STATUS_DLL_INIT_FAILED \u2014 A dynamic link library initialization routine failed.";
                case 0xC000014Fu: return "STATUS_UNRECOGNIZED_VOLUME \u2014 The volume does not contain a recognized file system.";
                case 0xC0000185u: return "STATUS_IO_DEVICE_ERROR \u2014 The I/O device reported an I/O error.";
                case 0xC000021Au: return "STATUS_SYSTEM_PROCESS_TERMINATED \u2014 A critical system process terminated unexpectedly.";
                case 0xC000026Cu: return "STATUS_DRIVER_UNABLE_TO_LOAD \u2014 The driver could not be loaded.";
                case 0xC000027Bu: return "STATUS_STOWED_EXCEPTION \u2014 An application-internal exception occurred.";
                case 0xC0000365u: return "STATUS_FAILED_DRIVER_ENTRY \u2014 The driver was not loaded because it failed its initialization call.";
                case 0xC0000374u: return "STATUS_HEAP_CORRUPTION \u2014 A heap corruption was detected.";
                case 0xC0000409u: return "STATUS_STACK_BUFFER_OVERRUN \u2014 Fast fail: stack buffer overrun or security check failure.";
                case 0xC0000420u: return "STATUS_ASSERTION_FAILURE \u2014 An assertion failure occurred.";
                case 0xC0000428u: return "STATUS_INVALID_IMAGE_HASH \u2014 Windows cannot verify the digital signature for this file.";
                default: return "";
            }
        }

        public static string ExceptionHint(string code)
        {
            string text = (code ?? "").Trim().ToLowerInvariant();
            if (text.StartsWith("0x", StringComparison.Ordinal)) text = text.Substring(2);
            switch (text)
            {
                case "c0000005": return "Access violation";
                case "c0000006": return "In page error";
                case "c0000008": return "Invalid handle";
                case "c000000d": return "Invalid parameter";
                case "c0000017": return "Out of memory";
                case "c000001d": return "Illegal instruction";
                case "c0000022": return "Access denied";
                case "c0000034": return "Object name not found";
                case "c000003e": return "Data error / CRC";
                case "c000007b": return "Invalid image format";
                case "c0000094": return "Integer divide by zero";
                case "c0000095": return "Integer overflow";
                case "c0000096": return "Privileged instruction";
                case "c00000fd": return "Stack overflow";
                case "c0000135": return "DLL not found";
                case "c0000142": return "DLL initialization failed";
                case "c0000374": return "Heap corruption";
                case "c0000409": return "Stack buffer overrun / fast fail";
                case "c0000420": return "Assertion failure";
                case "c0000428": return "Invalid image hash (code integrity)";
                case "80000003": return "Breakpoint";
                case "e0434352": return ".NET exception";
                case "e06d7363": return "C++ exception";
                default: return "";
            }
        }

        public static string FormatErrorText(string raw)
        {
            string text = CleanText(raw, 220);
            if (text.Length == 0) return "";
            if (text.StartsWith("%%", StringComparison.Ordinal))
            {
                string rest = text.Substring(2).Trim();
                uint messageId;
                if (TryParseUInt(rest, false, out messageId) && messageId != 0)
                    return DecodeCode(messageId);
                return text;
            }
            uint direct;
            if (TryParseUInt(text, false, out direct) && direct != 0)
            {
                if (direct <= 0xFFFFu || (direct & 0xFFFF0000u) == 0x80070000u ||
                    direct >= 0x80000000u)
                    return DecodeCode(direct);
            }
            return text;
        }

        static string DecodeCode(uint code)
        {
            string codeText = HexUInt(code, 8);
            if ((code & 0xFFFF0000u) == 0x80070000u && (code & 0xFFFFu) != 0)
            {
                string message = Win32Message((int)(code & 0xFFFFu));
                return message.Length > 0 ? codeText + " (" + message + ")" : codeText;
            }
            if (code > 0 && code <= 0xFFFFu)
            {
                string message = Win32Message((int)code);
                return message.Length > 0 ? codeText + " (" + message + ")" : codeText;
            }
            if (code >= 0xC0000000u)
            {
                string hint = StatusHint(code);
                return hint.Length > 0 ? codeText + " (" + hint + ")" : codeText;
            }
            if (code >= 0x80000000u)
            {
                string message = HResultMessage(code);
                return message.Length > 0 ? codeText + " (" + message + ")" : codeText;
            }
            return codeText;
        }

        static string Win32Message(int code)
        {
            try
            {
                string message = new System.ComponentModel.Win32Exception(code).Message;
                if (!string.IsNullOrEmpty(message))
                {
                    message = UnicodeUnescape(message);
                    return CleanText(message, 200);
                }
            }
            catch
            {
            }
            return "";
        }

        static string UnicodeUnescape(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\\' && i + 5 < text.Length && text[i + 1] == 'u')
                {
                    int value;
                    if (int.TryParse(text.Substring(i + 2, 4), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out value))
                    {
                        sb.Append((char)value);
                        i += 5;
                        continue;
                    }
                }
                sb.Append(text[i]);
            }
            return sb.ToString();
        }

        static string HResultMessage(uint code)
        {
            switch (code)
            {
                case 0x80004001u: return "E_NOTIMPL \u2014 Not implemented";
                case 0x80004002u: return "E_NOINTERFACE \u2014 No such interface supported";
                case 0x80004003u: return "E_POINTER \u2014 Invalid pointer";
                case 0x80004004u: return "E_ABORT \u2014 Operation aborted";
                case 0x80004005u: return "E_FAIL \u2014 Unspecified error";
                case 0x8007000Eu: return "E_OUTOFMEMORY \u2014 Not enough memory";
                case 0x80070057u: return "E_INVALIDARG \u2014 The parameter is incorrect";
                case 0x80040154u: return "REGDB_E_CLASSNOTREG \u2014 Class not registered";
                case 0x800401F3u: return "CO_E_CLASSSTRING \u2014 Invalid class string";
                case 0x80070032u: return "ERROR_NOT_SUPPORTED \u2014 The request is not supported";
            }
            try
            {
                Exception ex = Marshal.GetExceptionForHR(unchecked((int)code));
                if (ex != null)
                {
                    string message = (ex.Message ?? "").Trim();
                    if (message.Length > 0 &&
                        message.IndexOf("Unknown error", StringComparison.OrdinalIgnoreCase) < 0 &&
                        message.IndexOf("completed successfully", StringComparison.OrdinalIgnoreCase) < 0 &&
                        message.IndexOf("0x", StringComparison.OrdinalIgnoreCase) < 0)
                        return CleanText(message, 200);
                }
            }
            catch
            {
            }
            return "";
        }

        public static string BugCheckName(uint code)
        {
            switch (code)
            {
                case 0x0Au: return "IRQL_NOT_LESS_OR_EQUAL \u2014 A kernel-mode driver accessed paged memory at a bad IRQL.";
                case 0x1Au: return "MEMORY_MANAGEMENT \u2014 A memory management error occurred.";
                case 0x1Eu: return "KMODE_EXCEPTION_NOT_HANDLED \u2014 A kernel-mode program generated an unhandled exception.";
                case 0x24u: return "NTFS_FILE_SYSTEM \u2014 An NTFS file system problem occurred.";
                case 0x3Bu: return "SYSTEM_SERVICE_EXCEPTION \u2014 An exception occurred while executing a system service routine.";
                case 0x4Eu: return "PFN_LIST_CORRUPT \u2014 The page frame number list was corrupted.";
                case 0x50u: return "PAGE_FAULT_IN_NONPAGED_AREA \u2014 Referenced memory was not in the paged pool.";
                case 0x7Bu: return "INACCESSIBLE_BOOT_DEVICE \u2014 Windows lost access to the system partition during startup.";
                case 0x7Eu: return "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED \u2014 A system thread generated an unhandled exception.";
                case 0x9Cu: return "MACHINE_CHECK_EXCEPTION \u2014 A fatal machine check exception occurred (CPU or hardware).";
                case 0xC2u: return "BAD_POOL_CALLER \u2014 A kernel-mode driver made an invalid pool request.";
                case 0xC5u: return "DRIVER_CORRUPTED_EXPOOL \u2014 A driver corrupted an executive pool allocation.";
                case 0xD1u: return "DRIVER_IRQL_NOT_LESS_OR_EQUAL \u2014 A driver accessed pageable memory at an invalid IRQL.";
                case 0xEFu: return "CRITICAL_PROCESS_DIED \u2014 A critical system process terminated unexpectedly.";
                case 0x101u: return "CLOCK_WATCHDOG_TIMEOUT \u2014 A processor did not respond to a clock interrupt.";
                case 0x109u: return "CRITICAL_STRUCTURE_CORRUPTION \u2014 The kernel detected a critical structure corruption.";
                case 0x10Eu: return "VIDEO_MEMORY_MANAGEMENT_INTERNAL \u2014 The video memory manager encountered an internal error.";
                case 0x116u: return "VIDEO_TDR_FAILURE \u2014 The display driver failed to respond and could not recover.";
                case 0x117u: return "VIDEO_TDR_TIMEOUT_DETECTED \u2014 The display driver timed out.";
                case 0x119u: return "VIDEO_SCHEDULER_INTERNAL_ERROR \u2014 The video scheduler detected an internal error.";
                case 0x124u: return "WHEA_UNCORRECTABLE_ERROR \u2014 A fatal hardware error occurred.";
                case 0x12Bu: return "FAULTY_HARDWARE_CORRUPTED_PAGE \u2014 A single-bit error was found in a hardware page.";
                case 0x133u: return "DPC_WATCHDOG_VIOLATION \u2014 A deferred procedure call ran too long.";
                case 0x139u: return "KERNEL_SECURITY_CHECK_FAILURE \u2014 The kernel detected a critical data structure corruption.";
                case 0x141u: return "VIDEO_ENGINE_TIMEOUT_DETECTED \u2014 A graphics engine timed out.";
                case 0x154u: return "UNEXPECTED_STORE_EXCEPTION \u2014 The store could not be initialized or accessed.";
                default: return "Bug check 0x" + code.ToString("X8", CultureInfo.InvariantCulture);
            }
        }

        static string FormatBugCheck(uint code, bool includeCode)
        {
            string name = BugCheckName(code);
            return includeCode ? HexUInt(code, 8) + " (" + name + ")" : name;
        }

        static string FormatParameterHex(string raw)
        {
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            ulong value;
            if (!TryParseULong(text, out value)) return CleanText(text, 80);
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return "0x" + value.ToString("X16", CultureInfo.InvariantCulture);
            return text;
        }

        static string DecodeShutdownReason(string raw)
        {
            string text = (raw ?? "").Trim();
            if (text.Length == 0) return "";
            uint value;
            if (!TryParseUInt(text, false, out value)) return CleanText(text, 120);
            uint major = (value & 0x00FF0000u) >> 16;
            uint minor = value & 0x0000FFFFu;
            uint flags = value & 0xFF000000u;
            string rawHex = "0x" + value.ToString("X", CultureInfo.InvariantCulture);
            StringBuilder sb = new StringBuilder();
            sb.Append(rawHex);
            sb.Append(" (Major: " + ShutdownMajorName(major));
            sb.Append("; Minor: " + ShutdownMinorName(minor));
            sb.Append("; Flags: " + ShutdownFlags(flags) + ")");
            return sb.ToString();
        }

        static string ShutdownMajorName(uint major)
        {
            switch (major)
            {
                case 0: return "Other";
                case 1: return "Hardware";
                case 2: return "Operating System";
                case 3: return "Software";
                case 4: return "Application";
                case 5: return "System";
                case 6: return "Power";
                case 7: return "Legacy API";
                default: return "0x" + major.ToString("X2", CultureInfo.InvariantCulture);
            }
        }

        static string ShutdownMinorName(uint minor)
        {
            switch (minor)
            {
                case 0x00: return "Other";
                case 0xFF: return "None";
                case 0x01: return "Maintenance";
                case 0x02: return "Installation";
                case 0x03: return "Upgrade";
                case 0x04: return "Reconfiguration";
                case 0x05: return "Hung";
                case 0x06: return "Unstable";
                case 0x07: return "Disk";
                case 0x08: return "Processor";
                case 0x09: return "Network Card";
                case 0x0A: return "Power Supply";
                case 0x0B: return "Cord Unplugged";
                case 0x0C: return "Environment";
                case 0x0D: return "Hardware Driver";
                case 0x0E: return "Other Driver";
                case 0x0F: return "Blue Screen (Bugcheck)";
                case 0x10: return "Service Pack";
                case 0x11: return "Hotfix";
                case 0x12: return "Security Fix";
                case 0x13: return "Security";
                case 0x14: return "Network Connectivity";
                case 0x15: return "WMI";
                case 0x16: return "Service Pack Uninstall";
                case 0x17: return "Hotfix Uninstall";
                case 0x18: return "Security Fix Uninstall";
                case 0x19: return "MMC";
                case 0x1A: return "System Restore";
                case 0x20: return "Terminal Services";
                case 0x21: return "DC Promotion";
                case 0x22: return "DC Demotion";
                default: return "0x" + minor.ToString("X", CultureInfo.InvariantCulture);
            }
        }

        static string ShutdownFlags(uint flags)
        {
            if (flags == 0) return "none";
            List<string> parts = new List<string>();
            if ((flags & 0x80000000u) != 0) parts.Add("Planned");
            if ((flags & 0x40000000u) != 0) parts.Add("User Defined");
            if ((flags & 0x01000000u) != 0) parts.Add("Comment Required");
            if ((flags & 0x02000000u) != 0) parts.Add("Dirty Problem ID Required");
            if ((flags & 0x04000000u) != 0) parts.Add("Clean UI");
            if ((flags & 0x08000000u) != 0) parts.Add("Dirty UI");
            if ((flags & 0x10000000u) != 0) parts.Add("Mobile UI Reserved");
            uint remaining = flags & ~(0x80000000u | 0x40000000u | 0x01000000u | 0x02000000u |
                0x04000000u | 0x08000000u | 0x10000000u);
            if (remaining != 0) parts.Add("other flags " + HexUInt(remaining, 8));
            return string.Join(", ", parts.ToArray());
        }

        // === END OF CLASS ===
    }
}
