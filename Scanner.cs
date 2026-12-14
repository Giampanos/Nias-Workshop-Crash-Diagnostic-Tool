using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;

namespace NiasDiagnostic
{
    public static class Scanner
    {
        static readonly int[] EventIds = {
            41, 6008, 1001, 161, 46, 19, 20, 7, 11, 15, 17, 18,
            4101, 7000, 7001, 7026
        };

        public static List<DiagnosticEvent> ReadEvents(int minutes)
        {
            string ids = string.Join(" or ", EventIds.Select(id =>
                "EventID=" + id.ToString(CultureInfo.InvariantCulture)).ToArray());
            string xpath = "*[System[TimeCreated[timediff(@SystemTime) <= " +
                (minutes * 60000L).ToString(CultureInfo.InvariantCulture) +
                "] and (" + ids + ")]]";
            EventLogQuery query = new EventLogQuery("System", PathType.LogName, xpath);
            List<DiagnosticEvent> result = new List<DiagnosticEvent>();
            using (EventLogReader reader = new EventLogReader(query))
            {
                EventRecord record;
                while ((record = reader.ReadEvent()) != null && result.Count < 2000)
                {
                    using (record)
                    {
                        DiagnosticEvent e = new DiagnosticEvent();
                        e.Id = record.Id;
                        e.Provider = record.ProviderName ?? "Windows";
                        e.Level = record.LevelDisplayName ?? "Information";
                        e.Time = record.TimeCreated.HasValue ? record.TimeCreated.Value.ToLocalTime() : DateTime.MinValue;
                        try { e.Message = record.FormatDescription() ?? ""; }
                        catch { e.Message = ""; }
                        e.Category = Category(e);
                        e.Title = Title(e);
                        result.Add(e);
                    }
                }
            }
            return result.OrderByDescending(e => e.Time).ToList();
        }

        public static string Category(DiagnosticEvent e)
        {
            string text = (e.Provider + " " + e.Message).ToLowerInvariant();
            if (e.Id == 19 || e.Id == 20 || text.Contains("whea-logger")) return "Hardware";
            if (e.Id == 1001 || e.Id == 161 || text.Contains("bugcheck") || text.Contains("blue screen"))
                return "Blue Screens";
            if (e.Id == 41 || e.Id == 6008) return "Unexpected Restarts";
            if (new[] { 7, 11, 15, 17, 18 }.Contains(e.Id) ||
                new[] { "disk", "nvme", "storport", "storage" }.Any(text.Contains))
                return "Storage";
            if (new[] { 4101, 7000, 7001, 7026 }.Contains(e.Id) ||
                text.Contains("driver") || text.Contains("service control manager"))
                return "Drivers & Services";
            return "Drivers & Services";
        }

        public static string Title(DiagnosticEvent e)
        {
            string text = (e.Provider + " " + e.Message).ToLowerInvariant();
            if (e.Id == 41 || e.Id == 6008)
            {
                string message = e.Message ?? "";
                int marker = message.IndexOf("BugCheckCode", StringComparison.OrdinalIgnoreCase);
                if (marker >= 0)
                {
                    string digits = new string(message.Substring(marker)
                        .SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
                    int code;
                    if (int.TryParse(digits, out code) && code != 0)
                        return "Unexpected restart after a crash";
                }
                return "Unexpected restart / power loss";
            }
            if (e.Id == 1001 || text.Contains("bugcheck") || text.Contains("blue screen"))
                return "Blue screen (bugcheck)";
            if (e.Id == 4101 || (text.Contains("display") && text.Contains("driver")))
                return "Display driver reset";
            if (e.Id == 19 || e.Id == 20 || text.Contains("whea-logger"))
                return "Hardware error (WHEA)";
            if (e.Id == 161) return "Crash dump could not be created";
            if (e.Id == 7000 || e.Id == 7001 || e.Id == 7026)
                return "Service or driver failed to start";
            if (new[] { 7, 11, 15, 17, 18 }.Contains(e.Id))
                return "Storage device/controller warning";
            return "Windows system warning/error";
        }

        public static List<EventGroup> Group(IEnumerable<DiagnosticEvent> events)
        {
            Dictionary<string, EventGroup> groups = new Dictionary<string, EventGroup>(
                StringComparer.OrdinalIgnoreCase);
            foreach (DiagnosticEvent e in events)
            {
                string key = e.Category + "|" + e.Provider + "|" + e.Id + "|" + e.Title;
                EventGroup group;
                if (!groups.TryGetValue(key, out group))
                {
                    group = new EventGroup();
                    groups.Add(key, group);
                }
                group.Events.Add(e);
            }
            foreach (EventGroup group in groups.Values)
                group.Events.Sort(delegate(DiagnosticEvent a, DiagnosticEvent b) { return b.Time.CompareTo(a.Time); });
            return groups.Values.OrderByDescending(g => g.Latest == null ? DateTime.MinValue : g.Latest.Time).ToList();
        }
    }
}
