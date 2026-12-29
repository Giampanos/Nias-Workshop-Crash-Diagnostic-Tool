using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace NiasDiagnostic
{
    public static class AdminHelper
    {
        public static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }
    }

    public sealed class DumpSettings
    {
        public string DumpFile = "";
        public string MinidumpDir = "";
        public bool AccessDenied;
        public string AccessNote = "";
    }

    public static class DumpProbe
    {
        public static DumpSettings ReadSettings()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            DumpSettings settings = new DumpSettings();
            settings.DumpFile = Path.Combine(windows, "MEMORY.DMP");
            settings.MinidumpDir = Path.Combine(windows, "Minidump");
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\CrashControl"))
                {
                    if (key != null)
                    {
                        string dumpFile = Convert.ToString(key.GetValue("DumpFile"));
                        if (!string.IsNullOrEmpty(dumpFile))
                            settings.DumpFile = Environment.ExpandEnvironmentVariables(dumpFile);
                        string minidumpDir = Convert.ToString(key.GetValue("MinidumpDir"));
                        if (!string.IsNullOrEmpty(minidumpDir))
                            settings.MinidumpDir = Environment.ExpandEnvironmentVariables(minidumpDir);
                    }
                }
            }
            catch { }
            return settings;
        }

        // Adds dump-derived findings next to event-log findings, skipping dumps that
        // already have a matching blue-screen event within half an hour.
        public static List<DiagnosticEvent> CollectEvents(IList<DiagnosticEvent> existing, out string note)
        {
            return CollectEvents(existing, null, out note);
        }

        public static List<DiagnosticEvent> CollectEvents(IList<DiagnosticEvent> existing,
            Func<bool> cancelled, out string note)
        {
            DumpSettings settings = ReadSettings();
            List<string> files = new List<string>();
            if (File.Exists(settings.DumpFile)) files.Add(settings.DumpFile);
            try
            {
                if (Directory.Exists(settings.MinidumpDir))
                {
                    foreach (string file in Directory.GetFiles(settings.MinidumpDir, "*.dmp",
                        SearchOption.TopDirectoryOnly))
                        if (!Contains(files, file)) files.Add(file);
                }
            }
            catch (UnauthorizedAccessException)
            {
                settings.AccessDenied = true;
                settings.AccessNote = "Minidump folder access denied. Restart as administrator to read crash dumps.";
            }
            catch { }

            files.Sort(delegate(string a, string b) {
                return SafeTime(b).CompareTo(SafeTime(a));
            });

            List<DiagnosticEvent> result = new List<DiagnosticEvent>();
            int considered = 0;
            int skippedMatches = 0;
            foreach (string file in files)
            {
                if (considered >= 12) break;
                if (cancelled != null && cancelled()) break;
                considered++;
                DumpInfo dump = CrashParser.AnalyzeDump(file);
                if (dump.BugCheck == 0)
                {
                    if (file.ToUpperInvariant().Contains("MEMORY.DMP"))
                        result.Add(ToEvent(dump));
                    continue;
                }

                bool matched = existing.Any(item => item.BugCheck == (int)dump.BugCheck &&
                    item.Time != DateTime.MinValue && dump.Modified != DateTime.MinValue &&
                    Math.Abs((item.Time - dump.Modified).TotalMinutes) <= 30);
                if (matched)
                {
                    skippedMatches++;
                    continue;
                }
                result.Add(ToEvent(dump));
            }

            if (settings.AccessDenied && !AdminHelper.IsElevated())
                note = settings.AccessNote;
            else if (result.Count > 0)
                note = result.Count + (result.Count == 1 ? " crash dump analyzed." : " crash dumps analyzed.");
            else if (skippedMatches > 0)
                note = "Crash dump matches an existing blue-screen event.";
            else
                note = "";

            if (settings.AccessDenied && !string.IsNullOrEmpty(note) && !note.Contains("administrator"))
                note += " " + settings.AccessNote;
            return result;
        }

        static DiagnosticEvent ToEvent(DumpInfo dump)
        {
            DiagnosticEvent item = new DiagnosticEvent();
            item.Log = "Dump";
            item.Provider = "Crash dump";
            item.Id = 0;
            item.Level = dump.BugCheck != 0 ? "Error" : "Information";
            item.Severity = EventSeverity.Normalize(item.Level);
            item.Time = dump.Modified == DateTime.MinValue ? DateTime.Now : dump.Modified;
            item.TimeUtc = DateTime.SpecifyKind(item.Time.ToUniversalTime(), DateTimeKind.Utc);
            item.Source = "Crash-dump folder probe (file modified time)";
            item.Computer = Environment.MachineName;
            item.BugCheck = (int)dump.BugCheck;
            item.DumpPath = dump.Path;
            item.Category = "Blue Screens";
            item.Title = dump.BugCheck != 0
                ? "Blue screen " + Scanner.FormatCode((int)dump.BugCheck) + " (crash dump)"
                : "Crash dump found (no stop code)";
            StringBuilder message = new StringBuilder();
            message.Append(string.IsNullOrEmpty(dump.Kind) ? "Crash dump" : dump.Kind);
            if (dump.Size > 0) message.Append(" \u00B7 " + SizeText(dump.Size));
            message.Append(" \u00B7 " + dump.Path);
            if (!string.IsNullOrEmpty(dump.Note)) message.Append(" \u00B7 " + dump.Note);
            if (dump.Params.Length > 0)
                message.Append(" \u00B7 Parameters " + string.Join(", ", dump.Params));
            item.Message = message.ToString();
            for (int i = 0; i < dump.Params.Length; i++)
            {
                item.Data.Add(dump.Params[i]);
                item.StructuredFields.Add(new StructuredField("Param" + (i + 1), dump.Params[i]));
            }
            return item;
        }

        static string SizeText(long bytes)
        {
            double megabytes = bytes / (1024.0 * 1024.0);
            if (megabytes >= 1024.0)
                return (megabytes / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
            return megabytes.ToString("0.#", CultureInfo.InvariantCulture) + " MB";
        }

        static DateTime SafeTime(string path)
        {
            try { return File.GetLastWriteTime(path); }
            catch { return DateTime.MinValue; }
        }

        static bool Contains(List<string> list, string value)
        {
            return list.Any(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
        }
    }
}
